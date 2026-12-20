using Buchhaltung.Data;
using Buchhaltung.Data.Dienste;
using Buchhaltung.Data.Entities;
using Buchhaltung.Engine.Grenzwerte;
using Buchhaltung.Engine.Steuer;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Buchhaltung.Tests.Data;

public sealed class SteuerDienstTests : IDisposable
{
    private sealed class Uhr(DateTimeOffset jetzt) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => jetzt;
    }

    private readonly SqliteConnection _verbindung = new("DataSource=:memory:");
    private readonly BuchhaltungDb _db;
    private readonly string _ordner = Path.Combine(Path.GetTempPath(), "belege-" + Guid.NewGuid().ToString("N"));
    private readonly AusgabenDienst _ausgaben;
    private readonly SteuerDienst _steuer;
    private readonly GrenzwertDienst _grenzwerte;

    public SteuerDienstTests()
    {
        _verbindung.Open();
        _db = new BuchhaltungDb(new DbContextOptionsBuilder<BuchhaltungDb>().UseSqlite(_verbindung).Options);
        _db.Database.EnsureCreated();
        var uhr = new Uhr(new DateTimeOffset(2027, 9, 15, 10, 0, 0, TimeSpan.Zero));
        var ablage = new Belegablage(_ordner);
        _grenzwerte = new GrenzwertDienst(_db, uhr);
        _ausgaben = new AusgabenDienst(_db, uhr, ablage, _grenzwerte);
        var einst = new EinstellungDienst(_db, uhr);
        var einnahmen = new EinnahmenDienst(_db, uhr, einst);
        var uebersicht = new UebersichtDienst(_db, uhr, einnahmen, new AnlagenDienst(_db, uhr, ablage, _ausgaben), _grenzwerte);
        _steuer = new SteuerDienst(_db, uhr, uebersicht, _grenzwerte, einst, einnahmen);
    }

    public void Dispose()
    {
        _db.Dispose();
        _verbindung.Dispose();
        if (Directory.Exists(_ordner)) Directory.Delete(_ordner, true);
    }

    [Fact]
    public async Task Vorschau_nimmt_Saetze_aus_den_Grenzwerten_und_SVS_aus_den_Ausgaben()
    {
        await _ausgaben.BuchenAsync(new NeueAusgabe("SVS Unfallversicherung Q1", "SVS", null, new DateOnly(2027, 2, 28), 38.85m, Zahlungsweg.Bank), "Geri");
        var l = await _steuer.JahrAsync(2027, "Geri");
        Assert.True(l.Laufend);
        Assert.Equal(13846m, l.Saetze.Tarif[0].Bis); // Steuertabelle 2027 aus der Vorlage
        Assert.Equal(38.85m, l.Vorschau.Svs.Bezahlt);
        Assert.Equal(-38.85m, l.Gewinn);
        Assert.False(l.Vorschau.Svs.Pflicht);
        Assert.NotNull(l.Vorschau.RuecklageJeMonat);
        Assert.Contains(GrenzwertArt.EstSatz2, l.Unbestaetigt);

        // Ein bestätigter Satz gilt statt der Vorlage.
        await _grenzwerte.BestaetigenAsync(2027, GrenzwertArt.EstStufe1Bis, 14000m, "Geri", "Tarif 2027");
        l = await _steuer.JahrAsync(2027, "Geri");
        Assert.Equal(14000m, l.Saetze.Tarif[0].Bis);
        Assert.DoesNotContain(GrenzwertArt.EstStufe1Bis, l.Unbestaetigt);
    }

    [Fact]
    public async Task Eigene_Angaben_werden_je_Jahr_gespeichert()
    {
        await _steuer.EingabenSetzenAsync(2027, new Steuereingaben(34000m, 500m, true, true), "Geri");
        Assert.Equal(new Steuereingaben(34000m, 500m, true, true), await _steuer.EingabenAsync(2027));
        Assert.Equal(new Steuereingaben(), await _steuer.EingabenAsync(2026));
        await Assert.ThrowsAsync<InvalidOperationException>(() => _steuer.EingabenSetzenAsync(2027, new Steuereingaben(-1m), "Geri"));

        // Zurückgelegt allein ändern: die übrigen Angaben bleiben.
        await _steuer.ZurueckgelegtSetzenAsync(2027, 1200m, "Geri");
        Assert.Equal(new Steuereingaben(34000m, 500m, true, true, Zurueckgelegt: 1200m), await _steuer.EingabenAsync(2027));
        await Assert.ThrowsAsync<InvalidOperationException>(() => _steuer.ZurueckgelegtSetzenAsync(2027, -5m, "Geri"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => _steuer.ZurueckgelegtSetzenAsync(2027, 1.005m, "Geri"));
        Assert.Contains(await _db.Protokoll.ToListAsync(), p => p.Schluessel == "Steuer.Eingaben.2027");
    }

    [Fact]
    public async Task Gewaehlte_Gewinnermittlung_wird_je_Jahr_gespeichert_und_der_Vergleich_nimmt_Wareneinkauf_und_Fahrt()
    {
        await _ausgaben.BuchenAsync(new NeueAusgabe("Zubehör", "Wareneinkauf", null, new DateOnly(2027, 3, 1), 120m, Zahlungsweg.Bank), "Geri");
        await _ausgaben.BuchenAsync(new NeueAusgabe("Kilometergeld März", "Fahrt", null, new DateOnly(2027, 3, 31), 45m, Zahlungsweg.Privat), "Geri");
        await _steuer.EingabenSetzenAsync(2027, new Steuereingaben(Dienstleistungsbetrieb: false, Methode: Gewinnermittlung.Kleinunternehmerpauschalierung), "Geri");

        var l = await _steuer.JahrAsync(2027, "Geri");
        Assert.Equal(Gewinnermittlung.Kleinunternehmerpauschalierung, l.Gewaehlt.Art);
        Assert.Same(l.Gewaehlt.Vorschau, l.Vorschau);
        Assert.False(l.Vergleich.Dienstleistung);
        Assert.Equal(120m, l.Vergleich.Basis.Wareneinkauf);
        Assert.Equal(45m, l.Vergleich.Basis.Kilometergeld);
        Assert.Equal(45m, l.Pauschalsaetze.KuSatzSonst);
        Assert.Equal(Gewinnermittlung.EchteAusgaben, (await _steuer.EingabenAsync(2026)).Methode);
    }
}
