using System.Globalization;
using System.Text;
using Buchhaltung.Data.Entities;
using Buchhaltung.Engine;
using Buchhaltung.Engine.Ea;
using Buchhaltung.Engine.Grenzwerte;
using Buchhaltung.Engine.Rechnungen;
using Microsoft.EntityFrameworkCore;

namespace Buchhaltung.Data.Dienste;

/// <summary>Stand eines Prüfpunkts vor dem Jahrespaket: erledigt, noch offen oder mit der Steuerberatung zu klären.</summary>
public enum Pruefstand { Ok, Offen, Pruefen }

/// <summary>Ein Prüfpunkt vor dem Jahrespaket, mit Link zur Seite, auf der er erledigt wird.</summary>
public sealed record Paketpruefung(string Text, Pruefstand Stand, string? Link = null);

/// <summary>Eine am Stichtag (31.12.) offene Rechnung, eigene oder aus DoubleOut.</summary>
public sealed record OffeneRechnung(string Nummer, string Herkunft, string Kunde, DateOnly Rechnungsdatum, DateOnly? Faellig, decimal Betrag,
    decimal BezahltBisStichtag, DateOnly? BezahltAm)
{
    public decimal Offen => Geld.Runden(Betrag - BezahltBisStichtag);
}

public sealed partial class AuswertungDienst
{
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-AT");

    /// <summary>
    /// Was vor dem Jahrespaket noch zu tun ist: Bank zugeordnet, Belege vollständig, Grenzwerte bestätigt, Kilometergeld gebucht,
    /// E1a-Zuordnung, Jahr abgeschlossen. Nichts davon hindert das Erstellen; offene Punkte stehen auch in Liesmich.txt.
    /// </summary>
    public async Task<List<Paketpruefung>> PruefungAsync(int jahr, string von, CancellationToken ct = default) =>
        await PruefungAsync(await LadenAsync(jahr, von, ct), ct);

    private async Task<List<Paketpruefung>> PruefungAsync(Daten d, CancellationToken ct)
    {
        var jahr = d.Jahr;
        var heute = Ortszeit.Heute(zeit);
        var p = new List<Paketpruefung>();
        if (jahr >= heute.Year) p.Add(new($"Das Jahr {jahr} läuft noch, das Paket ist vorläufig", Pruefstand.Offen));

        var bank = await db.Bankumsaetze.CountAsync(b => b.Stand == Bankstand.Offen && b.Buchungsdatum.Year == jahr, ct);
        p.Add(bank == 0 ? new("Alle Bankbuchungen zugeordnet", Pruefstand.Ok, "bank")
            : new($"{bank} {(bank == 1 ? "Bankbuchung" : "Bankbuchungen")} ohne Zuordnung", Pruefstand.Offen, "bank"));

        var aufgehoben = d.Ausgaben.Where(a => a.GegenbuchungZuId != null).Select(a => a.GegenbuchungZuId!.Value).ToHashSet();
        var ohneBeleg = d.Ausgaben.Count(a => a.BelegId == null && a.GegenbuchungZuId == null && !aufgehoben.Contains(a.Id) && a.Zahlungsweg != Zahlungsweg.Privat);
        p.Add(ohneBeleg == 0 ? new("Alle Ausgaben mit Beleg", Pruefstand.Ok, $"ausgaben?jahr={jahr}")
            : new($"{ohneBeleg} {(ohneBeleg == 1 ? "Ausgabe" : "Ausgaben")} ohne Beleg", Pruefstand.Offen, $"ausgaben?jahr={jahr}"));

        var unbestaetigt = d.Grenzwerte.Unbestaetigt.Count(a => !Grenzwerttexte.IstEinstellung(a));
        p.Add(unbestaetigt == 0 ? new($"Grenzwerte {jahr} bestätigt", Pruefstand.Ok, $"grenzwerte?jahr={jahr}")
            : new($"{unbestaetigt} Grenzwerte {jahr} nicht bestätigt", Pruefstand.Offen, $"grenzwerte?jahr={jahr}"));

        var fahrtmonate = (await db.Fahrten.AsNoTracking().Where(f => !f.Verworfen && f.AusgabeId == null && f.Datum.Year == jahr)
            .Select(f => f.Datum.Month).Distinct().ToListAsync(ct)).Order().ToList();
        if (fahrtmonate.Count > 0)
            p.Add(new($"Kilometergeld {string.Join(", ", fahrtmonate.Select(m => new DateOnly(jahr, m, 1).ToString("MMMM", De)))} noch nicht gebucht",
                Pruefstand.Offen, $"fahrten?jahr={jahr}"));
        else if (await db.Fahrten.AnyAsync(f => !f.Verworfen && f.Datum.Year == jahr, ct))
            p.Add(new("Kilometergeld gebucht", Pruefstand.Ok, $"fahrten?jahr={jahr}"));

        var entwuerfe = await db.Rechnungen.CountAsync(r => r.Stand == Rechnungsstand.Entwurf && !r.Verworfen, ct);
        if (entwuerfe > 0) p.Add(new($"{entwuerfe} {(entwuerfe == 1 ? "Rechnungsentwurf" : "Rechnungsentwürfe")} nicht ausgestellt", Pruefstand.Offen, "rechnungen"));

        p.Add(d.Zuordnung.IstVorschlag ? new("E1a-Zuordnung ist ein Vorschlag", Pruefstand.Pruefen, $"auswertungen?jahr={jahr}")
            : new("E1a-Zuordnung eingestellt", Pruefstand.Ok, $"auswertungen?jahr={jahr}"));
        return p;
    }

