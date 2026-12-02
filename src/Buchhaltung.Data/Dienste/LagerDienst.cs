using Buchhaltung.Data.Entities;
using Buchhaltung.Engine;
using Buchhaltung.Engine.Ea;
using Buchhaltung.Engine.Lager;
using Buchhaltung.Engine.Rechnungen;
using Microsoft.EntityFrameworkCore;

namespace Buchhaltung.Data.Dienste;

/// <summary>Eine Zeile eines Wareneinkaufs: so viele Stück eines Artikels zu diesem Betrag (ohne Versand).</summary>
public sealed record Wareneinkaufzeile(int ArtikelId, decimal Menge, decimal Betrag);

/// <summary>Ein Artikel mit Bestand, Durchschnittspreis und Marge im gewählten Jahr.</summary>
public sealed record Artikelzeile(Artikel Artikel, Lagerstand Stand, Marge Marge)
{
    public Bestandsstufe Stufe => Bestandsstand.Stufe(Stand.Bestand, Artikel.Mindestbestand);
}

/// <summary>Kacheln und Artikelliste der Seite „Artikel &amp; Lager“.</summary>
public sealed record Lageruebersicht(IReadOnlyList<Artikelzeile> Artikel, int Rechnungen)
{
    public decimal Lagerwert => Artikel.Where(a => a.Stand.Bestand > 0).Sum(a => a.Stand.Wert);
    public decimal Stueck => Artikel.Where(a => a.Stand.Bestand > 0).Sum(a => a.Stand.Bestand);
    public Marge Marge => Artikel.Select(a => a.Marge).Aggregate(new Marge(0, 0, 0), (x, y) => x + y);
    public int Nachbestellen => Artikel.Count(a => a.Artikel.Aktiv && a.Stufe == Bestandsstufe.Nachbestellen);
}

/// <summary>Ein Wareneinkauf, dessen Stück noch nicht im Lager sind (z. B. aus dem Bankabgleich gebucht).</summary>
public sealed record OffenerWareneinkauf(int AusgabeId, DateOnly Bezahlt, string Text, decimal Betrag);

/// <summary>
/// Artikel und Lager: Artikelstamm, Bestand mit gleitendem Durchschnittspreis, Korrekturen mit Grund, Marge. Abgänge bucht das Ausstellen
/// einer Rechnung, Zugänge der Wareneinkauf (beides über <see cref="Lagerbuchung"/>). Bewegungen werden nie geändert oder gelöscht.
/// Der Lagerbestand ändert den steuerlichen Gewinn nicht (Einnahmen-Ausgaben-Rechnung) [prüfen].
/// </summary>
public sealed class LagerDienst(BuchhaltungDb db, TimeProvider zeit)
{
    public async Task<Lageruebersicht> UebersichtAsync(int jahr, CancellationToken ct = default)
    {
        var artikel = await db.Artikel.AsNoTracking().OrderBy(a => a.Nummer).ToListAsync(ct);
        var bewegungen = await db.Lagerbewegungen.AsNoTracking().OrderBy(b => b.Id).ToListAsync(ct);
        var jeArtikel = bewegungen.ToLookup(b => b.ArtikelId);
        var zeilen = artikel.Select(a =>
        {
            var liste = jeArtikel[a.Id].ToList();
            return new Artikelzeile(a, Lagerstand.Aus(liste.Select(Als)), Marge.Aus(liste.Where(b => b.Datum.Year == jahr).Select(Als)));
        }).ToList();
        var rechnungen = bewegungen.Where(b => b.Art == Lagerart.Verkauf && b.Datum.Year == jahr).Select(b => b.RechnungId).Distinct().Count();
        return new Lageruebersicht(zeilen, rechnungen);
    }

    public async Task<List<Lagerbewegung>> BewegungenAsync(int artikelId, CancellationToken ct = default) =>
        await db.Lagerbewegungen.AsNoTracking().Where(b => b.ArtikelId == artikelId).OrderByDescending(b => b.Datum).ThenByDescending(b => b.Id).ToListAsync(ct);

    /// <summary>Aktive Artikel mit Bestand, für die Auswahl auf der Rechnung.</summary>
    public async Task<List<Artikelzeile>> AuswahlAsync(CancellationToken ct = default) =>
        (await UebersichtAsync(Ortszeit.Heute(zeit).Year, ct)).Artikel.Where(a => a.Artikel.Aktiv).ToList();

