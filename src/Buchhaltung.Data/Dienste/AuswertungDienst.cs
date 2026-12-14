using System.IO.Compression;
using System.Text;
using Buchhaltung.Data.Entities;
using Buchhaltung.Engine;
using Buchhaltung.Engine.Auswertung;
using Buchhaltung.Engine.Ea;
using Buchhaltung.Engine.Export;
using Buchhaltung.Engine.Grenzwerte;
using Microsoft.EntityFrameworkCore;

namespace Buchhaltung.Data.Dienste;

/// <summary>Einnahmen eines Jahres je Herkunft (eigene Rechnungen, DoubleOut).</summary>
public sealed record Einnahmegruppe(string Name, decimal Betrag);

/// <summary>Auswertung eines Jahres für die Seite „Auswertungen“.</summary>
/// <param name="Vorlaeufig">Das Jahr ist noch nicht vorbei.</param>
/// <param name="Abgang">Restbuchwerte ausgeschiedener Anlagen (gehen als Ausgabe ab).</param>
/// <param name="SaetzeBestaetigt">Pauschalierungssätze und Kleinunternehmergrenze des Jahres sind in „Grenzwerte je Jahr“ bestätigt.</param>
public sealed record Auswertung(
    int Jahr, DateOnly Stand, bool Vorlaeufig, Jahresergebnis Ergebnis, IReadOnlyList<Einnahmegruppe> EinnahmenJeQuelle,
    decimal Afa, decimal Abgang, IReadOnlyList<E1aZeile> E1a, IReadOnlyList<Pauschalvariante> Pauschalierung, bool SaetzeBestaetigt,
    int Belege, long BelegeGroesse, E1aZuordnung? Zuordnung = null)
{
    public decimal Gewinn => Ergebnis.Gewinn;
}

/// <summary>Eine Datei für das Paket der Steuerberatung (relativ zur Belegablage).</summary>
public sealed record Paketdatei(string PfadImPaket, string Datei, string Pruefsumme, long Groesse);