    /// <summary>Eigene und DoubleOut-Rechnungen, die am <paramref name="stichtag"/> ausgestellt und noch nicht (ganz) bezahlt waren.</summary>
    public async Task<List<OffeneRechnung>> OffenAmAsync(DateOnly stichtag, CancellationToken ct = default)
    {
        var ergebnis = new List<OffeneRechnung>();
        var eigene = await db.Rechnungen.AsNoTracking().Include(r => r.Zahlungen)
            .Where(r => r.Stand == Rechnungsstand.Ausgestellt && !r.Verworfen && r.Rechnungsdatum <= stichtag).ToListAsync(ct);
        var storniert = eigene.Where(r => r.Art == Rechnungsart.Storno && r.BezugId != null).Select(r => r.BezugId!.Value).ToHashSet();
        var gutschriften = eigene.Where(r => r.Art == Rechnungsart.Gutschrift && r.BezugId != null)
            .GroupBy(r => r.BezugId!.Value).ToDictionary(g => g.Key, g => g.Sum(r => Math.Abs(r.Betrag)));
        var kunden = await db.Kunden.AsNoTracking().ToDictionaryAsync(k => k.Id, k => k.Name, ct);
        foreach (var r in eigene.Where(r => r.Art == Rechnungsart.Rechnung && !storniert.Contains(r.Id) && r.Betrag > 0))
        {
            var betrag = r.Betrag - gutschriften.GetValueOrDefault(r.Id);
            var bezahlt = r.Zahlungen.Where(z => z.Datum <= stichtag).Sum(z => z.Betrag);
            if (Geld.Runden(betrag - bezahlt) <= 0) continue;
            ergebnis.Add(new(r.Nummer!, EigeneRechnungen, kunden.GetValueOrDefault(r.KundeId, "?"), r.Rechnungsdatum, r.Faellig, betrag, bezahlt,
                r.Zahlungen.Where(z => z.Datum > stichtag).Select(z => (DateOnly?)z.Datum).Max()));
        }
        var doZahlungen = (await db.DoubleOutZahlungen.AsNoTracking().ToListAsync(ct)).ToLookup(z => z.Nummer);
        foreach (var r in await db.DoubleOutRechnungen.AsNoTracking().Where(r => r.Datum <= stichtag && r.Brutto > 0).ToListAsync(ct))
        {
            if (r.Stand.Equals("storniert", StringComparison.OrdinalIgnoreCase) || r.Art.Equals("Storno", StringComparison.OrdinalIgnoreCase)) continue;
            var z = doZahlungen[r.Nummer].ToList();
            var bezahlt = z.Where(x => x.Datum <= stichtag).Sum(x => x.Betrag);
            if (Geld.Runden(r.Brutto - bezahlt) <= 0) continue;
            ergebnis.Add(new(r.Nummer, DoubleOut, r.Kunde, r.Datum, r.Faellig, r.Brutto, bezahlt, z.Where(x => x.Datum > stichtag).Select(x => (DateOnly?)x.Datum).Max()));
        }
        return ergebnis.OrderBy(o => o.Rechnungsdatum).ThenBy(o => o.Nummer).ToList();
    }

