using Buchhaltung.Data;
using Buchhaltung.Data.Dienste;
using Buchhaltung.Data.Entities;
using Buchhaltung.Engine.Anlagen;
using Buchhaltung.Engine.Ea;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Buchhaltung.Tests.Data;

public sealed class AusgabenTests : IDisposable
{
    private sealed class Uhr(DateTimeOffset jetzt) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => jetzt;
    }

    private readonly SqliteConnection _verbindung = new("DataSource=:memory:");
    private readonly BuchhaltungDb _db;
    private readonly string _ordner = Path.Combine(Path.GetTempPath(), "belege-" + Guid.NewGuid().ToString("N"));
    private readonly AusgabenDienst _ausgaben;
    private static readonly byte[] Pdf = "%PDF-1.4 Testbeleg"u8.ToArray();

    public AusgabenTests()
    {
        _verbindung.Open();
        _db = new BuchhaltungDb(new DbContextOptionsBuilder<BuchhaltungDb>().UseSqlite(_verbindung).Options);
        _db.Database.EnsureCreated();
        var uhr = new Uhr(new DateTimeOffset(2027, 9, 15, 10, 0, 0, TimeSpan.Zero));
        _ausgaben = new AusgabenDienst(_db, uhr, new Belegablage(_ordner), new GrenzwertDienst(_db, uhr));
    }

    public void Dispose()
    {
        _db.Dispose();
        _verbindung.Dispose();
        if (Directory.Exists(_ordner)) Directory.Delete(_ordner, true);
    }

    private static NeueAusgabe Hetzner(decimal betrag = 18.90m, NeuerBeleg? beleg = null, int? nd = null) =>
        new("Hetzner Online · Server CX22", "Server/Hosting", new DateOnly(2027, 9, 1), new DateOnly(2027, 9, 12), betrag, Zahlungsweg.Bank, beleg, nd);

    [Fact]
    public async Task Ausgabe_mit_Beleg_wird_gebucht_und_Beleg_mit_Pruefsumme_abgelegt()
    {
        var id = await _ausgaben.BuchenAsync(Hetzner(beleg: new NeuerBeleg("rechnung.pdf", Pdf)), "Geri");
        var zeile = Assert.Single(await _ausgaben.ListeAsync(2027));
        Assert.Equal(id, zeile.Buchung.Id);
        Assert.NotNull(zeile.Beleg);
        Assert.Equal("application/pdf", zeile.Beleg!.Typ);
        var (inhalt, _) = await _ausgaben.BelegLesenAsync(zeile.Beleg.Id);
        Assert.Equal(Pdf, inhalt);
        Assert.NotNull(await _ausgaben.GleicherBelegAsync(Pdf));
        Assert.Contains(await _db.Protokoll.ToListAsync(), p => p.Bereich == "Ausgabe" && p.Aktion == "gebucht");
    }

    [Fact]
    public async Task Veraenderter_Beleg_wird_erkannt()
    {
        await _ausgaben.BuchenAsync(Hetzner(beleg: new NeuerBeleg("rechnung.pdf", Pdf)), "Geri");
        var beleg = await _db.Belege.SingleAsync();
        await File.WriteAllBytesAsync(Path.Combine(_ordner, beleg.Datei), "%PDF-1.4 gefälscht"u8.ToArray());
        await Assert.ThrowsAsync<InvalidOperationException>(() => _ausgaben.BelegLesenAsync(beleg.Id));
    }

    [Fact]
    public async Task Ueber_der_GWG_Grenze_entsteht_ein_Anlagegut()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => _ausgaben.BuchenAsync(Hetzner(1499m), "Geri"));
        await _ausgaben.BuchenAsync(Hetzner(1499m, nd: 3), "Geri");
        await _ausgaben.BuchenAsync(Hetzner(1000m), "Geri");   // genau an der Grenze: sofort Ausgabe
        var anlage = await _db.Anlagen.SingleAsync();
        Assert.Equal("A-001", anlage.Nummer);
        Assert.Equal(1499m, anlage.Anschaffungskosten);
        var liste = await _ausgaben.ListeAsync(2027);
        Assert.Equal("A-001", liste.Single(z => z.IstAnlage).Anlagenummer);
        Assert.Single(liste, z => !z.IstAnlage);
    }

    [Fact]
    public async Task Gegenbuchung_hebt_auf_und_geht_nur_einmal()
    {
        var id = await _ausgaben.BuchenAsync(Hetzner(), "Geri");
        await Assert.ThrowsAsync<InvalidOperationException>(() => _ausgaben.GegenbuchenAsync(id, new DateOnly(2027, 9, 13), "", "Geri"));
        await _ausgaben.GegenbuchenAsync(id, new DateOnly(2027, 9, 13), "doppelt erfasst", "Geri");
        await Assert.ThrowsAsync<InvalidOperationException>(() => _ausgaben.GegenbuchenAsync(id, new DateOnly(2027, 9, 14), "nochmal", "Geri"));
        var liste = await _ausgaben.ListeAsync(2027);
        Assert.Equal(0m, liste.Sum(z => z.Buchung.Betrag));
        Assert.True(liste.Single(z => z.Buchung.Id == id).Aufgehoben);
        Assert.Equal(2, await _db.Ausgaben.CountAsync());   // nichts gelöscht
    }

    [Fact]
    public async Task Beleg_nachreichen_nur_einmal()
    {
        var id = await _ausgaben.BuchenAsync(Hetzner(), "Geri");
        await _ausgaben.BelegNachreichenAsync(id, new NeuerBeleg("foto.png", [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2]), "Geri");
        await Assert.ThrowsAsync<InvalidOperationException>(() => _ausgaben.BelegNachreichenAsync(id, new NeuerBeleg("b.pdf", Pdf), "Geri"));
        Assert.Equal("image/png", (await _ausgaben.ListeAsync(2027)).Single().Beleg!.Typ);
    }

    [Fact]
    public async Task Falsche_Dateien_und_Zukunft_werden_abgelehnt()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => _ausgaben.BuchenAsync(Hetzner(beleg: new NeuerBeleg("x.exe", "MZ"u8.ToArray())), "Geri"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => _ausgaben.BuchenAsync(Hetzner() with { Bezahlt = new DateOnly(2027, 10, 1) }, "Geri"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => _ausgaben.BuchenAsync(Hetzner(-5m), "Geri"));
        Assert.Empty(await _db.Ausgaben.ToListAsync());
    }

    [Fact]
    public void Anlagennummer_zaehlt_weiter() =>
        Assert.Equal("A-011", Anlagennummer.Naechste(["A-001", "A-010", "X-99"]));

    [Theory]
    [InlineData("%PDF-1.7", "application/pdf")]
    [InlineData("RIFF....WEBPVP8 ", "image/webp")]
    [InlineData("....ftypheic....", "image/heic")]
    [InlineData("<html>", null)]
    public void Belegart_wird_am_Inhalt_erkannt(string anfang, string? typ) =>
        Assert.Equal(typ, Belegdatei.Erkennen(System.Text.Encoding.ASCII.GetBytes(anfang))?.Typ);
}
