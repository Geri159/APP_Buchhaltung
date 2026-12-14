using Buchhaltung.Data;
using Buchhaltung.Data.Dienste;
using Buchhaltung.Data.Entities;
using Buchhaltung.Engine.Ea;
using Buchhaltung.Engine.Grenzwerte;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Buchhaltung.Tests.Data;

public sealed class FahrtenDienstTests : IDisposable
{
    private sealed class Uhr(DateTimeOffset jetzt) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => jetzt;
    }

    private readonly SqliteConnection _verbindung = new("DataSource=:memory:");
    private readonly BuchhaltungDb _db;
    private readonly string _ordner = Path.Combine(Path.GetTempPath(), "belege-" + Guid.NewGuid().ToString("N"));
    private readonly FahrtenDienst _fahrten;
    private readonly GrenzwertDienst _grenzwerte;
    private readonly Uhr _uhr = new(new DateTimeOffset(2026, 12, 14, 10, 0, 0, TimeSpan.Zero));

    public FahrtenDienstTests()
    {
        _verbindung.Open();
        _db = new BuchhaltungDb(new DbContextOptionsBuilder<BuchhaltungDb>().UseSqlite(_verbindung).Options);
        _db.Database.EnsureCreated();
        _grenzwerte = new GrenzwertDienst(_db, _uhr);
        _fahrten = new FahrtenDienst(_db, _uhr, new AusgabenDienst(_db, _uhr, new Belegablage(_ordner), _grenzwerte), _grenzwerte);
    }

    public void Dispose()
    {
        _db.Dispose();
        _verbindung.Dispose();
        if (Directory.Exists(_ordner)) Directory.Delete(_ordner, true);
    }

    private static FahrtEingabe Graz(DateOnly datum, int? kunde = null) =>
        new(datum, "Klagenfurt", "Graz", "Turnier Steiermark Cup", 139m, true, kunde);

    [Fact]
    public async Task Fahrt_wird_mit_Kunde_angelegt_und_hin_und_zurueck_verdoppelt()
    {
        var kunde = await new KundenDienst(_db, _uhr).SpeichernAsync(new Kunde { Name = "Dartverband Steiermark" }, "Geri");
        await _fahrten.AnlegenAsync(Graz(new(2026, 11, 18), kunde), "Geri");
        var z = Assert.Single(await _fahrten.ListeAsync(2026));
        Assert.Equal(278m, z.Fahrt.Km);
        Assert.Equal("Dartverband Steiermark", z.Kunde);
        Assert.False(z.IstGebucht);
        var k = Assert.Single(await _fahrten.JeKundeAsync(2026));
        Assert.Equal(278m, k.Km);
        Assert.Contains(await _db.Protokoll.ToListAsync(), p => p.Bereich == "Fahrt" && p.Aktion == "angelegt");
    }

    [Fact]
    public async Task Kilometergeld_wird_erst_nach_Bestaetigung_als_private_Ausgabe_zum_Monatsende_gebucht()
    {
        await _fahrten.AnlegenAsync(Graz(new(2026, 11, 18)), "Geri");
        await _fahrten.AnlegenAsync(new FahrtEingabe(new(2026, 11, 20), "Klagenfurt", "Villach", "Hardware abholen", 37m, true, null), "Geri");
        Assert.Empty(await _db.Ausgaben.ToListAsync());
        var v = Assert.Single(await _fahrten.VorschlaegeAsync("Geri"));
        Assert.Equal(352m, v.Km);
        Assert.Equal(176.00m, v.Betrag);
        Assert.Equal(1, await FahrtenDienst.AnzahlBuchbarAsync(_db, new DateOnly(2026, 12, 14)));

        var id = await _fahrten.BuchenAsync(2026, 11, new NeuerBeleg("Kilometergeld 2026-11.pdf", "%PDF-1.4 test"u8.ToArray()), "Geri");
        var a = await _db.Ausgaben.SingleAsync(x => x.Id == id);
        Assert.Equal(("Kilometergeld November 2026", "Fahrt", 176.00m, Zahlungsweg.Privat), (a.Text, a.Kategorie, a.Betrag, a.Zahlungsweg));
        Assert.Equal(new DateOnly(2026, 11, 30), a.Bezahlt);
        Assert.NotNull(a.BelegId);
        Assert.Contains("352,0 km × 0,50 €", a.Notiz);
        Assert.All(await _db.Fahrten.ToListAsync(), f => Assert.Equal(id, f.AusgabeId));
        Assert.Empty(await _fahrten.VorschlaegeAsync("Geri"));
        Assert.Equal(0, await FahrtenDienst.AnzahlBuchbarAsync(_db, new DateOnly(2026, 12, 14)));
    }

    [Fact]
    public async Task Laufender_Monat_ist_noch_nicht_buchbar()
    {
        await _fahrten.AnlegenAsync(Graz(new(2026, 12, 2)), "Geri");
        var e = await Assert.ThrowsAsync<InvalidOperationException>(() => _fahrten.BuchenAsync(2026, 12, null, "Geri"));
        Assert.Contains("Monatsende", e.Message);
    }

    [Fact]
    public async Task Kilometergeld_ueber_GWG_Grenze_wird_kein_Anlagegut()
    {
        await _fahrten.AnlegenAsync(new FahrtEingabe(new(2026, 10, 1), "Klagenfurt", "Hamburg", "Messe", 1200m, true, null), "Geri");
        var id = await _fahrten.BuchenAsync(2026, 10, null, "Geri");
        var a = await _db.Ausgaben.SingleAsync(x => x.Id == id);
        Assert.Equal(1200.00m, a.Betrag);
        Assert.Null(a.AnlageId);
        Assert.Empty(await _db.Anlagen.ToListAsync());
    }

    [Fact]
    public async Task Gebuchte_Fahrt_bleibt_offene_laesst_sich_aendern_und_verwerfen()
    {
        var gebucht = await _fahrten.AnlegenAsync(Graz(new(2026, 10, 3)), "Geri");
        await _fahrten.BuchenAsync(2026, 10, null, "Geri");
        await Assert.ThrowsAsync<InvalidOperationException>(() => _fahrten.AendernAsync(gebucht, Graz(new(2026, 10, 4)), "Geri"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => _fahrten.VerwerfenAsync(gebucht, "Geri"));

        var offen = await _fahrten.AnlegenAsync(Graz(new(2026, 11, 3)), "Geri");
        await _fahrten.AendernAsync(offen, Graz(new(2026, 11, 3)) with { KmEinfach = 140m }, "Geri");
        Assert.Equal(280m, (await _db.Fahrten.SingleAsync(f => f.Id == offen)).Km);
        await _fahrten.VerwerfenAsync(offen, "Geri");
        Assert.Single(await _fahrten.ListeAsync(2026));
        Assert.Contains(await _db.Protokoll.ToListAsync(), p => p.Aktion == "geändert");
        Assert.Contains(await _db.Protokoll.ToListAsync(), p => p.Aktion == "verworfen");
    }

    [Fact]
    public async Task Satz_kommt_aus_den_Grenzwerten_des_Jahres()
    {
        await _grenzwerte.JahrAnlegenAsync(2026, "Geri");
        await _grenzwerte.BestaetigenAsync(2026, GrenzwertArt.Kilometergeld, 0.42m, "Geri", "Test");
        await _fahrten.AnlegenAsync(new FahrtEingabe(new(2026, 11, 3), "A", "B", "C", 100m, false, null), "Geri");
        var v = Assert.Single(await _fahrten.VorschlaegeAsync("Geri"));
        Assert.Equal(42.00m, v.Betrag);
        Assert.False(await _fahrten.SatzBestaetigtAsync(2026));
    }

    [Fact]
    public async Task Csv_enthaelt_Fahrten_mit_Stand()
    {
        await _fahrten.AnlegenAsync(Graz(new(2026, 11, 18)), "Geri");
        var csv = System.Text.Encoding.UTF8.GetString(await _fahrten.CsvAsync(2026));
        Assert.Contains("Datum;Von;Nach;Zweck;Kunde;Hin und zurück;Km-Stand Beginn;Km-Stand Ende;Km;Kilometergeld;Stand", csv);
        Assert.Contains("18.11.2026;Klagenfurt;Graz;Turnier Steiermark Cup;;ja;;;278,0;139,00;offen", csv);
    }

    [Fact]
    public async Task Mit_Kilometerstand_gelten_die_Kilometer_aus_der_Differenz_und_nie_doppelt()
    {
        var id = await _fahrten.AnlegenAsync(new FahrtEingabe(new(2026, 11, 18), "Klagenfurt", "Graz", "Turnier", 139m, true, null, 45000, 45281), "Geri");
        var f = (await _fahrten.ListeAsync(2026)).Single(z => z.Fahrt.Id == id).Fahrt;
        Assert.Equal(281m, f.Km);
        Assert.False(f.HinUndZurueck);
        Assert.Equal(45000, f.StandBeginn);
        Assert.Contains(await _db.Protokoll.ToListAsync(), p => p.Text!.Contains("Kilometerstand 45.000–45.281"));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _fahrten.AnlegenAsync(new FahrtEingabe(new(2026, 11, 19), "A", "B", "C", 10m, false, null, 45300, 45290), "Geri"));
        var csv = System.Text.Encoding.UTF8.GetString(await _fahrten.CsvAsync(2026));
        Assert.Contains("Km-Stand Beginn", csv);
        Assert.Contains("45000;45281", csv);
    }

    [Fact]
    public async Task Gegenbuchung_des_Kilometergelds_oeffnet_die_Fahrten_des_Monats_wieder()
    {
        var fahrt = await _fahrten.AnlegenAsync(Graz(new(2026, 11, 18)), "Geri");
        var andere = await _fahrten.AnlegenAsync(Graz(new(2026, 10, 7)), "Geri");
        await _fahrten.BuchenAsync(2026, 10, null, "Geri");
        var id = await _fahrten.BuchenAsync(2026, 11, null, "Geri");
        await Assert.ThrowsAsync<InvalidOperationException>(() => _fahrten.VerwerfenAsync(fahrt, "Geri"));

        var ausgaben = new AusgabenDienst(_db, _uhr, new Belegablage(_ordner), _grenzwerte);
        await ausgaben.GegenbuchenAsync(id, new DateOnly(2026, 12, 14), "Kilometer falsch", "Geri");

        var f = await _db.Fahrten.AsNoTracking().SingleAsync(x => x.Id == fahrt);
        Assert.Null(f.AusgabeId);
        Assert.NotNull((await _db.Fahrten.AsNoTracking().SingleAsync(x => x.Id == andere)).AusgabeId);
        var protokoll = await _db.Protokoll.ToListAsync();
        Assert.Contains(protokoll, p => p.Aktion == "wieder offen" && p.Schluessel == fahrt.ToString() && p.Text!.Contains($"Ausgabe {id}"));
        Assert.Contains(protokoll, p => p.Aktion == "Kilometergeld aufgehoben" && p.Schluessel == "2026-11");

        // Wieder offen: änderbar und neu buchbar, das neue Kilometergeld steht wieder zum Monatsende.
        await _fahrten.AendernAsync(fahrt, Graz(new(2026, 11, 18)) with { KmEinfach = 120m }, "Geri");
        var v = Assert.Single(await _fahrten.VorschlaegeAsync("Geri"));
        Assert.Equal((2026, 11, 240m), (v.Jahr, v.Monat, v.Km));
        var neu = await _fahrten.BuchenAsync(2026, 11, null, "Geri");
        Assert.Equal(120.00m, (await _db.Ausgaben.SingleAsync(x => x.Id == neu)).Betrag);
        Assert.Equal(new DateOnly(2026, 11, 30), (await _db.Ausgaben.SingleAsync(x => x.Id == neu)).Bezahlt);
    }
}