    /// <summary>Legt einen Artikel an (Id 0, Nummer wird vergeben) oder ändert ihn. Liefert die Id.</summary>
    public async Task<int> SpeichernAsync(Artikel eingabe, string von, CancellationToken ct = default)
    {
        var fehler = Artikelpruefung.Fehler(eingabe.Name, eingabe.Text, eingabe.Einheit, eingabe.Verkaufspreis, eingabe.Mindestbestand);
        if (fehler.Count > 0) throw new InvalidOperationException(string.Join(" ", fehler));
        Artikel a;
        string aktion, text;
        if (eingabe.Id == 0)
        {
            a = new Artikel
            {
                Nummer = Artikelnummer.Naechste(await db.Artikel.Select(x => x.Nummer).ToListAsync(ct)),
                AngelegtAmUtc = zeit.GetUtcNow().UtcDateTime, AngelegtVon = von,
            };
            db.Artikel.Add(a);
            aktion = "angelegt";
        }
        else
        {
            a = await db.Artikel.SingleOrDefaultAsync(x => x.Id == eingabe.Id, ct) ?? throw new InvalidOperationException("Den Artikel gibt es nicht.");
            aktion = "geändert";
        }
        var vorher = a.Id == 0 ? null : $"{a.Name}, {a.Verkaufspreis:0.00} €, min. {a.Mindestbestand:0.##}, {(a.Aktiv ? "aktiv" : "inaktiv")}";
        a.Name = eingabe.Name.Trim();
        a.Text = eingabe.Text.Trim();
        a.Einheit = eingabe.Einheit.Trim();
        a.Verkaufspreis = eingabe.Verkaufspreis;
        a.Mindestbestand = eingabe.Mindestbestand;
        a.Aktiv = eingabe.Aktiv;
        await db.SaveChangesAsync(ct);
        text = $"{a.Nummer} {a.Name}, {a.Verkaufspreis:0.00} €, min. {a.Mindestbestand:0.##}, {(a.Aktiv ? "aktiv" : "inaktiv")}" + (vorher is null ? "" : $" (vorher {vorher})");
        Protokoll.Schreiben(db, zeit, von, "Artikel", a.Id, aktion, text);
        await db.SaveChangesAsync(ct);
        return a.Id;
    }

    /// <summary>Bestand von Hand korrigieren (Bruch, Eigenbedarf, Inventur). Zum aktuellen Durchschnittspreis, immer mit Grund.</summary>
    public async Task KorrigierenAsync(int artikelId, DateOnly datum, decimal menge, string grund, string von, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(grund)) throw new InvalidOperationException("Bitte den Grund der Korrektur angeben.");
        if (menge == 0) throw new InvalidOperationException("Die Menge darf nicht 0 sein (+ mehr, − weniger).");
        if (datum > Ortszeit.Heute(zeit)) throw new InvalidOperationException("Das Datum liegt in der Zukunft.");
        var a = await db.Artikel.AsNoTracking().SingleOrDefaultAsync(x => x.Id == artikelId, ct) ?? throw new InvalidOperationException("Den Artikel gibt es nicht.");
        var stand = await Lagerbuchung.StandAsync(db, artikelId, ct);
        var wert = menge < 0 ? -stand.Einsatz(-menge) : Geld.Runden(menge * stand.Schnitt);
        db.Lagerbewegungen.Add(new Lagerbewegung
        {
            ArtikelId = artikelId, Datum = datum, Art = Lagerart.Korrektur, Menge = menge, Einkaufswert = wert,
            Text = $"Bestand korrigiert: {grund.Trim()}", AngelegtAmUtc = zeit.GetUtcNow().UtcDateTime, AngelegtVon = von,
        });
        Protokoll.Schreiben(db, zeit, von, "Lager", artikelId, "Bestand korrigiert", $"{a.Nummer} {a.Name}: {menge:+0.##;-0.##} ({wert:0.00} €), {grund.Trim()}");
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Marge je Artikel im Jahr (Verkäufe minus Stornos), nur Artikel mit Bewegung im Jahr oder aktiv.</summary>
    public async Task<List<(Artikel Artikel, Marge Marge)>> MargenAsync(int jahr, CancellationToken ct = default) =>
        (await UebersichtAsync(jahr, ct)).Artikel.Where(a => a.Artikel.Aktiv || a.Marge.Verkauft != 0)
            .Select(a => (a.Artikel, a.Marge)).OrderByDescending(x => x.Marge.Rohertrag).ThenBy(x => x.Artikel.Nummer).ToList();

