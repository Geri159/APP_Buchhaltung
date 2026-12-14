using System.IO.Compression;
using System.Text;
using Buchhaltung.Data;
using Buchhaltung.Data.Dienste;
using Buchhaltung.Data.Entities;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Buchhaltung.Tests.Data;

public sealed class AnlagenUndAuswertungTests : IDisposable
{
    private sealed class Uhr(DateTimeOffset jetzt) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => jetzt;
    }

    private readonly SqliteConnection _verbindung = new("DataSource=:memory:");
    private readonly BuchhaltungDb _db;
    private readonly string _ordner = Path.Combine(Path.GetTempPath(), "belege-" + Guid.NewGuid().ToString("N"));
    private readonly Belegablage _ablage;
    private readonly AusgabenDienst _ausgaben;
    private readonly AnlagenDienst _anlagen;
    private readonly AuswertungDienst _auswertung;
    private static readonly byte[] Pdf = "%PDF-1.4 Testbeleg"u8.ToArray();

    public AnlagenUndAuswertungTests()
    {
        _verbindung.Open();
        _db = new BuchhaltungDb(new DbContextOptionsBuilder<BuchhaltungDb>().UseSqlite(_verbindung).Options);
        _db.Database.EnsureCreated();
        var uhr = new Uhr(new DateTimeOffset(2027, 9, 15, 10, 0, 0, TimeSpan.Zero));
        _ablage = new Belegablage(_ordner);
        var grenzwerte = new GrenzwertDienst(_db, uhr);
        _ausgaben = new AusgabenDienst(_db, uhr, _ablage, grenzwerte);
        _anlagen = new AnlagenDienst(_db, uhr, _ablage, _ausgaben);
        _auswertung = new AuswertungDienst(_db, uhr, _ablage, new EinnahmenDienst(_db, uhr, new EinstellungDienst(_db, uhr)), _anlagen, grenzwerte);
    }

    public void Dispose()
    {
        _db.Dispose();
        _verbindung.Dispose();
        if (Directory.Exists(_ordner)) Directory.Delete(_ordner, true);
    }

    private async Task Beispieldaten()
    {
        await _ausgaben.BuchenAsync(new NeueAusgabe("Hetzner", "Server/Hosting", null, new DateOnly(2027, 9, 1), 18.90m, Zahlungsweg.Bank,
            new NeuerBeleg("hetzner.pdf", Pdf)), "Geri");
        await _ausgaben.BuchenAsync(new NeueAusgabe("ÖBB", "Fahrt", null, new DateOnly(2027, 3, 2), 40.00m, Zahlungsweg.Privat), "Geri");
        await _ausgaben.BuchenAsync(new NeueAusgabe("Notebook ThinkPad", "Hardware", null, new DateOnly(2027, 8, 12), 1499.00m, Zahlungsweg.Bank,
            new NeuerBeleg("notebook.pdf", "%PDF-1.4 Notebook"u8.ToArray()), 3), "Geri");
        _db.DoubleOutRechnungen.Add(new DoubleOutRechnungseintrag
        {
            Nummer = "2027-0011", Art = "Rechnung", Datum = new DateOnly(2027, 6, 1), Kunde = "DC Oche", Land = "AT", Leistung = "Abo",
            LeistungVon = new DateOnly(2027, 6, 1), LeistungBis = new DateOnly(2028, 5, 31), Netto = 380m, Brutto = 380m, Stand = "bezahlt",
        });
        _db.DoubleOutZahlungen.Add(new DoubleOutZahlung { Nummer = "2027-0011", Datum = new DateOnly(2027, 6, 20), Betrag = 380m, Quelle = "Test" });
        await _db.SaveChangesAsync();
    }

    [Fact]
    public async Task Auswertung_rechnet_Einnahmen_Ausgaben_und_AfA_ohne_Anlagenkauf_als_Ausgabe()
    {
        await Beispieldaten();

        var a = await _auswertung.JahrAsync(2027, "Geri");

        Assert.Equal(380m, a.Ergebnis.Einnahmen);
        Assert.Equal(58.90m, a.Ergebnis.Ausgaben);
        Assert.Equal(249.83m, a.Afa);
        Assert.Equal(380m - 58.90m - 249.83m, a.Gewinn);
        Assert.Equal("DoubleOut", Assert.Single(a.EinnahmenJeQuelle).Name);
        Assert.Contains(a.E1a, z => z.Kennzahl == "9160" && z.Betrag == 40m);
        Assert.True(a.Vorlaeufig);
        Assert.Equal(2, a.Belege);
    }

    [Fact]
    public async Task Paket_enthaelt_Mappe_Listen_Belege_und_Pruefsummen()
    {
        await Beispieldaten();
        using var ms = new MemoryStream();

        await _auswertung.PaketSchreibenAsync(2027, ms, "Geri");

        ms.Position = 0;
        using var zip = new ZipArchive(ms);
        var namen = zip.Entries.Select(e => e.FullName).ToList();
        Assert.Contains("E-A-Rechnung 2027.xlsx", namen);
        Assert.Contains("Einnahmen.csv", namen);
        Assert.Contains("Ausgaben.csv", namen);
        Assert.Contains("Anlagenverzeichnis.csv", namen);
        Assert.Contains(namen, n => n.StartsWith("Belege/Ausgaben/2027-09-01 Hetzner", StringComparison.Ordinal));
        Assert.Contains(namen, n => n.StartsWith("Belege/Anlagen/A-001 Notebook ThinkPad", StringComparison.Ordinal));
        using var r = new StreamReader(zip.GetEntry("Pruefsummen.txt")!.Open(), Encoding.UTF8);
        var summen = await r.ReadToEndAsync();
        Assert.Contains("Alle Belege stimmen", summen);
        Assert.Contains(Belegablage.Pruefsumme(Pdf), summen);
        Assert.Contains(await _db.Protokoll.ToListAsync(), p => p.Bereich == "Auswertung");
    }

    private static async Task<string> Lesen(ZipArchive zip, string name)
    {
        using var r = new StreamReader(zip.GetEntry(name)!.Open(), Encoding.UTF8);
        return await r.ReadToEndAsync();
    }

    [Fact]
    public async Task Jahrespaket_enthaelt_Liesmich_E1a_Journal_Fahrtenbuch_und_offene_Rechnungen()
    {
        await Beispieldaten();
        _db.DoubleOutRechnungen.Add(new DoubleOutRechnungseintrag
        {
            Nummer = "2027-0020", Art = "Rechnung", Datum = new DateOnly(2027, 8, 1), Kunde = "DC Wolfsberg", Land = "AT", Leistung = "Abo",
            Netto = 120m, Brutto = 120m, Stand = "offen",
        });
        _db.Fahrten.Add(new Fahrt { Datum = new DateOnly(2027, 8, 3), Von = "Klagenfurt", Nach = "Graz", Zweck = "Turnier", Km = 278m, HinUndZurueck = true });
        await _db.SaveChangesAsync();
        using var ms = new MemoryStream();

        await _auswertung.PaketSchreibenAsync(2027, ms, "Geri");

        ms.Position = 0;
        using var zip = new ZipArchive(ms);
        var namen = zip.Entries.Select(e => e.FullName).ToList();
        Assert.Contains("E1a.csv", namen);
        Assert.Contains("Journal.csv", namen);
        Assert.Contains("Fahrtenbuch.csv", namen);
        Assert.Contains("Offene Rechnungen 31.12.2027.csv", namen);
        var liesmich = await Lesen(zip, "Liesmich.txt");
        Assert.Contains("Jahrespaket 2027", liesmich);
        Assert.Contains("VORLÄUFIG", liesmich);
        Assert.Contains("Kilometergeld August noch nicht gebucht", liesmich);
        Assert.Contains("E1a-Zuordnung ist ein Vorschlag [prüfen]", liesmich);
        var journal = await Lesen(zip, "Journal.csv");
        Assert.Contains("20.06.2027;Einnahme;2027-0011;DoubleOut;380,00;;", journal);
        Assert.Contains("01.09.2027;Ausgabe;Hetzner;Server/Hosting;;18,90;Belege/Ausgaben/", journal);
        Assert.Contains("31.12.2027;AfA;A-001 Notebook ThinkPad;Anlagenverzeichnis;;249,83;", journal);
        Assert.Contains("Summe;;;;380,00;308,73;", journal);
        var offen = await Lesen(zip, "Offene Rechnungen 31.12.2027.csv");
        Assert.Contains("2027-0020;DoubleOut;DC Wolfsberg;01.08.2027;", offen);
        Assert.DoesNotContain("2027-0011", offen);
    }

    [Fact]
    public async Task Pruefung_meldet_Ausgaben_ohne_Beleg_und_offene_Bank()
    {
        await _ausgaben.BuchenAsync(new NeueAusgabe("A1", "Software", null, new DateOnly(2027, 5, 1), 12m, Zahlungsweg.Bank), "Geri");
        var p = await _auswertung.PruefungAsync(2027, "Geri");
        Assert.Contains(p, x => x.Text == "1 Ausgabe ohne Beleg" && x.Stand == Pruefstand.Offen);
        Assert.Contains(p, x => x.Text == "Alle Bankbuchungen zugeordnet" && x.Stand == Pruefstand.Ok);
        Assert.Contains(p, x => x.Text.Contains("Grenzwerte 2027 nicht bestätigt"));
        Assert.DoesNotContain(p, x => x.Text.Contains("Kilometergeld"));
    }

    [Fact]
    public async Task Offen_am_Stichtag_zaehlt_spaetere_Zahlungen_nicht()
    {
        _db.DoubleOutRechnungen.Add(new DoubleOutRechnungseintrag
        {
            Nummer = "2026-0099", Art = "Rechnung", Datum = new DateOnly(2026, 12, 10), Kunde = "Huber", Land = "AT", Leistung = "Abo",
            Netto = 200m, Brutto = 200m, Stand = "bezahlt",
        });
        _db.DoubleOutZahlungen.Add(new DoubleOutZahlung { Nummer = "2026-0099", Datum = new DateOnly(2026, 12, 20), Betrag = 50m, Quelle = "Test" });
        _db.DoubleOutZahlungen.Add(new DoubleOutZahlung { Nummer = "2026-0099", Datum = new DateOnly(2027, 1, 8), Betrag = 150m, Quelle = "Test" });
        await _db.SaveChangesAsync();
        var o = Assert.Single(await _auswertung.OffenAmAsync(new DateOnly(2026, 12, 31)));
        Assert.Equal((150m, new DateOnly(2027, 1, 8)), (o.Offen, o.BezahltAm!.Value));
        Assert.Empty(await _auswertung.OffenAmAsync(new DateOnly(2027, 12, 31)));
    }

    [Fact]
    public async Task Veraenderter_Beleg_wird_im_Paket_gemeldet()
    {
        await Beispieldaten();
        var beleg = await _db.Belege.FirstAsync();
        await File.WriteAllBytesAsync(Path.Combine(_ordner, beleg.Datei), "%PDF-1.4 verändert"u8.ToArray());
        using var ms = new MemoryStream();

        await _auswertung.PaketSchreibenAsync(2027, ms, "Geri");

        ms.Position = 0;
        using var zip = new ZipArchive(ms);
        using var r = new StreamReader(zip.GetEntry("Pruefsummen.txt")!.Open(), Encoding.UTF8);
        Assert.Contains("VERÄNDERT", await r.ReadToEndAsync());
    }

    [Fact]
    public async Task Altbestand_wird_erfasst_aber_nicht_unter_der_GWG_Grenze()
    {
        var fehler = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _anlagen.ErfassenAsync(new NeueAnlage("Maus", new DateOnly(2026, 2, 1), 30m, 3), "Geri"));
        Assert.Contains("GWG", fehler.Message);

        var id = await _anlagen.ErfassenAsync(new NeueAnlage("NAS", new DateOnly(2026, 3, 4), 1180m, 4, new NeuerBeleg("nas.pdf", Pdf)), "Geri");

        var zeile = Assert.Single(await _anlagen.VerzeichnisAsync(2027));
        Assert.Equal(id, zeile.Anlage.Id);
        Assert.Equal("A-001", zeile.Anlage.Nummer);
        Assert.Equal(295m, zeile.Afa);
        Assert.Equal(590m, zeile.BuchwertEnde);
        Assert.NotNull(zeile.Beleg);
        Assert.Empty(await _db.Ausgaben.ToListAsync());
    }

    [Fact]
    public async Task Ausscheiden_geht_nur_einmal_und_bucht_den_Restbuchwert_als_Abgang()
    {
        var id = await _anlagen.ErfassenAsync(new NeueAnlage("NAS", new DateOnly(2026, 3, 4), 1180m, 4), "Geri");

        await _anlagen.AusscheidenAsync(id, new DateOnly(2027, 5, 10), "Defekt", "Geri");
        await Assert.ThrowsAsync<InvalidOperationException>(() => _anlagen.AusscheidenAsync(id, new DateOnly(2027, 6, 1), "nochmal", "Geri"));

        var (afa, abgang) = await _anlagen.JahrAsync(2027);
        Assert.Equal(147.50m, afa);
        Assert.Equal(737.50m, abgang);
        Assert.Empty(await _anlagen.VerzeichnisAsync(2028));
        Assert.Contains(await _db.Protokoll.ToListAsync(), p => p.Bereich == "Anlage" && p.Aktion == "ausgeschieden");
    }

    [Fact]
    public async Task Ausscheiden_vor_der_Inbetriebnahme_oder_in_der_Zukunft_wird_abgelehnt()
    {
        var id = await _anlagen.ErfassenAsync(new NeueAnlage("NAS", new DateOnly(2026, 3, 4), 1180m, 4), "Geri");

        await Assert.ThrowsAsync<InvalidOperationException>(() => _anlagen.AusscheidenAsync(id, new DateOnly(2026, 1, 1), "Fehler", "Geri"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => _anlagen.AusscheidenAsync(id, new DateOnly(2027, 12, 1), "Zukunft", "Geri"));
    }
}
