using Buchhaltung.Data;
using Buchhaltung.Data.Dienste;
using Buchhaltung.Data.Entities;
using Buchhaltung.Engine.Fahrten;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Buchhaltung.Tests.Data;

/// <summary>Fahrt per Standort und Kilometerstand: begonnene Fahrt in der Datenbank, Routendienst nachgebaut.</summary>
public sealed class LaufendeFahrtTests : IDisposable
{
    private sealed class Uhr(DateTimeOffset jetzt) : TimeProvider
    {
        public DateTimeOffset Jetzt = jetzt;
        public override DateTimeOffset GetUtcNow() => Jetzt;
    }

    private sealed class FalscherRoutendienst : IRoutendienst
    {
        public bool Eingerichtet = true;
        public bool Kaputt;
        public decimal Km = 56.3m;
        public readonly List<string> Aufrufe = [];

        public Task<bool> EingerichtetAsync(CancellationToken ct = default) => Task.FromResult(Eingerichtet);

        public Task<Routenergebnis> StreckeAsync(Punkt von, Punkt nach, CancellationToken ct = default)
        {
            Aufrufe.Add("strecke");
            if (Kaputt) throw new HttpRequestException("Routendienst antwortet 503");
            return Task.FromResult(new Routenergebnis(Km, 42, Routenwahl.Schnellste));
        }

        public Task<string?> AnschriftAsync(Punkt ort, CancellationToken ct = default)
        {
            Aufrufe.Add("anschrift");
            if (Kaputt) throw new HttpRequestException("Routendienst antwortet 503");
            return Task.FromResult<string?>(ort.Breite < 46.7 ? "Bahnhofstraße 5, 9020 Klagenfurt" : "Hauptplatz 1, 9400 Wolfsberg");
        }
    }

    private static readonly Punkt Klagenfurt = new(46.6247, 14.3053, 12);
    private static readonly Punkt Wolfsberg = new(46.8406, 14.8442, 8);

    private readonly SqliteConnection _verbindung = new("DataSource=:memory:");
    private readonly BuchhaltungDb _db;
    private readonly string _ordner = Path.Combine(Path.GetTempPath(), "belege-" + Guid.NewGuid().ToString("N"));
    private readonly Uhr _uhr = new(new DateTimeOffset(2026, 12, 14, 7, 12, 0, TimeSpan.Zero));
    private readonly FalscherRoutendienst _route = new();
    private readonly FahrtenDienst _fahrten;
    private readonly LaufendeFahrtDienst _dienst;

    public LaufendeFahrtTests()
    {
        _verbindung.Open();
        _db = new BuchhaltungDb(new DbContextOptionsBuilder<BuchhaltungDb>().UseSqlite(_verbindung).Options);
        _db.Database.EnsureCreated();
        var grenzwerte = new GrenzwertDienst(_db, _uhr);
        _fahrten = new FahrtenDienst(_db, _uhr, new AusgabenDienst(_db, _uhr, new Belegablage(_ordner), grenzwerte), grenzwerte);
        _dienst = new LaufendeFahrtDienst(_db, _uhr, _route, _fahrten);
    }

    public void Dispose()
    {
        _db.Dispose();
        _verbindung.Dispose();
        if (Directory.Exists(_ordner)) Directory.Delete(_ordner, true);
    }

    [Fact]
    public async Task Abfahrt_bleibt_gespeichert_und_Ankunft_schlaegt_Anschriften_und_Strecke_vor()
    {
        await _dienst.AbfahrtAsync("Geri", Klagenfurt, 45120);
        // Seite neu geladen: die Fahrt kommt aus der Datenbank zurück.
        var l = await _dienst.LesenAsync("Geri");
        Assert.NotNull(l);
        Assert.False(l.Angekommen);
        Assert.Equal("Bahnhofstraße 5, 9020 Klagenfurt", l.StartAnschrift);
        Assert.Equal(45120, l.StandBeginn);

        _uhr.Jetzt = _uhr.Jetzt.AddMinutes(49);
        l = await _dienst.AnkunftAsync("Geri", Wolfsberg);
        Assert.True(l.Angekommen);
        Assert.Equal("Hauptplatz 1, 9400 Wolfsberg", l.ZielAnschrift);
        Assert.Equal(56.3m, l.KmBerechnet);
        Assert.Equal("Schnellste", l.Route);
        Assert.Null(l.Hinweis);
        Assert.Contains(await _db.Protokoll.ToListAsync(), p => p.Aktion == "Ankunft per Standort" && p.Text!.Contains("Hauptplatz 1"));
    }

    [Fact]
    public async Task Nur_eine_laufende_Fahrt_je_Benutzer()
    {
        await _dienst.AbfahrtAsync("Geri", Klagenfurt);
        await Assert.ThrowsAsync<InvalidOperationException>(() => _dienst.AbfahrtAsync("Geri", Klagenfurt));
        await _dienst.AbfahrtAsync("Anna", Klagenfurt);
        await Assert.ThrowsAsync<InvalidOperationException>(() => _dienst.AnkunftAsync("Niemand", Wolfsberg));
    }