    /// <summary>Wareneinkäufe ohne Lagerzugang (nicht aufgehoben), damit die Stück nachgetragen werden können.</summary>
    public async Task<List<OffenerWareneinkauf>> OhneZugangAsync(CancellationToken ct = default)
    {
        var mitZugang = db.Lagerbewegungen.Where(b => b.AusgabeId != null).Select(b => b.AusgabeId);
        var aufgehoben = db.Ausgaben.Where(a => a.GegenbuchungZuId != null).Select(a => a.GegenbuchungZuId);
        return await db.Ausgaben.AsNoTracking()
            .Where(a => a.Kategorie == Ausgabekategorien.Wareneinkauf && a.GegenbuchungZuId == null && a.Betrag > 0
                && !mitZugang.Contains(a.Id) && !aufgehoben.Contains(a.Id))
            .OrderByDescending(a => a.Bezahlt).Select(a => new OffenerWareneinkauf(a.Id, a.Bezahlt, a.Text, a.Betrag)).ToListAsync(ct);
    }

    /// <summary>Stück zu einem schon gebuchten Wareneinkauf ins Lager buchen (z. B. wenn er aus dem Bankabgleich kam).</summary>
    public async Task ZugangNachtragenAsync(int ausgabeId, IReadOnlyList<Wareneinkaufzeile> zeilen, bool versandAufteilen, string von, CancellationToken ct = default)
    {
        var a = await db.Ausgaben.AsNoTracking().SingleOrDefaultAsync(x => x.Id == ausgabeId, ct) ?? throw new InvalidOperationException("Ausgabe nicht gefunden.");
        if (a.Kategorie != Ausgabekategorien.Wareneinkauf || a.GegenbuchungZuId is not null)
            throw new InvalidOperationException("Ins Lager gehen nur Ausgaben der Kategorie Wareneinkauf.");
        if (await db.Lagerbewegungen.AnyAsync(b => b.AusgabeId == ausgabeId, ct)) throw new InvalidOperationException("Dieser Wareneinkauf ist schon im Lager.");
        if (await db.Ausgaben.AnyAsync(x => x.GegenbuchungZuId == ausgabeId, ct)) throw new InvalidOperationException("Dieser Wareneinkauf ist aufgehoben.");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await Lagerbuchung.ZugangAsync(db, zeit, a, zeilen, versandAufteilen, von, ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    internal static Bewegung Als(Lagerbewegung b) => new(b.Art, b.Datum, b.Menge, b.Einkaufswert, b.Verkaufswert);
}

/// <summary>Buchungen ins Lager aus Rechnungen und Ausgaben (läuft in deren Transaktion, gespeichert vom Aufrufer).</summary>
public static class Lagerbuchung
{
    public static async Task<Lagerstand> StandAsync(BuchhaltungDb db, int artikelId, CancellationToken ct)
    {
        var gespeichert = await db.Lagerbewegungen.AsNoTracking().Where(b => b.ArtikelId == artikelId).OrderBy(b => b.Id).ToListAsync(ct);
        // Noch nicht gespeicherte Bewegungen im selben Kontext zählen mit (mehrere Zeilen desselben Artikels).
        var neu = db.ChangeTracker.Entries<Lagerbewegung>().Where(e => e.State == EntityState.Added && e.Entity.ArtikelId == artikelId).Select(e => e.Entity);
        return Lagerstand.Aus(gespeichert.Concat(neu).Select(LagerDienst.Als));
    }

    /// <summary>Prüft, ob es die Artikel der Positionen gibt.</summary>
    public static async Task PruefenAsync(BuchhaltungDb db, Rechnungsinhalt inhalt, CancellationToken ct)
    {
        var ids = inhalt.Positionen.Where(p => p.ArtikelId is not null).Select(p => p.ArtikelId!.Value).Distinct().ToList();
        if (ids.Count == 0) return;
        if (await db.Artikel.CountAsync(a => ids.Contains(a.Id), ct) != ids.Count) throw new InvalidOperationException("Einen Artikel der Rechnung gibt es nicht.");
        if (inhalt.Positionen.Any(p => p.ArtikelId is not null && p.Menge <= 0) && inhalt.Art == Rechnungsart.Rechnung)
            throw new InvalidOperationException("Artikel brauchen eine Menge größer als 0.");
    }

    /// <summary>
    /// Rechnung: Artikel zum Durchschnittspreis abbuchen. Storno: zum Einkaufswert der ursprünglichen Rechnung zurückbuchen. Gutschrift: nichts
    /// (zurückgenommene Ware über „Bestand korrigieren“).
    /// </summary>
    public static async Task RechnungAsync(BuchhaltungDb db, TimeProvider zeit, Rechnung r, Rechnungsinhalt inhalt, string von, CancellationToken ct)
    {
        var jetzt = zeit.GetUtcNow().UtcDateTime;
        var gruppen = inhalt.Positionen.Where(p => p.ArtikelId is not null).GroupBy(p => p.ArtikelId!.Value).ToList();
        if (gruppen.Count == 0 || inhalt.Art == Rechnungsart.Gutschrift) return;
        var texte = new List<string>();
        foreach (var g in gruppen)
        {
            if (inhalt.Art == Rechnungsart.Rechnung)
            {
                var menge = g.Sum(p => p.Menge);
                var stand = await StandAsync(db, g.Key, ct);
                var einsatz = stand.Einsatz(menge);
                db.Lagerbewegungen.Add(new Lagerbewegung
                {
                    ArtikelId = g.Key, Datum = inhalt.Rechnungsdatum, Art = Lagerart.Verkauf, Menge = -menge, Einkaufswert = -einsatz,
                    Verkaufswert = Geld.Runden(g.Sum(p => p.Summe)), RechnungId = r.Id, Text = $"Rechnung {inhalt.Nummer}, {inhalt.Empfaenger.Name}",
                    AngelegtAmUtc = jetzt, AngelegtVon = von,
                });
                texte.Add($"Artikel {g.Key}: −{menge:0.##}");
            }
            else if (inhalt.Art == Rechnungsart.Storno && r.BezugId is { } bezug)
            {
                var ursprung = await db.Lagerbewegungen.AsNoTracking().Where(b => b.RechnungId == bezug && b.ArtikelId == g.Key && b.Art == Lagerart.Verkauf).ToListAsync(ct);
                if (ursprung.Count == 0) continue; // Rechnung von vor dem Lager: nichts zurückzubuchen.
                var menge = -ursprung.Sum(b => b.Menge);
                db.Lagerbewegungen.Add(new Lagerbewegung
                {
                    ArtikelId = g.Key, Datum = inhalt.Rechnungsdatum, Art = Lagerart.Storno, Menge = menge, Einkaufswert = -ursprung.Sum(b => b.Einkaufswert),
                    Verkaufswert = -ursprung.Sum(b => b.Verkaufswert ?? 0), RechnungId = r.Id, Text = $"Storno {inhalt.Nummer} zu {inhalt.BezugNummer}",
                    AngelegtAmUtc = jetzt, AngelegtVon = von,
                });
                texte.Add($"Artikel {g.Key}: +{menge:0.##}");
            }
        }
        if (texte.Count > 0) Protokoll.Schreiben(db, zeit, von, "Lager", r.Id, inhalt.Art == Rechnungsart.Storno ? "Storno zurückgebucht" : "Verkauf abgebucht",
            $"{inhalt.Nummer}: {string.Join(", ", texte)}");
    }

    /// <summary>Zugang aus einem Wareneinkauf. Versand = Betrag der Ausgabe minus Summe der Zeilen, auf Wunsch nach Betrag aufgeteilt.</summary>
    public static async Task ZugangAsync(BuchhaltungDb db, TimeProvider zeit, Ausgabebuchung a, IReadOnlyList<Wareneinkaufzeile> zeilen, bool versandAufteilen,
        string von, CancellationToken ct)
    {
        var fehler = Fehler(zeilen, a.Betrag);
        if (fehler.Count > 0) throw new InvalidOperationException(string.Join(" ", fehler));
        var ids = zeilen.Select(z => z.ArtikelId).Distinct().ToList();
        var artikel = await db.Artikel.AsNoTracking().Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, ct);
        if (artikel.Count != ids.Count) throw new InvalidOperationException("Einen Artikel des Wareneinkaufs gibt es nicht.");
        var versand = a.Betrag - zeilen.Sum(z => z.Betrag);
        var anteile = versandAufteilen ? Versandaufteilung.Aufteilen(zeilen.Select(z => z.Betrag).ToList(), versand) : zeilen.Select(_ => 0m).ToList();
        var jetzt = zeit.GetUtcNow().UtcDateTime;
        for (var i = 0; i < zeilen.Count; i++)
            db.Lagerbewegungen.Add(new Lagerbewegung
            {
                ArtikelId = zeilen[i].ArtikelId, Datum = a.Bezahlt, Art = Lagerart.Zugang, Menge = zeilen[i].Menge, Einkaufswert = zeilen[i].Betrag + anteile[i],
                AusgabeId = a.Id, Text = $"Wareneinkauf, {a.Text}", AngelegtAmUtc = jetzt, AngelegtVon = von,
            });
        Protokoll.Schreiben(db, zeit, von, "Lager", a.Id, "Wareneinkauf zugebucht",
            string.Join(", ", zeilen.Select((z, i) => $"{artikel[z.ArtikelId].Nummer} +{z.Menge:0.##} ({z.Betrag + anteile[i]:0.00} €)"))
            + (versand > 0 ? $"; Versand {versand:0.00} € {(versandAufteilen ? "aufgeteilt" : "nicht aufgeteilt")}" : ""));
    }

    /// <summary>Hebt die Zugänge eines Wareneinkaufs auf, wenn die Ausgabe gegengebucht wird (zum ursprünglichen Einkaufswert).</summary>
    public static async Task GegenbuchungAsync(BuchhaltungDb db, TimeProvider zeit, Ausgabebuchung ausgabe, Ausgabebuchung gegen, string von, CancellationToken ct)
    {
        var zugaenge = await db.Lagerbewegungen.AsNoTracking().Where(b => b.AusgabeId == ausgabe.Id && b.Art == Lagerart.Zugang).ToListAsync(ct);
        if (zugaenge.Count == 0) return;
        var jetzt = zeit.GetUtcNow().UtcDateTime;
        foreach (var z in zugaenge)
            db.Lagerbewegungen.Add(new Lagerbewegung
            {
                ArtikelId = z.ArtikelId, Datum = gegen.Bezahlt, Art = Lagerart.Gegenbuchung, Menge = -z.Menge, Einkaufswert = -z.Einkaufswert,
                AusgabeId = gegen.Id, Text = $"Wareneinkauf aufgehoben: {ausgabe.Text}", AngelegtAmUtc = jetzt, AngelegtVon = von,
            });
        Protokoll.Schreiben(db, zeit, von, "Lager", ausgabe.Id, "Wareneinkauf ausgebucht", $"{zugaenge.Count} Zeilen durch Gegenbuchung {gegen.Id}");
    }

    public static IReadOnlyList<string> Fehler(IReadOnlyList<Wareneinkaufzeile> zeilen, decimal betrag)
    {
        var f = new List<string>();
        if (zeilen.Count == 0) f.Add("Bitte mindestens einen Artikel angeben.");
        for (var i = 0; i < zeilen.Count; i++)
        {
            if (zeilen[i].Menge <= 0) f.Add($"Zeile {i + 1}: Die Menge muss größer als 0 sein.");
            if (zeilen[i].Betrag < 0) f.Add($"Zeile {i + 1}: Der Betrag darf nicht negativ sein.");
            if (zeilen[i].Betrag != Geld.Runden(zeilen[i].Betrag)) f.Add($"Zeile {i + 1}: Der Betrag hat mehr als 2 Nachkommastellen.");
        }
        if (zeilen.Sum(z => z.Betrag) > betrag) f.Add($"Die Artikel ergeben mehr als der Beleg ({betrag:0.00} €).");
        return f;
    }
}