    /// <summary>Journal: jede Einnahme, Ausgabe und AfA des Jahres nach Datum, Einnahmen und Ausgaben in eigenen Spalten.</summary>
    private static List<IReadOnlyList<object?>> Journal(Daten d)
    {
        var zeilen = new List<(DateOnly Datum, int Reihe, object?[] Zeile)>();
        foreach (var (e, quelle) in d.Einnahmen)
            zeilen.Add((e.Bezahlt!.Value, 0, [e.Bezahlt, "Einnahme", e.Beleg, quelle, e.Betrag, null, d.RechnungPfade.GetValueOrDefault(e.Beleg)]));
        foreach (var a in d.Ausgaben)
            zeilen.Add((a.Bezahlt, 1, [a.Bezahlt, a.GegenbuchungZuId is null ? "Ausgabe" : "Gegenbuchung", a.Text, a.Kategorie, null, a.Betrag,
                a.BelegId is { } bi ? d.BelegPfade.GetValueOrDefault(bi) ?? "fehlt" : "ohne Beleg"]));
        var ende = new DateOnly(d.Jahr, 12, 31);
        foreach (var z in d.Anlagen.Where(z => z.Afa != 0 || z.Abgang != 0))
        {
            if (z.Afa != 0) zeilen.Add((ende, 2, [ende, "AfA", $"{z.Anlage.Nummer} {z.Anlage.Bezeichnung}", "Anlagenverzeichnis", null, z.Afa, null]));
            if (z.Abgang != 0)
                zeilen.Add((z.Anlage.AusgeschiedenAm ?? ende, 2, [z.Anlage.AusgeschiedenAm ?? ende, "Restbuchwert Abgang", $"{z.Anlage.Nummer} {z.Anlage.Bezeichnung}",
                    "Anlagenverzeichnis", null, z.Abgang, null]));
        }
        var liste = new List<IReadOnlyList<object?>> { new object?[] { "Datum", "Art", "Beleg / Text", "Kategorie / Herkunft", "Einnahme €", "Ausgabe €", "Datei" } };
        liste.AddRange(zeilen.OrderBy(z => z.Datum).ThenBy(z => z.Reihe).Select(z => (IReadOnlyList<object?>)z.Zeile));
        liste.Add(["Summe", null, null, null, Geld.Runden(d.Einnahmen.Sum(x => x.Einnahme.Betrag)),
            Geld.Runden(d.Ausgaben.Sum(a => a.Betrag) + d.Afa + d.Abgang), null]);
        return liste;
    }

