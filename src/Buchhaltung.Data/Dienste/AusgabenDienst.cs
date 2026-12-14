using Buchhaltung.Data.Entities;
using Buchhaltung.Engine;
using Buchhaltung.Engine.Anlagen;
using Buchhaltung.Engine.Ea;
using Buchhaltung.Engine.Grenzwerte;
using Microsoft.EntityFrameworkCore;

namespace Buchhaltung.Data.Dienste;

/// <summary>Eine neue Belegdatei (noch nicht gespeichert).</summary>
public sealed record NeuerBeleg(string Dateiname, byte[] Inhalt);

/// <summary>
/// Eingabe einer neuen Ausgabe. <see cref="NutzungsdauerJahre"/> nur über der GWG-Grenze (Anlage). <see cref="Waren"/> nur beim Wareneinkauf:
/// die Stück gehen ins Lager, der Rest des Betrags ist Versand (auf Wunsch nach Betrag auf die Artikel aufgeteilt). <see cref="NieAnlage"/> für
/// Aufwand, der nie ein Anlagegut ist, auch über der GWG-Grenze (z. B. Kilometergeld eines Monats).
/// </summary>
public sealed record NeueAusgabe(string Text, string Kategorie, DateOnly? Rechnungsdatum, DateOnly Bezahlt, decimal Betrag,
    Zahlungsweg Zahlungsweg, NeuerBeleg? Beleg = null, int? NutzungsdauerJahre = null, string? Notiz = null,
    IReadOnlyList<Wareneinkaufzeile>? Waren = null, bool VersandAufteilen = true, bool NieAnlage = false);

/// <summary>Eine Zeile der Ausgabenliste.</summary>
public sealed record Ausgabezeile(Ausgabebuchung Buchung, Beleg? Beleg, string? Anlagenummer, bool Aufgehoben)
{
    public bool IstAnlage => Buchung.AnlageId is not null;
    public bool IstGegenbuchung => Buchung.GegenbuchungZuId is not null;
}

/// <summary>
/// Ausgaben buchen, mit Beleg in der Belegablage. Gebuchtes wird nie geändert oder gelöscht; Korrektur nur als Gegenbuchung.
/// Über der GWG-Grenze des Zahlungsjahres wird ein Anlagegut angelegt (zählt dann über die AfA, nicht als Ausgabe).
/// </summary>
public sealed class AusgabenDienst(BuchhaltungDb db, TimeProvider zeit, Belegablage ablage, GrenzwertDienst grenzwerte)
{
    public async Task<List<Ausgabezeile>> ListeAsync(int jahr, CancellationToken ct = default)
    {
        var buchungen = await db.Ausgaben.AsNoTracking()
            .Where(a => a.Bezahlt.Year >= jahr - 1 && a.Bezahlt.Year <= jahr + 1)
            .OrderByDescending(a => a.Bezahlt).ThenByDescending(a => a.Id).ToListAsync(ct);
        // Zuflussjahr (15-Tage-Regel) entscheidet, daher Nachbarjahre mitladen und hier filtern.
        buchungen = buchungen.Where(a => Zufluss.Jahr(a.Bezahlt, a.RegelmaessigWiederkehrend, a.WirtschaftlichesJahr) == jahr).ToList();
        var belegIds = buchungen.Where(b => b.BelegId is not null).Select(b => b.BelegId!.Value).Distinct().ToList();
        var belege = await db.Belege.AsNoTracking().Where(b => belegIds.Contains(b.Id)).ToDictionaryAsync(b => b.Id, ct);
        var anlageIds = buchungen.Where(b => b.AnlageId is not null).Select(b => b.AnlageId!.Value).ToList();
        var anlagen = await db.Anlagen.AsNoTracking().Where(a => anlageIds.Contains(a.Id)).ToDictionaryAsync(a => a.Id, a => a.Nummer, ct);
        var ids = buchungen.Select(b => b.Id).ToList();
        var aufgehoben = await db.Ausgaben.AsNoTracking().Where(a => a.GegenbuchungZuId != null && ids.Contains(a.GegenbuchungZuId.Value))
            .Select(a => a.GegenbuchungZuId!.Value).ToListAsync(ct);
        return buchungen.Select(b => new Ausgabezeile(b, b.BelegId is { } bi ? belege.GetValueOrDefault(bi) : null,
            b.AnlageId is { } ai ? anlagen.GetValueOrDefault(ai) : null, aufgehoben.Contains(b.Id))).ToList();
    }

    /// <summary>GWG-Grenze des Jahres (legt das Jahr mit Vorschlägen an, falls es fehlt).</summary>
    public async Task<decimal> GwgGrenzeAsync(int jahr, string von, CancellationToken ct = default)
    {
        var werte = await grenzwerte.LadenAsync(jahr, ct);
        if (werte is null)
        {
            await grenzwerte.JahrAnlegenAsync(jahr, von, ct);
            werte = await grenzwerte.LadenAsync(jahr, ct) ?? throw new InvalidOperationException($"Grenzwerte {jahr} fehlen.");
        }
        return werte[GrenzwertArt.GwgGrenze];
    }