    [Fact]
    public async Task Gespeichert_mit_Kilometerstand_zaehlt_der_Tacho_und_die_Route_bleibt_als_Nachweis()
    {
        await _dienst.AbfahrtAsync("Geri", Klagenfurt, 45120);
        await _dienst.AnkunftAsync("Geri", Wolfsberg, 45178);
        var l = (await _dienst.LesenAsync("Geri"))!;
        var id = await _dienst.SpeichernAsync("Geri", new FahrtEingabe(new(2026, 12, 14), l.StartAnschrift!, l.ZielAnschrift!, "Einschulung", 56.3m, true, null,
            l.StandBeginn, l.StandEnde));
        var f = await _db.Fahrten.SingleAsync(x => x.Id == id);
        Assert.Equal(58m, f.Km);
        Assert.False(f.HinUndZurueck);
        Assert.Equal(56.3m, f.KmBerechnet);
        Assert.Equal(45120, f.StandBeginn);
        Assert.Equal(45178, f.StandEnde);
        Assert.Null(await _dienst.LesenAsync("Geri"));
        Assert.Contains(await _db.Protokoll.ToListAsync(), p => p.Aktion == "Kilometer abweichend");
    }

    [Fact]
    public async Task Ohne_Routendienst_nur_Koordinaten_und_ohne_Anfrage()
    {
        _route.Eingerichtet = false;
        await _dienst.AbfahrtAsync("Geri", Klagenfurt);
        var l = await _dienst.AnkunftAsync("Geri", Wolfsberg);
        Assert.Null(l.StartAnschrift);
        Assert.Null(l.KmBerechnet);
        Assert.Empty(_route.Aufrufe);
        Assert.Equal(Wolfsberg.Breite, l.ZielBreite);
    }

    [Fact]
    public async Task Routendienst_nicht_erreichbar_gibt_Hinweis_statt_Fehler()
    {
        await _dienst.AbfahrtAsync("Geri", Klagenfurt);
        _route.Kaputt = true;
        var l = await _dienst.AnkunftAsync("Geri", Wolfsberg);
        Assert.Null(l.KmBerechnet);
        Assert.Contains("Kilometer selbst eintragen", l.Hinweis);
    }

    [Fact]
    public async Task Grosse_Abweichung_Tacho_zu_Route_gibt_Hinweis()
    {
        await _dienst.AbfahrtAsync("Geri", Klagenfurt, 45120);
        var l = await _dienst.AnkunftAsync("Geri", Wolfsberg, 45200);
        Assert.Contains("Es zählt der Kilometerstand", l.Hinweis);
    }

    [Fact]
    public async Task Ende_kleiner_als_Beginn_wird_abgelehnt()
    {
        await _dienst.AbfahrtAsync("Geri", Klagenfurt, 45120);
        await Assert.ThrowsAsync<InvalidOperationException>(() => _dienst.AnkunftAsync("Geri", Wolfsberg, 45100));
    }

    [Fact]
    public async Task Abbrechen_verwirft_die_begonnene_Fahrt_und_steht_im_Protokoll()
    {
        await _dienst.AbfahrtAsync("Geri", Klagenfurt);
        await _dienst.AbbrechenAsync("Geri");
        Assert.Null(await _dienst.LesenAsync("Geri"));
        Assert.Empty(await _db.Fahrten.ToListAsync());
        Assert.Contains(await _db.Protokoll.ToListAsync(), p => p.Aktion == "Fahrt per Standort abgebrochen");
    }

    [Fact]
    public async Task Speichern_vor_der_Ankunft_geht_nicht()
    {
        await _dienst.AbfahrtAsync("Geri", Klagenfurt);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _dienst.SpeichernAsync("Geri", new FahrtEingabe(new(2026, 12, 14), "A", "B", "C", 10m, false, null)));
    }

    [Fact]
    public async Task Vorschlag_fuer_den_Beginn_ist_der_letzte_Endstand()
    {
        await _fahrten.AnlegenAsync(new FahrtEingabe(new(2026, 12, 1), "A", "B", "C", 0m, false, null, 45000, 45050), "Geri");
        await _fahrten.AnlegenAsync(new FahrtEingabe(new(2026, 12, 3), "B", "A", "C", 0m, false, null, 45070, 45120), "Geri");
        await _fahrten.AnlegenAsync(new FahrtEingabe(new(2026, 12, 2), "A", "C", "ohne Stand", 12m, false, null), "Geri");
        Assert.Equal(45120, await _dienst.LetzterEndstandAsync());
        Assert.Equal(45050, await _fahrten.VorigerEndstandAsync(new DateOnly(2026, 12, 2)));
        Assert.Null(await _fahrten.VorigerEndstandAsync(new DateOnly(2026, 11, 30)));
    }
}
