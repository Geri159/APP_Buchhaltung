using Buchhaltung.Data.Entities;
using Buchhaltung.Engine.Ea;
using Microsoft.EntityFrameworkCore;

namespace Buchhaltung.Data.Dienste;

/// <summary>Eingabe einer Vorlage für einen wiederkehrenden Anteil.</summary>
public sealed record AnteilEingabe(string Bezeichnung, string Kategorie, Anteilsart Art, decimal Prozent, decimal Gesamtkosten, decimal Fixbetrag,
    int IntervallMonate, DateOnly ErsteFaelligkeit, DateOnly? Ende, string? Begruendung, Zahlungsweg Zahlungsweg = Zahlungsweg.Privat)
{
    public Anteilsregel Regel => new(Art, Prozent, Gesamtkosten, Fixbetrag, IntervallMonate, ErsteFaelligkeit, Ende);
}

/// <summary>Eine Vorlage mit ihrem Stand: offene Stichtage, nächster Stichtag, Jahreswert und wie oft schon gebucht.</summary>
public sealed record Anteilszeile(Anteilsvorlage Vorlage, IReadOnlyList<DateOnly> Faellig, DateOnly? Naechster, decimal ProJahr, int Gebucht,
    DateOnly? ZuletztGebucht);

/// <summary>Ein fälliger Anteil, der als Ausgabe vorgeschlagen wird.</summary>
public sealed record FaelligerAnteil(Anteilsvorlage Vorlage, DateOnly Stichtag, decimal Betrag, string Text, string Berechnung);

/// <summary>
/// Wiederkehrende Anteile privater Kosten (Strom, Internet, Server …): Vorlagen pflegen, fällige Stichtage vorschlagen, auf Bestätigung als
/// Ausgabe (Eigenbeleg) buchen oder überspringen. Nichts wird ungefragt gebucht. Gebuchte Anteile sind normale Ausgaben und werden nur per
/// Gegenbuchung korrigiert. Die Höhe der Anteile ist mit der Steuerberatung abzustimmen [prüfen].
/// </summary>
public sealed class AnteileDienst(BuchhaltungDb db, TimeProvider zeit, AusgabenDienst ausgaben)
{
    public async Task<List<Anteilszeile>> VorlagenAsync(CancellationToken ct = default)
    {
        var heute = Ortszeit.Heute(zeit);
        var vorlagen = await db.Anteilsvorlagen.AsNoTracking().ToListAsync(ct);
        var tage = await db.Anteilsstichtage.AsNoTracking().ToListAsync(ct);
        return vorlagen.Select(v =>
            {
                var eigene = tage.Where(t => t.VorlageId == v.Id).ToList();
                var gebucht = eigene.Where(t => t.AusgabeId != null).ToList();
                return new Anteilszeile(v, v.Aktiv ? Anteile.Faellig(v.Regel, eigene.Select(t => t.Stichtag), heute) : [],
                    v.Aktiv ? Anteile.Naechster(v.Regel, heute) : null, Anteile.ProJahr(v.Regel), gebucht.Count,
                    gebucht.Count == 0 ? null : gebucht.Max(t => t.Stichtag));
            })
            .OrderByDescending(z => z.Vorlage.Aktiv).ThenBy(z => z.Vorlage.Bezeichnung, StringComparer.CurrentCulture).ToList();
    }

    /// <summary>Alle fälligen Anteile der aktiven Vorlagen, älteste zuerst.</summary>
    public async Task<List<FaelligerAnteil>> FaelligAsync(CancellationToken ct = default) =>
        (await VorlagenAsync(ct)).SelectMany(z => z.Faellig.Select(t => Vorschlag(z.Vorlage, t, null)))
            .OrderBy(f => f.Stichtag).ThenBy(f => f.Vorlage.Bezeichnung, StringComparer.CurrentCulture).ToList();

    /// <summary>Zahl der fälligen Anteile (für Menükachel und „Zu erledigen“), ohne den Buchungsdienst.</summary>
    public static async Task<int> AnzahlFaelligAsync(BuchhaltungDb db, DateOnly heute, CancellationToken ct = default)
    {
        var vorlagen = await db.Anteilsvorlagen.AsNoTracking().Where(v => v.Aktiv).ToListAsync(ct);
        if (vorlagen.Count == 0) return 0;
        var tage = await db.Anteilsstichtage.AsNoTracking().Select(t => new { t.VorlageId, t.Stichtag }).ToListAsync(ct);
        return vorlagen.Sum(v => Anteile.Faellig(v.Regel, tage.Where(t => t.VorlageId == v.Id).Select(t => t.Stichtag), heute).Count);
    }