    /// <summary>Gibt es den Beleg (gleicher Inhalt) schon? Liefert die Ausgabe, zu der er gehört.</summary>
    public async Task<Ausgabebuchung?> GleicherBelegAsync(byte[] inhalt, CancellationToken ct = default)
    {
        var summe = Belegablage.Pruefsumme(inhalt);
        var beleg = await db.Belege.AsNoTracking().FirstOrDefaultAsync(b => b.Pruefsumme == summe, ct);
        return beleg is null ? null : await db.Ausgaben.AsNoTracking().FirstOrDefaultAsync(a => a.BelegId == beleg.Id, ct);
    }

    public async Task<int> BuchenAsync(NeueAusgabe n, string von, CancellationToken ct = default)
    {
        var fehler = Ausgabepruefung.Fehler(n.Text, n.Kategorie, n.Rechnungsdatum, n.Bezahlt, n.Betrag, Ortszeit.Heute(zeit));
        if (fehler.Count > 0) throw new InvalidOperationException(string.Join(" ", fehler));
        var wareneinkauf = n.Kategorie.Trim() == Ausgabekategorien.Wareneinkauf;
        if (n.Waren is { Count: > 0 } && !wareneinkauf) throw new InvalidOperationException("Artikel ins Lager gehen nur mit der Kategorie Wareneinkauf.");
        if (n.Waren is { Count: > 0 } w && Lagerbuchung.Fehler(w, n.Betrag) is { Count: > 0 } lf) throw new InvalidOperationException(string.Join(" ", lf));
        var grenze = await GwgGrenzeAsync(n.Bezahlt.Year, von, ct);
        // Waren zum Weiterverkaufen sind Umlaufvermögen, nie ein Anlagegut [prüfen].
        var istAnlage = !wareneinkauf && !n.NieAnlage && !Gwg.IstSofortAusgabe(n.Betrag, grenze);
        if (istAnlage && n.NutzungsdauerJahre is not (>= 1 and <= 50))
            throw new InvalidOperationException($"Über der GWG-Grenze von {grenze:#,##0.00} € wird ein Anlagegut angelegt. Bitte die Nutzungsdauer in Jahren angeben.");

        // Läuft auch innerhalb des Bankabgleichs (dann in dessen Transaktion).
        await using var tx = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(ct) : null;
        var beleg = n.Beleg is null ? null : await BelegAnlegenAsync(n.Beleg, n.Bezahlt.Year, von, ct);
        var b = new Ausgabebuchung
        {
            Text = n.Text.Trim(), Kategorie = n.Kategorie.Trim(), Rechnungsdatum = n.Rechnungsdatum, Bezahlt = n.Bezahlt, Betrag = n.Betrag,
            Zahlungsweg = n.Zahlungsweg, BelegId = beleg?.Id, Notiz = string.IsNullOrWhiteSpace(n.Notiz) ? null : n.Notiz.Trim(),
            AngelegtAmUtc = zeit.GetUtcNow().UtcDateTime, AngelegtVon = von,
        };
        if (istAnlage)
        {
            var nummern = await db.Anlagen.Select(a => a.Nummer).ToListAsync(ct);
            var anlage = new Anlagegut
            {
                Nummer = Anlagennummer.Naechste(nummern), Bezeichnung = b.Text, InBetriebAb = n.Bezahlt, Anschaffungskosten = n.Betrag,
                NutzungsdauerJahre = n.NutzungsdauerJahre!.Value, BelegId = beleg?.Id, AngelegtAmUtc = b.AngelegtAmUtc, AngelegtVon = von,
            };
            db.Anlagen.Add(anlage);
            await db.SaveChangesAsync(ct);
            b.AnlageId = anlage.Id;
            Protokoll.Schreiben(db, zeit, von, "Anlage", anlage.Id, "angelegt",
                $"{anlage.Nummer} {anlage.Bezeichnung}, {anlage.Anschaffungskosten:0.00} €, {anlage.NutzungsdauerJahre} Jahre, in Betrieb {anlage.InBetriebAb:dd.MM.yyyy}");
        }
        db.Ausgaben.Add(b);
        await db.SaveChangesAsync(ct);
        Protokoll.Schreiben(db, zeit, von, "Ausgabe", b.Id, istAnlage ? "gebucht (Anlage)" : "gebucht",
            $"{b.Bezahlt:dd.MM.yyyy} {b.Text}, {b.Kategorie}, {b.Betrag:0.00} €{(beleg is null ? ", ohne Beleg" : $", Beleg {beleg.Pruefsumme[..12]}")}");
        if (n.Waren is { Count: > 0 } waren) await Lagerbuchung.ZugangAsync(db, zeit, b, waren, n.VersandAufteilen, von, ct);
        await db.SaveChangesAsync(ct);
        if (tx is not null) await tx.CommitAsync(ct);
        return b.Id;
    }