/// <summary>
/// Einnahmen-Ausgaben-Rechnung eines Jahres, Werte für die E1a, Vergleich mit der Pauschalierung und Export (CSV, Excel, Paket mit
/// Belegen für die Steuerberatung). Nur lesend; das Erstellen eines Pakets steht im Protokoll.
/// </summary>
public sealed partial class AuswertungDienst(BuchhaltungDb db, TimeProvider zeit, Belegablage ablage, EinnahmenDienst einnahmen,
    AnlagenDienst anlagen, GrenzwertDienst grenzwerte)
{
    public const string EigeneRechnungen = "Eigene Rechnungen";
    public const string DoubleOut = "DoubleOut";

    private sealed record Daten(
        int Jahr, List<(Einnahme Einnahme, string Quelle)> Einnahmen, List<Ausgabebuchung> Ausgaben, List<Anlagezeile> Anlagen,
        decimal Afa, decimal Abgang, Jahresergebnis Ergebnis, Jahresgrenzwerte Grenzwerte, List<Paketdatei> Belege,
        Dictionary<int, string> BelegPfade, Dictionary<string, string> RechnungPfade, E1aZuordnung Zuordnung);

    public async Task<Auswertung> JahrAsync(int jahr, string von, CancellationToken ct = default) =>
        Auswerten(await LadenAsync(jahr, von, ct));

    private Auswertung Auswerten(Daten d)
    {
        var jahr = d.Jahr;
        var heute = Ortszeit.Heute(zeit);
        var e = d.Ergebnis;
        var gruppen = d.Einnahmen.GroupBy(x => x.Quelle).OrderBy(g => g.Key == EigeneRechnungen ? 0 : 1)
            .Select(g => new Einnahmegruppe(g.Key, Geld.Runden(g.Sum(x => x.Einnahme.Betrag)))).ToList();
        var svs = e.AusgabenJeKategorie.GetValueOrDefault("SVS");
        var g = d.Grenzwerte;
        var pausch = Pauschalierung.Vergleich(e.Einnahmen, e.Ausgaben + e.Afa, svs, g[GrenzwertArt.Basispauschalierung],
            g[GrenzwertArt.KleinunternehmerpauschalierungDienstleistung], g[GrenzwertArt.Kleinunternehmergrenze]);
        var bestaetigt = g.IstBestaetigt(GrenzwertArt.Basispauschalierung) && g.IstBestaetigt(GrenzwertArt.KleinunternehmerpauschalierungDienstleistung)
            && g.IstBestaetigt(GrenzwertArt.Kleinunternehmergrenze);
        return new Auswertung(jahr, heute, jahr >= heute.Year, e, gruppen, d.Afa, d.Abgang, E1a.Werte(e, d.Afa, d.Abgang, d.Zuordnung), pausch, bestaetigt,
            d.Belege.Count, d.Belege.Sum(b => b.Groesse), d.Zuordnung);
    }

    /// <summary>Tabellenblätter: E-A-Rechnung, E1a, Einnahmen, Ausgaben, Anlagenverzeichnis.</summary>
    public async Task<IReadOnlyList<Tabellenblatt>> BlaetterAsync(int jahr, string von, CancellationToken ct = default)
    {
        var d = await LadenAsync(jahr, von, ct);
        return Blaetter(d, Auswerten(d));
    }

    /// <summary>Nur die Einnahmen-Ausgaben-Rechnung als CSV.</summary>
    public async Task<byte[]> CsvAsync(int jahr, string von, CancellationToken ct = default) =>
        CsvDatei.Erzeugen((await BlaetterAsync(jahr, von, ct))[0].Zeilen);

    /// <summary>Excel-Mappe mit allen Blättern.</summary>
    public async Task<byte[]> ExcelAsync(int jahr, string von, CancellationToken ct = default) =>
        Tabellenmappe.Erzeugen(await BlaetterAsync(jahr, von, ct));

    /// <summary>
    /// Jahrespaket für die Steuerberatung (ZIP): Liesmich.txt (Kennzahlen, E1a, offene Punkte), E1a.csv, Excel-Mappe, Journal.csv,
    /// CSV je Liste, Fahrtenbuch.csv, offene Rechnungen am 31.12., alle Belege des Jahres und Pruefsummen.txt (SHA-256 je Beleg). Jeder
    /// Beleg wird beim Einpacken gegen seine Prüfsumme geprüft; Abweichungen stehen oben in Pruefsummen.txt.
    /// </summary>
    public async Task PaketSchreibenAsync(int jahr, Stream ziel, string von, CancellationToken ct = default)
    {
        var d = await LadenAsync(jahr, von, ct);
        var a = Auswerten(d);
        var blaetter = Blaetter(d, a);
        var pruefung = await PruefungAsync(d, ct);
        var offen = await OffenAmAsync(new DateOnly(jahr, 12, 31), ct);
        var firma = await new EinstellungDienst(db, zeit).FirmaAsync(ct);
        var mitFahrten = await db.Fahrten.AnyAsync(f => !f.Verworfen && f.Datum.Year == jahr, ct);
        var inhalt = new List<string>
        {
            "Liesmich.txt              diese Übersicht",
            "E1a.csv                   Kennzahlen mit Beträgen",
            $"E-A-Rechnung {jahr}.xlsx   alle Listen als Blätter",
            "E-A-Rechnung.csv          Einnahmen-Ausgaben-Rechnung",
            "Journal.csv               jede Buchung nach Datum",
            "Einnahmen.csv, Ausgaben.csv  mit Pfad zum Beleg",
            "Anlagenverzeichnis.csv    AfA und Buchwerte",
        };
        if (mitFahrten) inhalt.Add("Fahrtenbuch.csv           Fahrten und Kilometergeld");
        inhalt.Add($"Offene Rechnungen 31.12.{jahr}.csv");
        inhalt.Add($"Belege/                   {d.Belege.Count} {(d.Belege.Count == 1 ? "Datei" : "Dateien")} (Ausgaben, Anlagen, Rechnungen, Kontoauszüge)");
        inhalt.Add("Pruefsummen.txt           SHA-256 je Beleg");
        var jetzt = zeit.GetUtcNow().UtcDateTime;
        using (var zip = new ZipArchive(ziel, ZipArchiveMode.Create, leaveOpen: true))
        {
            Eintrag(zip, "Liesmich.txt", [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(Liesmich(d, a, firma, pruefung, offen, jetzt, inhalt))]);
            Eintrag(zip, "E1a.csv", CsvDatei.Erzeugen(blaetter[1].Zeilen));
            Eintrag(zip, $"E-A-Rechnung {jahr}.xlsx", Tabellenmappe.Erzeugen(blaetter));
            Eintrag(zip, "E-A-Rechnung.csv", CsvDatei.Erzeugen(blaetter[0].Zeilen));
            Eintrag(zip, "Journal.csv", CsvDatei.Erzeugen(Journal(d)));
            Eintrag(zip, "Einnahmen.csv", CsvDatei.Erzeugen(blaetter[2].Zeilen));
            Eintrag(zip, "Ausgaben.csv", CsvDatei.Erzeugen(blaetter[3].Zeilen));
            Eintrag(zip, "Anlagenverzeichnis.csv", CsvDatei.Erzeugen(blaetter[4].Zeilen));
            if (mitFahrten)
            {
                var satz = d.Grenzwerte.Alle.Any(g => g.Art == GrenzwertArt.Kilometergeld) ? d.Grenzwerte[GrenzwertArt.Kilometergeld] : 0m;
                Eintrag(zip, "Fahrtenbuch.csv", await FahrtenDienst.CsvAsync(db, jahr, satz, ct));
            }
            Eintrag(zip, $"Offene Rechnungen 31.12.{jahr}.csv", CsvDatei.Erzeugen(OffeneListe(offen, jahr)));
            var summen = new StringBuilder();
            var fehler = new List<string>();
            foreach (var b in d.Belege)
            {
                byte[] datei;
                try { datei = await ablage.LesenAsync(b.Datei, ct); }
                catch (IOException) { fehler.Add($"FEHLT: {b.PfadImPaket}"); continue; }
                var ist = Belegablage.Pruefsumme(datei);
                if (ist != b.Pruefsumme) fehler.Add($"VERÄNDERT: {b.PfadImPaket} (gespeichert {b.Pruefsumme}, Datei {ist})");
                Eintrag(zip, b.PfadImPaket, datei);
                summen.Append(b.Pruefsumme).Append("  ").Append(b.PfadImPaket).Append("\r\n");
            }
            var kopf = new StringBuilder($"SHA-256 je Beleg, Buchhaltung {jahr}, erstellt {Ortszeit.AusUtc(jetzt):dd.MM.yyyy HH:mm}\r\n");
            kopf.Append(fehler.Count == 0 ? "Alle Belege stimmen mit der gespeicherten Prüfsumme überein.\r\n" : string.Join("\r\n", fehler) + "\r\n");
            kopf.Append("\r\n").Append(summen);
            Eintrag(zip, "Pruefsummen.txt", [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(kopf.ToString())]);
        }
        var offenePunkte = pruefung.Count(p => p.Stand != Pruefstand.Ok);
        Protokoll.Schreiben(db, zeit, von, "Auswertung", jahr, "Jahrespaket für Steuerberatung erstellt",
            $"{d.Belege.Count} Belege, {offenePunkte} offene Punkte");
        await db.SaveChangesAsync(ct);
    }

    private static void Eintrag(ZipArchive zip, string name, byte[] inhalt)
    {
        // Belege sind meist schon komprimiert (PDF, JPG).
        var stufe = name.EndsWith(".csv", StringComparison.Ordinal) || name.EndsWith(".txt", StringComparison.Ordinal)
            ? CompressionLevel.Optimal : CompressionLevel.Fastest;
        using var s = zip.CreateEntry(name, stufe).Open();
        s.Write(inhalt);
    }

    private async Task<Daten> LadenAsync(int jahr, string von, CancellationToken ct)
    {
        var g = await grenzwerte.LadenAsync(jahr, ct);
        if (g is null || g.Alle.Count < Enum.GetValues<GrenzwertArt>().Length)
        {
            await grenzwerte.JahrAnlegenAsync(jahr, von, ct);
            g = await grenzwerte.LadenAsync(jahr, ct) ?? throw new InvalidOperationException($"Grenzwerte {jahr} fehlen.");
        }

        var alleEinnahmen = await einnahmen.EinnahmenAsync(ct);
        var ein = alleEinnahmen.Where(e => !e.IstOffen && Zufluss.Jahr(e) == jahr)
            .Select(e => (e, e.Beleg.StartsWith("RE-", StringComparison.Ordinal) ? EigeneRechnungen : DoubleOut))
            .OrderBy(x => x.e.Bezahlt).ThenBy(x => x.e.Beleg).ToList();

        var aus = (await db.Ausgaben.AsNoTracking().Where(a => a.AnlageId == null && a.Bezahlt.Year >= jahr - 1 && a.Bezahlt.Year <= jahr + 1)
                .ToListAsync(ct))
            .Where(a => Zufluss.Jahr(a.Bezahlt, a.RegelmaessigWiederkehrend, a.WirtschaftlichesJahr) == jahr)
            .OrderBy(a => a.Bezahlt).ThenBy(a => a.Id).ToList();

        var anl = await anlagen.VerzeichnisAsync(jahr, ct);
        var (afa, abgang) = await anlagen.JahrAsync(jahr, ct);
        var ergebnis = Jahresrechnung.Berechne(jahr, ein.Select(x => x.e),
            aus.Select(a => new Ausgabe(a.Text, a.Kategorie, a.Bezahlt, a.Betrag, a.RegelmaessigWiederkehrend, a.WirtschaftlichesJahr)),
            afa + abgang);

        // Belege des Jahres: Ausgaben, Anlagen, eigene Rechnungen (PDF), Kontoauszüge.
        var dateien = new List<Paketdatei>();
        var belegPfade = new Dictionary<int, string>();
        var belegIds = aus.Where(a => a.BelegId is not null).Select(a => a.BelegId!.Value)
            .Concat(anl.Where(a => a.Anlage.BelegId is not null).Select(a => a.Anlage.BelegId!.Value)).Distinct().ToList();
        var belege = await db.Belege.AsNoTracking().Where(b => belegIds.Contains(b.Id)).ToDictionaryAsync(b => b.Id, ct);
        foreach (var a in aus.Where(a => a.BelegId is not null && belege.ContainsKey(a.BelegId.Value)))
        {
            if (belegPfade.ContainsKey(a.BelegId!.Value)) continue;
            var b = belege[a.BelegId.Value];
            var pfad = $"Belege/Ausgaben/{a.Bezahlt:yyyy-MM-dd} {Dateiname(a.Text)} ({a.Id}).{Endung(b)}";
            belegPfade[b.Id] = pfad;
            dateien.Add(new Paketdatei(pfad, b.Datei, b.Pruefsumme, b.Groesse));
        }
        foreach (var z in anl.Where(z => z.Anlage.BelegId is not null && belege.ContainsKey(z.Anlage.BelegId.Value)))
        {
            if (belegPfade.ContainsKey(z.Anlage.BelegId!.Value)) continue;
            var b = belege[z.Anlage.BelegId.Value];
            var pfad = $"Belege/Anlagen/{z.Anlage.Nummer} {Dateiname(z.Anlage.Bezeichnung)}.{Endung(b)}";
            belegPfade[b.Id] = pfad;
            dateien.Add(new Paketdatei(pfad, b.Datei, b.Pruefsumme, b.Groesse));
        }

        var rechnungPfade = new Dictionary<string, string>();
        var rechnungen = await db.Rechnungen.AsNoTracking().Include(r => r.Zahlungen)
            .Where(r => r.Stand == Rechnungsstand.Ausgestellt && r.PdfDatei != null && r.PdfPruefsumme != null
                        && (r.Rechnungsdatum.Year == jahr || r.Zahlungen.Any(z => z.Datum.Year == jahr)))
            .OrderBy(r => r.Nummer).ToListAsync(ct);
        foreach (var r in rechnungen)
        {
            var pfad = $"Belege/Rechnungen/{Dateiname(r.Nummer!)}.pdf";
            rechnungPfade[r.Nummer!] = pfad;
            dateien.Add(new Paketdatei(pfad, r.PdfDatei!, r.PdfPruefsumme!, Groesse(r.PdfDatei!)));
        }

        var auszuege = await db.Kontoauszuege.AsNoTracking()
            .Where(k => k.BelegId != null && ((k.Bis != null && k.Bis.Value.Year == jahr) || (k.Von != null && k.Von.Value.Year == jahr)))
            .OrderBy(k => k.Von).ThenBy(k => k.Id).ToListAsync(ct);
        var auszugBelegIds = auszuege.Select(k => k.BelegId!.Value).ToList();
        var auszugBelege = await db.Belege.AsNoTracking().Where(b => auszugBelegIds.Contains(b.Id)).ToDictionaryAsync(b => b.Id, ct);
        foreach (var k in auszuege.Where(k => auszugBelege.ContainsKey(k.BelegId!.Value)))
        {
            var b = auszugBelege[k.BelegId!.Value];
            var pfad = $"Belege/Kontoauszuege/{k.Von:yyyy-MM-dd} bis {k.Bis:yyyy-MM-dd} ({k.Id}).{Endung(b)}";
            dateien.Add(new Paketdatei(pfad, b.Datei, b.Pruefsumme, b.Groesse));
        }

        return new Daten(jahr, ein.Select(x => (x.e, x.Item2)).ToList(), aus, anl, afa, abgang, ergebnis, g, dateien, belegPfade, rechnungPfade,
            await new EinstellungDienst(db, zeit).E1aAsync(ct));
    }

    private static List<Tabellenblatt> Blaetter(Daten d, Auswertung a)
    {
        var ea = new List<IReadOnlyList<object?>> { new object?[] { "Posten", "Betrag €" } };
        ea.Add(["Betriebseinnahmen", a.Ergebnis.Einnahmen]);
        ea.AddRange(a.EinnahmenJeQuelle.Select(g => (IReadOnlyList<object?>)[$"  {g.Name}", g.Betrag]));
        ea.Add(["Betriebsausgaben", a.Ergebnis.Ausgaben]);
        ea.AddRange(a.Ergebnis.AusgabenJeKategorie.Where(k => k.Value != 0).Select(k => (IReadOnlyList<object?>)[$"  {k.Key}", k.Value]));
        ea.Add(["AfA (Anlagenverzeichnis)", a.Afa]);
        if (a.Abgang != 0) ea.Add(["Restbuchwert ausgeschiedener Anlagen", a.Abgang]);
        ea.Add(["Gewinn", a.Gewinn]);
        if (a.Vorlaeufig) ea.Add([$"Vorläufig, Stand {a.Stand:dd.MM.yyyy}", null]);

        var e1a = new List<IReadOnlyList<object?>> { new object?[] { "KZ", "Bezeichnung", "Betrag €" } };
        e1a.AddRange(a.E1a.Select(z => (IReadOnlyList<object?>)[z.Kennzahl, z.Bezeichnung, z.Betrag]));
        e1a.Add([(a.Zuordnung?.IstVorschlag ?? true) ? "Zuordnung Kategorie → Kennzahl ist ein Vorschlag [prüfen]" : "Zuordnung Kategorie → Kennzahl in der Buchhaltung eingestellt", null, null]);

        var ein = new List<IReadOnlyList<object?>> { new object?[] { "Beleg", "Herkunft", "Rechnungsdatum", "Bezahlt", "Betrag €", "Datei" } };
        ein.AddRange(d.Einnahmen.Select(x => (IReadOnlyList<object?>)[x.Einnahme.Beleg, x.Quelle, x.Einnahme.Rechnungsdatum, x.Einnahme.Bezahlt,
            x.Einnahme.Betrag, d.RechnungPfade.GetValueOrDefault(x.Einnahme.Beleg)]));
        ein.Add(["Summe", null, null, null, a.Ergebnis.Einnahmen, null]);

        var aus = new List<IReadOnlyList<object?>> { new object?[] { "Bezahlt", "Rechnungsdatum", "Lieferant / Text", "Kategorie", "Bezahlt über", "Betrag €", "Beleg", "Notiz" } };
        aus.AddRange(d.Ausgaben.Select(x => (IReadOnlyList<object?>)[x.Bezahlt, x.Rechnungsdatum, x.Text, x.Kategorie, Weg(x.Zahlungsweg), x.Betrag,
            x.BelegId is { } bi ? d.BelegPfade.GetValueOrDefault(bi) ?? "fehlt" : "ohne Beleg", x.Notiz]));
        aus.Add(["Summe", null, null, null, null, a.Ergebnis.Ausgaben, null, null]);

        var anl = new List<IReadOnlyList<object?>> { new object?[] { "Nr.", "Bezeichnung", "In Betrieb seit", "Anschaffung €", "Nutzung (Jahre)",
            $"AfA {d.Jahr} €", "Halbjahr", "Buchwert 31.12. €", "Ausgeschieden", "Grund", "Restbuchwert Abgang €", "Beleg" } };
        anl.AddRange(d.Anlagen.Select(z => (IReadOnlyList<object?>)[z.Anlage.Nummer, z.Anlage.Bezeichnung, z.Anlage.InBetriebAb, z.Anlage.Anschaffungskosten,
            z.Anlage.NutzungsdauerJahre, z.Afa, z.Halbjahr ? "ja" : "nein", z.BuchwertEnde, z.Anlage.AusgeschiedenAm, z.Anlage.AusscheidenGrund,
            z.Abgang == 0 ? null : z.Abgang, z.Anlage.BelegId is { } bi ? d.BelegPfade.GetValueOrDefault(bi) : "ohne Beleg"]));
        anl.Add(["Summe", null, null, d.Anlagen.Sum(z => z.Anlage.Anschaffungskosten), null, d.Anlagen.Sum(z => z.Afa), null,
            d.Anlagen.Sum(z => z.BuchwertEnde), null, null, d.Anlagen.Sum(z => z.Abgang), null]);

        return
        [
            new($"E-A-Rechnung {d.Jahr}", ea), new("E1a", e1a), new("Einnahmen", ein), new("Ausgaben", aus), new("Anlagenverzeichnis", anl),
        ];
    }

    private static string Weg(Zahlungsweg w) => w switch { Zahlungsweg.Bar => "bar", Zahlungsweg.Privat => "privat", _ => "Geschäftskonto" };

    private long Groesse(string datei)
    {
        var f = new FileInfo(Path.Combine(ablage.Ordner, datei));
        return f.Exists ? f.Length : 0;
    }

    private static string Endung(Beleg b)
    {
        var e = Path.GetExtension(b.Datei).TrimStart('.');
        return e.Length == 0 ? "bin" : e;
    }

    /// <summary>Für Dateinamen im ZIP: ohne verbotene Zeichen, höchstens 60 Zeichen.</summary>
    public static string Dateiname(string text)
    {
        var verboten = Path.GetInvalidFileNameChars().Concat(['/', '\\', ':', '*', '?', '"', '<', '>', '|']).ToHashSet();
        var s = string.Concat(text.Select(c => verboten.Contains(c) || char.IsControl(c) ? '_' : c)).Trim().TrimEnd('.');
        if (s.Length > 60) s = s[..60].Trim();
        return s.Length == 0 ? "Beleg" : s;
    }
}
