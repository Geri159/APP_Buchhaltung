using Buchhaltung.Data;
using Buchhaltung.Data.Dienste;
using Buchhaltung.Engine.Rechnungen;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Buchhaltung.Tests.Data;

public sealed class EinstellungTests : IDisposable
{
    private readonly SqliteConnection _verbindung = new("DataSource=:memory:");
    private readonly BuchhaltungDb _db;
    private readonly EinstellungDienst _e;

    public EinstellungTests()
    {
        _verbindung.Open();
        _db = new BuchhaltungDb(new DbContextOptionsBuilder<BuchhaltungDb>().UseSqlite(_verbindung).Options);
        _db.Database.EnsureCreated();
        _e = new EinstellungDienst(_db, TimeProvider.System);
    }

    public void Dispose()
    {
        _db.Dispose();
        _verbindung.Dispose();
    }

    [Fact]
    public async Task Firmenangaben_mit_neuen_Feldern_bleiben_erhalten_und_alte_JSON_lassen_sich_lesen()
    {
        await _e.SetzenAsync(EinstellungDienst.Firma, """{"Name":"Muster IT","Iban":"AT00"}""", "Geri");
        var alt = await _e.FirmaAsync();
        Assert.Equal("Muster IT", alt.Name);
        Assert.Equal("AT", alt.Land);

        await _e.FirmaSetzenAsync(alt with { Inhaber = "Geri", Beginn = new DateOnly(2027, 1, 1), Steuernummer = "12 345/6789" }, "Geri");
        var neu = await _e.FirmaAsync();
        Assert.Equal(new DateOnly(2027, 1, 1), neu.Beginn);
        Assert.Equal("12 345/6789", neu.Steuernummer);
    }

    [Fact]
    public async Task Logo_ersetzen_und_entfernen_steht_im_Protokoll()
    {
        await _e.LogoSetzenAsync([1, 2, 3], "image/png", "Geri");
        await _e.LogoSetzenAsync([1, 2, 3], "image/png", "Geri");   // gleich: kein neuer Eintrag
        await _e.LogoSetzenAsync([4, 5], "image/png", "Geri");
        Assert.Equal(new byte[] { 4, 5 }, (await _e.BriefkopfAsync()).Logo);
        await _e.LogoEntfernenAsync("Geri");
        Assert.Null((await _e.BriefkopfAsync()).Logo);
        var aktionen = await _db.Protokoll.Where(p => p.Schluessel == EinstellungDienst.Logo).Select(p => p.Aktion).ToListAsync();
        Assert.Equal(["Logo hochgeladen", "Logo ersetzt", "Logo entfernt"], aktionen);
    }

    [Fact]
    public async Task Logo_fuer_dunklen_Hintergrund_ist_getrennt_vom_Firmenlogo()
    {
        await _e.LogoSetzenAsync([1, 2, 3], "image/png", "Geri");
        await _e.LogoSetzenAsync(EinstellungDienst.LogoDunkel, [7, 8], "image/png", "Geri");
        Assert.Equal(new byte[] { 1, 2, 3 }, (await _e.BriefkopfAsync()).Logo);
        Assert.Equal(new byte[] { 7, 8 }, (await _e.LogoAsync(EinstellungDienst.LogoDunkel))!.Inhalt);
        await _e.LogoEntfernenAsync(EinstellungDienst.LogoDunkel, "Geri");
        Assert.Null(await _e.LogoAsync(EinstellungDienst.LogoDunkel));
        Assert.NotNull(await _e.LogoAsync());
        Assert.Equal(2, await _db.Protokoll.CountAsync(p => p.Schluessel == EinstellungDienst.LogoDunkel));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => _e.LogoAsync("Firma.Angaben"));
    }

    [Fact]
    public async Task Geheimer_Wert_landet_nicht_im_Protokoll()
    {
        await _e.SetzenAsync(EinstellungDienst.DoubleOutSchluessel, "verschluesselt-xyz", "Geri", geheim: true);
        var p = await _db.Protokoll.SingleAsync(x => x.Schluessel == EinstellungDienst.DoubleOutSchluessel);
        Assert.DoesNotContain("xyz", p.Text);
    }

    [Fact]
    public async Task DoubleOut_Verbindung_wird_gespeichert()
    {
        await _e.DoubleOutSetzenAsync(new DoubleOutVerbindung(DoubleOutArt.Https, "https://service.double-out.at", DoubleOutTakt.Taeglich), "Geri");
        var v = await _e.DoubleOutAsync();
        Assert.Equal(DoubleOutArt.Https, v.Art);
        Assert.Equal(DoubleOutTakt.Taeglich, v.Takt);
    }

    [Fact]
    public async Task E1a_Zuordnung_wird_gespeichert_und_geprueft()
    {
        Assert.True((await _e.E1aAsync()).IstVorschlag);
        var z = new Buchhaltung.Engine.Auswertung.E1aZuordnung(
            new Dictionary<string, string> { ["9160"] = "Reise", ["9225"] = "SVS", ["9230"] = "Übrige", ["9150"] = "Miete" },
            new Dictionary<string, string> { ["Büro"] = "9150", ["SVS"] = "9225", ["Software"] = "9230" });
        await _e.E1aSetzenAsync(z, "Geri");
        var gelesen = await _e.E1aAsync();
        Assert.Equal("9150", gelesen.KennzahlFuer("Büro"));
        Assert.Equal("9230", gelesen.KennzahlFuer("Fahrt"));
        Assert.Equal("Miete", gelesen.Kennzahlen["9150"]);
        await Assert.ThrowsAsync<InvalidOperationException>(() => _e.E1aSetzenAsync(z with { Abgang = "1234" }, "Geri"));
    }
}