    /// <summary>Hebt eine Ausgabe mit einer Gegenbuchung (negativer Betrag, gleiche Kategorie) zum angegebenen Datum auf.</summary>
    public async Task<int> GegenbuchenAsync(int id, DateOnly datum, string grund, string von, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(grund)) throw new InvalidOperationException("Bitte den Grund der Gegenbuchung angeben.");
        var a = await db.Ausgaben.SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new InvalidOperationException("Ausgabe nicht gefunden.");
        if (a.GegenbuchungZuId is not null) throw new InvalidOperationException("Eine Gegenbuchung kann nicht noch einmal aufgehoben werden.");
        if (a.AnlageId is not null) throw new InvalidOperationException("Diese Ausgabe ist ein Anlagegut. Ausscheiden geht im Anlagenverzeichnis.");
        if (await db.Ausgaben.AnyAsync(x => x.GegenbuchungZuId == id, ct)) throw new InvalidOperationException("Diese Ausgabe ist schon aufgehoben.");
        if (datum < a.Bezahlt) throw new InvalidOperationException("Die Gegenbuchung kann nicht vor der Ausgabe liegen.");
        var g = new Ausgabebuchung
        {
            Text = $"Gegenbuchung: {a.Text}", Kategorie = a.Kategorie, Rechnungsdatum = a.Rechnungsdatum, Bezahlt = datum, Betrag = -a.Betrag,
            Zahlungsweg = a.Zahlungsweg, GegenbuchungZuId = a.Id, Notiz = grund.Trim(), AngelegtAmUtc = zeit.GetUtcNow().UtcDateTime, AngelegtVon = von,
        };
        await using var tx = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(ct) : null;
        db.Ausgaben.Add(g);
        await db.SaveChangesAsync(ct);
        Protokoll.Schreiben(db, zeit, von, "Ausgabe", g.Id, "Gegenbuchung", $"hebt Ausgabe {a.Id} auf ({a.Betrag:0.00} €): {grund.Trim()}");
        await Lagerbuchung.GegenbuchungAsync(db, zeit, a, g, von, ct);
        await FahrtenDienst.WiederOeffnenAsync(db, zeit, a, g, von, ct);
        await db.SaveChangesAsync(ct);
        if (tx is not null) await tx.CommitAsync(ct);
        return g.Id;
    }

    /// <summary>Beleg zu einer Ausgabe ohne Beleg nachreichen (die Buchung selbst bleibt unverändert).</summary>
    public async Task BelegNachreichenAsync(int id, NeuerBeleg neu, string von, CancellationToken ct = default)
    {
        var a = await db.Ausgaben.SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new InvalidOperationException("Ausgabe nicht gefunden.");
        if (a.BelegId is not null) throw new InvalidOperationException("Diese Ausgabe hat schon einen Beleg. Belege werden nicht ersetzt.");
        // Läuft auch aus dem Postfach (dann in dessen Transaktion).
        await using var tx = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(ct) : null;
        var beleg = await BelegAnlegenAsync(neu, a.Bezahlt.Year, von, ct);
        a.BelegId = beleg.Id;
        if (a.AnlageId is { } anlageId && await db.Anlagen.SingleAsync(x => x.Id == anlageId, ct) is { BelegId: null } anlage) anlage.BelegId = beleg.Id;
        Protokoll.Schreiben(db, zeit, von, "Ausgabe", a.Id, "Beleg nachgereicht", $"{beleg.Dateiname}, {beleg.Pruefsumme[..12]}");
        await db.SaveChangesAsync(ct);
        if (tx is not null) await tx.CommitAsync(ct);
    }

    /// <summary>Beleg lesen und gegen die Prüfsumme prüfen.</summary>
    public async Task<(byte[] Inhalt, Beleg Beleg)> BelegLesenAsync(int belegId, CancellationToken ct = default)
    {
        var b = await db.Belege.AsNoTracking().SingleOrDefaultAsync(x => x.Id == belegId, ct) ?? throw new InvalidOperationException("Beleg nicht gefunden.");
        var inhalt = await ablage.LesenAsync(b.Datei, ct);
        if (Belegablage.Pruefsumme(inhalt) != b.Pruefsumme)
            throw new InvalidOperationException($"Der Beleg {b.Dateiname} wurde verändert (Prüfsumme stimmt nicht).");
        return (inhalt, b);
    }

    private async Task<Beleg> BelegAnlegenAsync(NeuerBeleg neu, int jahr, string von, CancellationToken ct)
    {
        if (neu.Inhalt.Length > Belegdatei.HoechstGroesse) throw new InvalidOperationException("Der Beleg darf höchstens 15 MB groß sein.");
        var art = Belegdatei.Erkennen(neu.Inhalt) ?? throw new InvalidOperationException("Als Beleg gehen PDF, JPG, PNG, HEIC und WebP.");
        return await Belegspeicher.AnlegenAsync(db, zeit, ablage, $"ausgaben/{jahr}", neu.Dateiname, neu.Inhalt, art.Typ, art.Endung, von, ct);
    }
}
