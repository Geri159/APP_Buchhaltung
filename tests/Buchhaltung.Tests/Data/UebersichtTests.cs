using Buchhaltung.Data;
using Buchhaltung.Data.Dienste;
using Buchhaltung.Data.Entities;
using Buchhaltung.Engine.Ampel;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Buchhaltung.Tests.Data;

public sealed class UebersichtTests : IDisposable
{
    private sealed class Uhr(DateTimeOffset jetzt) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => jetzt;
    }

    private readonly SqliteConnection _verbindung = new("DataSource=:memory:");
    private readonly BuchhaltungDb _db;
    private readonly string _ordner = Path.Combine(Path.GetTempPath(), "belege-" + Guid.NewGuid().ToString("N"));
    private readonly AusgabenDienst _ausgaben;
    private readonly UebersichtDienst _uebersicht;
    private readonly GrenzwertDienst _grenzwerte;

    public UebersichtTests()
    {
        _verbindung.Open();
        _db = new BuchhaltungDb(new DbContextOptionsBuilder<BuchhaltungDb>().UseSqlite(_verbindung).Options);
        _db.Database.EnsureCreated();
        var uhr = new Uhr(new DateTimeOffset(2027, 9, 15, 10, 0, 0, TimeSpan.Zero));
        var ablage = new Belegablage(_ordner);
        _grenzwerte = new GrenzwertDienst(_db, uhr);
        _ausgaben = new AusgabenDienst(_db, uhr, ablage, _grenzwerte);
        var einnahmen = new EinnahmenDienst(_db, uhr, new EinstellungDienst(_db, uhr));
        _uebersicht = new UebersichtDienst(_db, uhr, einnahmen, new AnlagenDienst(_db, uhr, ablage, _ausgaben), _grenzwerte);
    }

    public void Dispose()
    {
        _db.Dispose();
        _verbindung.Dispose();
        if (Directory.Exists(_ordner)) Directory.Delete(_ordner, true);
    }

    private void DoubleOut(string nummer, DateOnly datum, decimal brutto, DateOnly? bezahlt)
    {
        _db.DoubleOutRechnungen.Add(new DoubleOutRechnungseintrag
        {
            Nummer = nummer, Art = "Rechnung", Datum = datum, Kunde = "DC Oche", Land = "AT", Leistung = "Abo", LeistungVon = datum,
            LeistungBis = datum.AddYears(1), Netto = brutto, Brutto = brutto, Stand = bezahlt is null ? "offen" : "bezahlt",
        });
        if (bezahlt is { } b) _db.DoubleOutZahlungen.Add(new DoubleOutZahlung { Nummer = nummer, Datum = b, Betrag = brutto, Quelle = "Test" });
    }

    [Fact]
    public async Task Hochrechnung_nimmt_offene_Rechnungen_und_wiederkehrende_Ausgaben()
    {
        DoubleOut("2027-0010", new DateOnly(2027, 6, 1), 3000m, new DateOnly(2027, 6, 10));
        DoubleOut("2027-0011", new DateOnly(2027, 9, 1), 2000m, null);
        await _db.SaveChangesAsync();
        for (var m = 4; m <= 9; m++)
            await _ausgaben.BuchenAsync(new NeueAusgabe("Hetzner", "Server/Hosting", null, new DateOnly(2027, m, 12), 20m, Zahlungsweg.Bank), "Geri");

        var u = await _uebersicht.JahrAsync(2027, "Geri");

        Assert.True(u.Laufend);
        Assert.Equal(3000m, u.Einnahmen);
        Assert.Equal(120m, u.Ausgaben);
        Assert.Equal(2880m, u.Gewinn);
        Assert.Equal(2000m, u.Svs.Hochrechnung.OffeneEinnahmen);
        Assert.Equal(60m, u.Svs.Hochrechnung.WiederkehrendeAusgaben); // Okt., Nov., Dez.
        Assert.Equal(4820m, u.Svs.Stand.Wert);
        Assert.Equal(5000m, u.Kleinunternehmer.Stand.Wert);
        Assert.Equal(Ampelfarbe.Gruen, u.Svs.Stand.Farbe); // 4.820 von 6.613,20 = 72,9 % (gelb ab 75 %)
    }

    [Fact]
    public async Task Zu_erledigen_zeigt_Ausgaben_ohne_Beleg_ueberfaellige_Rechnungen_und_Grenzwerte()
    {
        DoubleOut("2027-0007", new DateOnly(2027, 8, 1), 380m, null);
        await _db.SaveChangesAsync();
        await _ausgaben.BuchenAsync(new NeueAusgabe("WKO", "WKO/Grundumlage", null, new DateOnly(2027, 9, 5), 49m, Zahlungsweg.Bank), "Geri");

        var u = await _uebersicht.JahrAsync(2027, "Geri");

        Assert.Contains(u.Aufgaben, a => a.Bereich == "Ausgaben" && a.Text.StartsWith("1 Ausgabe ohne Beleg"));
        Assert.Contains(u.Aufgaben, a => a.Bereich == "Einnahmen" && a.Text.Contains("2027-0007") && a.Dringend);
        Assert.Contains(u.Aufgaben, a => a.Bereich == "Grenzwerte");
        Assert.Equal("WKO", u.Letzte[0].Text);
        Assert.Equal(-49m, u.Letzte[0].Betrag);
    }

    [Fact]
    public async Task Vergangenes_Jahr_hat_keine_Hochrechnung()
    {
        DoubleOut("2026-0001", new DateOnly(2026, 6, 1), 500m, new DateOnly(2026, 6, 5));
        DoubleOut("2027-0001", new DateOnly(2027, 6, 1), 700m, null);
        await _db.SaveChangesAsync();

        var u = await _uebersicht.JahrAsync(2026, "Geri");

        Assert.False(u.Laufend);
        Assert.Equal(new DateOnly(2026, 12, 31), u.Stichtag);
        Assert.Equal(0m, u.Kleinunternehmer.Hochrechnung.OffeneEinnahmen);
        Assert.Equal(500m, u.Kleinunternehmer.Stand.Wert);
    }
}