    /// <summary>Text, Betrag und Berechnung, wie sie gebucht würden (<paramref name="gesamtkosten"/> ersetzt bei Prozent die Vorlage).</summary>
    public static FaelligerAnteil Vorschlag(Anteilsvorlage v, DateOnly stichtag, decimal? gesamtkosten) =>
        new(v, stichtag, Anteile.Betrag(v.Regel, gesamtkosten), $"{v.Bezeichnung} {Anteile.Zeitraum(v.IntervallMonate, stichtag)}",
            Anteile.Berechnung(v.Regel, gesamtkosten));

    public async Task<int> AnlegenAsync(AnteilEingabe e, string von, CancellationToken ct = default)
    {
        Pruefen(e);
        var v = new Anteilsvorlage { AngelegtAmUtc = zeit.GetUtcNow().UtcDateTime, AngelegtVon = von };
        Uebernehmen(v, e);
        db.Anteilsvorlagen.Add(v);
        await db.SaveChangesAsync(ct);
        Protokoll.Schreiben(db, zeit, von, "Anteil", v.Id, "Vorlage angelegt", Beschreibung(v));
        await db.SaveChangesAsync(ct);
        return v.Id;
    }

    /// <summary>
    /// Ändert eine Vorlage. Gebuchte Anteile bleiben, wie sie sind. Wird der Rhythmus (erste Fälligkeit, Intervall) geändert, nachdem schon etwas
    /// erledigt ist, muss die neue erste Fälligkeit nach dem letzten erledigten Stichtag liegen, damit nichts doppelt vorgeschlagen wird.
    /// </summary>
    public async Task AendernAsync(int id, AnteilEingabe e, string von, CancellationToken ct = default)
    {
        Pruefen(e);
        var v = await db.Anteilsvorlagen.SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new InvalidOperationException("Vorlage nicht gefunden.");
        if (v.ErsteFaelligkeit != e.ErsteFaelligkeit || v.IntervallMonate != e.IntervallMonate)
        {
            var letzte = await db.Anteilsstichtage.Where(t => t.VorlageId == id).OrderByDescending(t => t.Stichtag).Select(t => (DateOnly?)t.Stichtag)
                .FirstOrDefaultAsync(ct);
            if (letzte is { } l && e.ErsteFaelligkeit <= l)
                throw new InvalidOperationException($"Bis {l:dd.MM.yyyy} ist schon gebucht oder übersprungen. Für einen neuen Rhythmus bitte eine erste Fälligkeit danach wählen.");
        }
        var vorher = Beschreibung(v);
        Uebernehmen(v, e);
        var nachher = Beschreibung(v);
        if (vorher == nachher) return;
        Protokoll.Schreiben(db, zeit, von, "Anteil", v.Id, "Vorlage geändert", $"vorher: {vorher} · jetzt: {nachher}");
        await db.SaveChangesAsync(ct);
    }

