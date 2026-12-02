using Buchhaltung.Data;
using Buchhaltung.Data.Dienste;
using Buchhaltung.Data.Entities;
using Buchhaltung.Engine.Ea;
using Buchhaltung.Engine.Lager;
using Buchhaltung.Engine.Rechnungen;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Buchhaltung.Tests.Data;

public sealed class LagerDienstTests : IDisposable
{
    private sealed class TestPdf : IRechnungsPdf
    {
        public byte[] Erzeugen(Rechnungsinhalt inhalt, Briefkopf kopf) => System.Text.Encoding.UTF8.GetBytes($"PDF {inhalt.Nummer}");
    }

    private sealed class Uhr(DateTimeOffset jetzt) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => jetzt;
    }

    private readonly SqliteConnection _verbindung = new("DataSource=:memory:");
    private readonly BuchhaltungDb _db;
    private readonly string _ordner = Path.Combine(Path.GetTempPath(), "belege-" + Guid.NewGuid().ToString("N"));
    private readonly LagerDienst _lager;
    private readonly AusgabenDienst _ausgaben;
    private readonly RechnungDienst _rechnungen;
    private readonly KundenDienst _kunden;
    private static readonly DateOnly Tag = new(2027, 9, 10);

    public LagerDienstTests()
    {
        _verbindung.Open();
        _db = new BuchhaltungDb(new DbContextOptionsBuilder<BuchhaltungDb>().UseSqlite(_verbindung).Options);
        _db.Database.EnsureCreated();
        var uhr = new Uhr(new DateTimeOffset(2027, 9, 15, 10, 0, 0, TimeSpan.Zero));
        var ablage = new Belegablage(_ordner);
        _lager = new LagerDienst(_db, uhr);
        _ausgaben = new AusgabenDienst(_db, uhr, ablage, new GrenzwertDienst(_db, uhr));
        _rechnungen = new RechnungDienst(_db, uhr, ablage, new TestPdf(), new EinstellungDienst(_db, uhr));
        _kunden = new KundenDienst(_db, uhr);
    }

    public void Dispose()
    {
        _db.Dispose();
        _verbindung.Dispose();
        if (Directory.Exists(_ordner)) Directory.Delete(_ordner, true);
    }

    private Task<int> KarteAsync() => _lager.SpeichernAsync(new Artikel
    {
        Name = "NFC-Karte, gelasert", Text = "NFC-Spielerkarte, gelasert mit Vereinslogo", Einheit = "Stück", Verkaufspreis = 4.50m, Mindestbestand = 50,
    }, "Geri");

    private Task<int> EinkaufAsync(int artikel, decimal menge, decimal betrag, decimal gesamt, bool aufteilen = true) => _ausgaben.BuchenAsync(
        new NeueAusgabe("Laserwerk", Ausgabekategorien.Wareneinkauf, Tag, Tag, gesamt, Zahlungsweg.Bank,
            Waren: [new Wareneinkaufzeile(artikel, menge, betrag)], VersandAufteilen: aufteilen), "Geri");

    private async Task<int> RechnungAsync(int artikel, decimal menge)
    {
        var kunde = await _kunden.SpeichernAsync(new Kunde { Name = "DC Power Dart", Strasse = "Hauptstraße 1", Plz = "6020", Ort = "Innsbruck" }, "Geri");
        var inhalt = new Rechnungsinhalt(Rechnungsart.Rechnung, null, Tag, Tag, Tag, 14, new Rechnungsempfaenger("", null, null, null),
            [new Rechnungsposition("NFC-Spielerkarte", menge, "Stück", 4.50m, ArtikelId: artikel), new Rechnungsposition("Einrichtung", 1, "Pauschale", 30m)]);
        var id = await _rechnungen.EntwurfSpeichernAsync(0, kunde, inhalt, "Geri");
        Assert.Empty(await _rechnungen.AusstellenAsync(id, "Geri"));
        return id;
    }

    [Fact]
    public async Task Artikel_bekommt_Nummer_und_Aenderung_steht_im_Protokoll()
    {
        var id = await KarteAsync();
        var a = await _db.Artikel.AsNoTracking().SingleAsync(x => x.Id == id);
        Assert.Equal("ZB-001", a.Nummer);
        a.Verkaufspreis = 5m;
        await _lager.SpeichernAsync(a, "Geri");
        Assert.Contains(await _db.Protokoll.ToListAsync(), p => p.Bereich == "Artikel" && p.Aktion == "geändert" && p.Text!.Contains("vorher"));
    }

    [Fact]
    public async Task Wareneinkauf_bucht_zu_mit_Versand_und_ist_nie_Anlage()
    {
        var karte = await KarteAsync();
        // 100 Stück um 185 €, 12 € Versand; über der GWG-Grenze würde eine andere Ausgabe Anlage, Ware nie.
        await EinkaufAsync(karte, 1000, 1850m, 1862m);
        var z = Assert.Single((await _lager.UebersichtAsync(2027)).Artikel);
        Assert.Equal(1000, z.Stand.Bestand);
        Assert.Equal(1862m, z.Stand.Wert);
        Assert.Null((await _db.Ausgaben.SingleAsync()).AnlageId);
        Assert.Empty(await _lager.OhneZugangAsync());
    }

    [Fact]
    public async Task Versand_nicht_aufgeteilt_bleibt_aus_dem_Lagerwert()
    {
        var karte = await KarteAsync();
        await EinkaufAsync(karte, 100, 185m, 197m, aufteilen: false);
        Assert.Equal(1.85m, (await _lager.UebersichtAsync(2027)).Artikel.Single().Stand.Schnitt);
    }

    [Fact]
    public async Task Rechnung_bucht_ab_und_Storno_bucht_zum_alten_Einkaufswert_zurueck()
    {
        var karte = await KarteAsync();
        await EinkaufAsync(karte, 100, 185m, 185m);
        var re = await RechnungAsync(karte, 40);

        var u = await _lager.UebersichtAsync(2027);
        var z = u.Artikel.Single();
        Assert.Equal(60, z.Stand.Bestand);
        Assert.Equal(new Marge(40, 180m, 74m), z.Marge);
        Assert.Equal(1, u.Rechnungen);
        Assert.Equal(Lagerart.Verkauf, (await _lager.BewegungenAsync(karte)).First().Art);
        Assert.StartsWith("Rechnung RE-2027-0001, DC Power Dart", (await _lager.BewegungenAsync(karte)).First().Text);

        // Ein neuer, teurerer Einkauf ändert den Durchschnitt; der Storno nimmt trotzdem den Wert des Verkaufs zurück.
        await EinkaufAsync(karte, 60, 150m, 150m);
        await _rechnungen.StornierenAsync(re, Tag, "Geri");
        z = (await _lager.UebersichtAsync(2027)).Artikel.Single();
        Assert.Equal(160, z.Stand.Bestand);
        Assert.Equal(111m + 150m + 74m, z.Stand.Wert);
        Assert.Equal(new Marge(0, 0, 0), z.Marge);
        Assert.Contains(await _db.Protokoll.ToListAsync(), p => p.Bereich == "Lager" && p.Aktion == "Storno zurückgebucht");
    }

    [Fact]
    public async Task Rechnung_geht_auch_bei_zu_wenig_Bestand_und_Artikel_steht_auf_nachbestellen()
    {
        var karte = await KarteAsync();
        await EinkaufAsync(karte, 10, 18.50m, 18.50m);
        await RechnungAsync(karte, 12);
        var u = await _lager.UebersichtAsync(2027);
        Assert.Equal(-2, u.Artikel.Single().Stand.Bestand);
        Assert.Equal(1, u.Nachbestellen);
        Assert.Equal(0, u.Lagerwert);
        Assert.Equal(new Marge(12, 54m, 22.20m), u.Artikel.Single().Marge);
    }

    [Fact]
    public async Task Gegenbuchung_des_Wareneinkaufs_nimmt_die_Stueck_wieder_heraus()
    {
        var karte = await KarteAsync();
        var a = await EinkaufAsync(karte, 50, 92.50m, 92.50m);
        await _ausgaben.GegenbuchenAsync(a, Tag, "falscher Lieferant", "Geri");
        var z = (await _lager.UebersichtAsync(2027)).Artikel.Single();
        Assert.Equal(0, z.Stand.Bestand);
        Assert.Equal(0, z.Stand.Wert);
        Assert.Contains(await _lager.BewegungenAsync(karte), b => b.Art == Lagerart.Gegenbuchung);
    }

    [Fact]
    public async Task Korrektur_braucht_Grund_und_geht_zum_Durchschnitt()
    {
        var karte = await KarteAsync();
        await EinkaufAsync(karte, 50, 92.50m, 92.50m);
        await Assert.ThrowsAsync<InvalidOperationException>(() => _lager.KorrigierenAsync(karte, Tag, -2, " ", "Geri"));
        await _lager.KorrigierenAsync(karte, Tag, -2, "Fehldruck", "Geri");
        var z = (await _lager.UebersichtAsync(2027)).Artikel.Single();
        Assert.Equal(48, z.Stand.Bestand);
        Assert.Equal(88.80m, z.Stand.Wert);
        Assert.Equal("Bestand korrigiert: Fehldruck", (await _lager.BewegungenAsync(karte)).First().Text);
    }

    [Fact]
    public async Task Wareneinkauf_aus_der_Bank_wird_nachgetragen()
    {
        var karte = await KarteAsync();
        var a = await _ausgaben.BuchenAsync(new NeueAusgabe("Laserwerk", Ausgabekategorien.Wareneinkauf, Tag, Tag, 100m, Zahlungsweg.Bank), "Geri");
        Assert.Equal(a, Assert.Single(await _lager.OhneZugangAsync()).AusgabeId);
        await Assert.ThrowsAsync<InvalidOperationException>(() => _lager.ZugangNachtragenAsync(a, [new(karte, 50, 120m)], true, "Geri"));
        await _lager.ZugangNachtragenAsync(a, [new(karte, 50, 90m)], true, "Geri");
        Assert.Equal(100m, (await _lager.UebersichtAsync(2027)).Artikel.Single().Stand.Wert);
        Assert.Empty(await _lager.OhneZugangAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => _lager.ZugangNachtragenAsync(a, [new(karte, 1, 1m)], true, "Geri"));
    }

    [Fact]
    public async Task Artikel_nur_beim_Wareneinkauf()
    {
        var karte = await KarteAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() => _ausgaben.BuchenAsync(
            new NeueAusgabe("Laserwerk", "Büro", Tag, Tag, 10m, Zahlungsweg.Bank, Waren: [new(karte, 1, 10m)]), "Geri"));
    }
}