    private static List<IReadOnlyList<object?>> OffeneListe(IReadOnlyList<OffeneRechnung> offen, int jahr)
    {
        var liste = new List<IReadOnlyList<object?>>
        {
            new object?[] { "Nummer", "Herkunft", "Kunde", "Rechnungsdatum", "Fällig", "Betrag €", $"bezahlt bis 31.12.{jahr} €", $"offen 31.12.{jahr} €", "später bezahlt am" },
        };
        liste.AddRange(offen.Select(o => (IReadOnlyList<object?>)[o.Nummer, o.Herkunft, o.Kunde, o.Rechnungsdatum, o.Faellig, o.Betrag, o.BezahltBisStichtag,
            o.Offen, o.BezahltAm]));
        liste.Add(["Summe", null, null, null, null, null, null, Geld.Runden(offen.Sum(o => o.Offen)), null]);
        return liste;
    }

    /// <summary>Liesmich.txt: Kennzahlen, E1a, Inhalt des Pakets und was noch offen ist.</summary>
    private static string Liesmich(Daten d, Auswertung a, Firmenangaben firma, IReadOnlyList<Paketpruefung> pruefung, IReadOnlyList<OffeneRechnung> offen,
        DateTime erstelltUtc, IReadOnlyList<string> inhalt)
    {
        string B(decimal b) => b.ToString("#,##0.00", De).PadLeft(14) + " €";
        var s = new StringBuilder();
        s.Append($"Jahrespaket {d.Jahr} für die Steuerberatung\r\n");
        if (!string.IsNullOrWhiteSpace(firma.Name)) s.Append($"{firma.Name}\r\n");
        s.Append($"Erstellt am {Ortszeit.AusUtc(erstelltUtc):dd.MM.yyyy HH:mm} mit der Buchhaltung (Einnahmen-Ausgaben-Rechnung, Kleinunternehmer)\r\n");
        if (a.Vorlaeufig) s.Append($"VORLÄUFIG: Das Jahr {d.Jahr} ist noch nicht abgeschlossen (Stand {a.Stand:dd.MM.yyyy}).\r\n");
        s.Append("\r\nErgebnis\r\n");
        s.Append($"  Betriebseinnahmen          {B(a.Ergebnis.Einnahmen)}\r\n");
        s.Append($"  Betriebsausgaben           {B(a.Ergebnis.Ausgaben)}\r\n");
        s.Append($"  AfA                        {B(a.Afa)}\r\n");
        if (a.Abgang != 0) s.Append($"  Restbuchwert Abgang        {B(a.Abgang)}\r\n");
        s.Append($"  Gewinn                     {B(a.Gewinn)}\r\n");
        s.Append("\r\nE1a (Kennzahlen)\r\n");
        foreach (var z in a.E1a) s.Append($"  {z.Kennzahl}  {z.Bezeichnung,-50} {B(z.Betrag)}\r\n");
        s.Append(a.Zuordnung?.IstVorschlag ?? true
            ? "  Die Zuordnung Kategorie → Kennzahl ist ein Vorschlag der Buchhaltung [prüfen].\r\n"
            : "  Die Zuordnung Kategorie → Kennzahl ist in der Buchhaltung eingestellt.\r\n");
        s.Append($"\r\nOffene Forderungen am 31.12.{d.Jahr}: {offen.Count} {(offen.Count == 1 ? "Rechnung" : "Rechnungen")}, {offen.Sum(o => o.Offen).ToString("#,##0.00", De)} €");
        s.Append(" (zählen in der E-A-Rechnung erst bei Zahlung).\r\n");
        var punkte = pruefung.Where(p => p.Stand != Pruefstand.Ok).ToList();
        s.Append("\r\nNoch offen oder zu klären\r\n");
        if (punkte.Count == 0) s.Append("  nichts\r\n");
        foreach (var p in punkte) s.Append($"  - {p.Text}{(p.Stand == Pruefstand.Pruefen ? " [prüfen]" : "")}\r\n");
        s.Append("\r\nInhalt\r\n");
        foreach (var i in inhalt) s.Append($"  {i}\r\n");
        s.Append("\r\nCSV-Dateien: Semikolon, deutsche Zahlen, UTF-8. Beträge in Euro, Kleinunternehmer ohne Umsatzsteuer.\r\n");
        return s.ToString();
    }
}
