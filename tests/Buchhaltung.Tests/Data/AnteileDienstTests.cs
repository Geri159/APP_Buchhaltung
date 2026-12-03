using Buchhaltung.Data;
using Buchhaltung.Data.Dienste;
using Buchhaltung.Data.Entities;
using Buchhaltung.Engine.Ampel;
using Buchhaltung.Engine.Ea;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Buchhaltung.Tests.Data;

public sealed class AnteileDienstTests : IDisposable
{
    private sealed class Uhr(DateTimeOffset jetzt) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => jetzt;
    }

    private readonly SqliteConnection _verbindung = new("DataSource=:memory:");
    private readonly BuchhaltungDb _db;
    private readonly string _ordner = Path.Combine(Path.GetTempPath(), "belege-" + Guid.NewGuid().ToString("N"));
    private readonly AnteileDienst _anteile;
    private readonly AusgabenDienst _ausgaben;

    public AnteileDienstTests()
    {
        _verbindung.Open();
        _db = new BuchhaltungDb(new DbContextOptionsBuilder<BuchhaltungDb>().UseSqlite(_verbindung).Options);
        _db.Database.EnsureCreated();
        var uhr = new Uhr(new DateTimeOffset(2026, 12, 3, 10, 0, 0, TimeSpan.Zero));
        _ausgaben = new AusgabenDienst(_db, uhr, new Belegablage(_ordner), new GrenzwertDienst(_db, uhr));
        _anteile = new AnteileDienst(_db, uhr, _ausgaben);
    }

    public void Dispose()
    {
        _db.Dispose();
        _verbindung.Dispose();
        if (Directory.Exists(_ordner)) Directory.Delete(_ordner, true);
    }

    private static AnteilEingabe Strom(DateOnly? erste = null, int monate = 1) =>
        new("Stromanteil Büro", "Strom/Energie", Anteilsart.Prozent, 30m, 85m, 0m, monate, erste ?? new DateOnly(2026, 10, 31), null,
            "Server und Arbeitsplatz, Schätzung nach Messung");

    [Fact]
    public async Task Faellige_Anteile_werden_vorgeschlagen_aber_nicht_gebucht()
    {
        await _anteile.AnlegenAsync(Strom(), "Geri");
        var f = await _anteile.FaelligAsync();
        Assert.Equal([new DateOnly(2026, 10, 31), new DateOnly(2026, 11, 30)], f.Select(x => x.Stichtag));
        Assert.Equal(25.50m, f[0].Betrag);
        Assert.Equal("Stromanteil Büro 10/2026", f[0].Text);
        Assert.Empty(await _db.Ausgaben.ToListAsync());
        Assert.Equal(2, await AnteileDienst.AnzahlFaelligAsync(_db, new DateOnly(2026, 12, 3)));
    }

    [Fact]
    public async Task Bestaetigter_Anteil_wird_als_Ausgabe_mit_Berechnung_gebucht()
    {
        var id = await _anteile.AnlegenAsync(Strom(), "Geri");
        var ausgabeId = await _anteile.BuchenAsync(id, new DateOnly(2026, 10, 31), 92.40m, new NeuerBeleg("strom.pdf", "%PDF-1.4 Strom"u8.ToArray()), "Geri");
        var a = await _db.Ausgaben.SingleAsync(x => x.Id == ausgabeId);
        Assert.Equal(27.72m, a.Betrag);
        Assert.Equal(new DateOnly(2026, 10, 31), a.Bezahlt);
        Assert.Equal(Zahlungsweg.Privat, a.Zahlungsweg);
        Assert.Equal("Strom/Energie", a.Kategorie);
        Assert.NotNull(a.BelegId);
        Assert.Contains("30 % von 92,40 € = 27,72 €", a.Notiz);
        Assert.Contains("Schätzung nach Messung", a.Notiz);
        Assert.Equal([new DateOnly(2026, 11, 30)], (await _anteile.FaelligAsync()).Select(x => x.Stichtag));
        Assert.Contains(await _db.Protokoll.ToListAsync(), p => p.Bereich == "Anteil" && p.Aktion == "gebucht");
    }

    [Fact]
    public async Task Ein_Stichtag_kann_nur_einmal_erledigt_werden()
    {
        var id = await _anteile.AnlegenAsync(Strom(), "Geri");
        await _anteile.BuchenAsync(id, new DateOnly(2026, 10, 31), null, null, "Geri");
        await Assert.ThrowsAsync<InvalidOperationException>(() => _anteile.BuchenAsync(id, new DateOnly(2026, 10, 31), null, null, "Geri"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => _anteile.UeberspringenAsync(id, new DateOnly(2026, 10, 31), "doppelt", "Geri"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => _anteile.BuchenAsync(id, new DateOnly(2026, 12, 31), null, null, "Geri"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => _anteile.BuchenAsync(id, new DateOnly(2026, 11, 15), null, null, "Geri"));
    }

    [Fact]
    public async Task Uebersprungener_Stichtag_wird_nicht_mehr_vorgeschlagen()
    {
        var id = await _anteile.AnlegenAsync(Strom(), "Geri");
        await Assert.ThrowsAsync<InvalidOperationException>(() => _anteile.UeberspringenAsync(id, new DateOnly(2026, 11, 30), " ", "Geri"));
        await _anteile.UeberspringenAsync(id, new DateOnly(2026, 11, 30), "Urlaub, Server aus", "Geri");
        Assert.Equal([new DateOnly(2026, 10, 31)], (await _anteile.FaelligAsync()).Select(x => x.Stichtag));
        Assert.Empty(await _db.Ausgaben.ToListAsync());
    }

    [Fact]
    public async Task Pausierte_Vorlage_schlaegt_nichts_vor()
    {
        var id = await _anteile.AnlegenAsync(Strom(), "Geri");
        await _anteile.AktivSetzenAsync(id, false, "Geri");
        Assert.Empty(await _anteile.FaelligAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => _anteile.BuchenAsync(id, new DateOnly(2026, 10, 31), null, null, "Geri"));
    }

    [Fact]
    public async Task Neuer_Rhythmus_muss_nach_dem_letzten_erledigten_Stichtag_beginnen()
    {
        var id = await _anteile.AnlegenAsync(Strom(), "Geri");
        await _anteile.BuchenAsync(id, new DateOnly(2026, 10, 31), null, null, "Geri");
        await Assert.ThrowsAsync<InvalidOperationException>(() => _anteile.AendernAsync(id, Strom(new DateOnly(2026, 9, 30), 3), "Geri"));
        await _anteile.AendernAsync(id, Strom(new DateOnly(2026, 12, 31), 3) with { Prozent = 25m }, "Geri");
        var v = await _db.Anteilsvorlagen.SingleAsync();
        Assert.Equal(3, v.IntervallMonate);
        Assert.Equal(25m, v.Prozent);
        Assert.Empty(await _anteile.FaelligAsync());
        // Die gebuchte Ausgabe bleibt, wie sie war.
        Assert.Equal(25.50m, (await _db.Ausgaben.SingleAsync()).Betrag);
        Assert.Contains(await _db.Protokoll.ToListAsync(), p => p.Aktion == "Vorlage geändert");
    }

    [Fact]
    public async Task Gesamtkosten_ersetzen_geht_nur_bei_Prozent()
    {
        var id = await _anteile.AnlegenAsync(new AnteilEingabe("Serveranteil", "Server/Hosting", Anteilsart.Fixbetrag, 0m, 0m, 15m, 1,
            new DateOnly(2026, 11, 1), null, null), "Geri");
        await Assert.ThrowsAsync<InvalidOperationException>(() => _anteile.BuchenAsync(id, new DateOnly(2026, 11, 1), 50m, null, "Geri"));
        await _anteile.BuchenAsync(id, new DateOnly(2026, 11, 1), null, null, "Geri");
        Assert.Equal(15m, (await _db.Ausgaben.SingleAsync()).Betrag);
    }

    [Fact]
    public void Ausgaben_Kachel_zeigt_gelben_Kreis_fuer_faellige_Anteile()
    {
        var k = Menuestand.Ausgaben(0, 0, 2);
        Assert.Equal(2, k.Punkt!.Zahl);
        Assert.Equal(Ampelfarbe.Gelb, k.Punkt.Farbe);
        Assert.Equal("2 Anteile fällig", k.Punkt.Hinweis);
        Assert.Equal("1 Anteil fällig · 1 ohne Beleg", Menuestand.Ausgaben(1, 2, 1).Punkt!.Hinweis);
    }
}