    public async Task AktivSetzenAsync(int id, bool aktiv, string von, CancellationToken ct = default)
    {
        var v = await db.Anteilsvorlagen.SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new InvalidOperationException("Vorlage nicht gefunden.");
        if (v.Aktiv == aktiv) return;
        v.Aktiv = aktiv;
        Protokoll.Schreiben(db, zeit, von, "Anteil", v.Id, aktiv ? "Vorlage fortgesetzt" : "Vorlage pausiert", v.Bezeichnung);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Bucht einen fälligen Anteil als Ausgabe (Zahlungsdatum = Stichtag, Zahlungsweg aus der Vorlage), mit Berechnung und Begründung in der
    /// Notiz. <paramref name="gesamtkosten"/> ersetzt bei Prozent die Gesamtkosten der Vorlage für diesen einen Stichtag.
    /// </summary>
    public async Task<int> BuchenAsync(int vorlageId, DateOnly stichtag, decimal? gesamtkosten, NeuerBeleg? beleg, string von, CancellationToken ct = default)
    {
        var v = await OffenerStichtagAsync(vorlageId, stichtag, ct);
        if (gesamtkosten is { } g && (v.Art != Anteilsart.Prozent || g <= 0))
            throw new InvalidOperationException("Andere Gesamtkosten gehen nur bei einem Anteil in Prozent und müssen größer als 0 sein.");
        var f = Vorschlag(v, stichtag, gesamtkosten);
        var notiz = $"Eigenbeleg Anteil: {f.Berechnung}" + (string.IsNullOrWhiteSpace(v.Begruendung) ? "" : $". {v.Begruendung.Trim()}");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var ausgabeId = await ausgaben.BuchenAsync(new NeueAusgabe(f.Text, v.Kategorie, stichtag, stichtag, f.Betrag, v.Zahlungsweg, beleg,
            Notiz: notiz.Length > 1000 ? notiz[..1000] : notiz), von, ct);
        db.Anteilsstichtage.Add(new Anteilsstichtag
        {
            VorlageId = v.Id, Stichtag = stichtag, AusgabeId = ausgabeId, AmUtc = zeit.GetUtcNow().UtcDateTime, Von = von,
        });
        Protokoll.Schreiben(db, zeit, von, "Anteil", v.Id, "gebucht", $"{f.Text}: {f.Berechnung} → Ausgabe {ausgabeId}");
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return ausgabeId;
    }

    /// <summary>Einen Stichtag bewusst auslassen (z. B. Monat ohne Nutzung). Er wird dann nicht mehr vorgeschlagen.</summary>
    public async Task UeberspringenAsync(int vorlageId, DateOnly stichtag, string grund, string von, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(grund)) throw new InvalidOperationException("Bitte kurz den Grund angeben, warum der Anteil entfällt.");
        var v = await OffenerStichtagAsync(vorlageId, stichtag, ct);
        db.Anteilsstichtage.Add(new Anteilsstichtag
        {
            VorlageId = v.Id, Stichtag = stichtag, Grund = grund.Trim(), AmUtc = zeit.GetUtcNow().UtcDateTime, Von = von,
        });
        Protokoll.Schreiben(db, zeit, von, "Anteil", v.Id, "übersprungen", $"{v.Bezeichnung} {stichtag:dd.MM.yyyy}: {grund.Trim()}");
        await db.SaveChangesAsync(ct);
    }

    private async Task<Anteilsvorlage> OffenerStichtagAsync(int vorlageId, DateOnly stichtag, CancellationToken ct)
    {
        var v = await db.Anteilsvorlagen.AsNoTracking().SingleOrDefaultAsync(x => x.Id == vorlageId, ct)
            ?? throw new InvalidOperationException("Vorlage nicht gefunden.");
        if (!v.Aktiv) throw new InvalidOperationException("Die Vorlage ist pausiert.");
        var heute = Ortszeit.Heute(zeit);
        if (stichtag > heute) throw new InvalidOperationException("Dieser Anteil ist noch nicht fällig.");
        if (!Anteile.Stichtage(v.Regel, heute).Contains(stichtag)) throw new InvalidOperationException("Das ist kein Stichtag dieser Vorlage.");
        if (await db.Anteilsstichtage.AnyAsync(t => t.VorlageId == vorlageId && t.Stichtag == stichtag, ct))
            throw new InvalidOperationException("Dieser Anteil ist schon gebucht oder übersprungen.");
        return v;
    }

    private static void Pruefen(AnteilEingabe e)
    {
        var f = Anteile.Fehler(e.Bezeichnung, e.Kategorie, e.Regel);
        if (f.Count > 0) throw new InvalidOperationException(string.Join(" ", f));
    }

    private static void Uebernehmen(Anteilsvorlage v, AnteilEingabe e)
    {
        v.Bezeichnung = e.Bezeichnung.Trim();
        v.Kategorie = e.Kategorie.Trim();
        v.Art = e.Art;
        v.Prozent = e.Art == Anteilsart.Prozent ? e.Prozent : 0;
        v.Gesamtkosten = e.Art == Anteilsart.Prozent ? e.Gesamtkosten : 0;
        v.Fixbetrag = e.Art == Anteilsart.Fixbetrag ? e.Fixbetrag : 0;
        v.IntervallMonate = e.IntervallMonate;
        v.ErsteFaelligkeit = e.ErsteFaelligkeit;
        v.Ende = e.Ende;
        v.Begruendung = string.IsNullOrWhiteSpace(e.Begruendung) ? null : e.Begruendung.Trim();
        v.Zahlungsweg = e.Zahlungsweg;
    }

    private static string Beschreibung(Anteilsvorlage v) =>
        $"{v.Bezeichnung}, {v.Kategorie}, {Anteile.Berechnung(v.Regel)}, {Anteile.IntervallName(v.IntervallMonate)} ab {v.ErsteFaelligkeit:dd.MM.yyyy}"
        + (v.Ende is { } e ? $" bis {e:dd.MM.yyyy}" : "") + $", {v.Zahlungsweg}" + (v.Begruendung is { } b ? $", „{b}“" : "");
}
