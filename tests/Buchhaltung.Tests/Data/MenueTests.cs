using Buchhaltung.Data;
using Buchhaltung.Data.Dienste;
using Buchhaltung.Data.Entities;
using Buchhaltung.Engine.Ampel;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Buchhaltung.Tests.Data;

public sealed class MenueTests : IDisposable
{
    private sealed class Uhr : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2027, 9, 15, 10, 0, 0, TimeSpan.Zero);
    }

    private readonly SqliteConnection _verbindung = new("DataSource=:memory:");
    private readonly BuchhaltungDb _db;
    private readonly string _ordner = Path.Combine(Path.GetTempPath(), "belege-" + Guid.NewGuid().ToString("N"));
    private readonly MenueDienst _menue;

    public MenueTests()
    {
        _verbindung.Open();
        _db = new BuchhaltungDb(new DbContextOptionsBuilder<BuchhaltungDb>().UseSqlite(_verbindung).Options);
        _db.Database.EnsureCreated();
        var uhr = new Uhr();
        var ablage = new Belegablage(_ordner);
        var grenzwerte = new GrenzwertDienst(_db, uhr);
        var ausgaben = new AusgabenDienst(_db, uhr, ablage, grenzwerte);
        var einst = new EinstellungDienst(_db, uhr);
        var einnahmen = new EinnahmenDienst(_db, uhr, einst);
        var uebersicht = new UebersichtDienst(_db, uhr, einnahmen, new AnlagenDienst(_db, uhr, ablage, ausgaben), grenzwerte);
        _menue = new MenueDienst(_db, uhr, uebersicht, einnahmen, new ArbeitszeitDienst(_db, uhr, einst), grenzwerte, einst);
    }

    public void Dispose()
    {
        _db.Dispose();
        _verbindung.Dispose();
        if (Directory.Exists(_ordner)) Directory.Delete(_ordner, true);
    }

    [Fact]
    public async Task Leere_Buchhaltung_hat_nur_Grenzwerte_zu_bestaetigen()
    {
        var m = await _menue.StandAsync();
        Assert.Equal(Ampelfarbe.Gelb, m["grenzwerte"].Punkt!.Farbe);
        Assert.Null(m["bank"].Punkt);
        Assert.Null(m["ausgaben"].Balken);
        Assert.NotNull(m[""].Balken);
        Assert.Equal(new Menuekachel(), m["anlagen"]);
    }

    [Fact]
    public async Task Ueberfaellige_DoubleOut_Rechnung_zaehlt_bei_Einnahmen()
    {
        _db.DoubleOutRechnungen.Add(new DoubleOutRechnungseintrag
        {
            Nummer = "2027-0011", Art = "Rechnung", Datum = new DateOnly(2027, 8, 1), Kunde = "DC Oche", Land = "AT", Leistung = "Abo",
            LeistungVon = new DateOnly(2027, 8, 1), LeistungBis = new DateOnly(2028, 7, 31), Netto = 380m, Brutto = 380m, Stand = "offen",
        });
        await _db.SaveChangesAsync();
        var m = await _menue.StandAsync();
        Assert.Equal((1, Ampelfarbe.Rot), (m["einnahmen"].Punkt!.Zahl, m["einnahmen"].Punkt!.Farbe));
        Assert.Null(m["rechnungen"].Punkt);
    }
}
