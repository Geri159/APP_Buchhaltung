using System.Net;
using System.Text;
using Buchhaltung.Data;
using Buchhaltung.Data.Dienste;
using Buchhaltung.Engine.Fahrten;
using Buchhaltung.Web.Dienste;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace Buchhaltung.Tests.Web;

/// <summary>OpenRouteService nachgebaut: prüft Adresse, Schlüssel im Header (nie in der Adresse) und Routenwahl.</summary>
public sealed class OrsRoutendienstTests : IDisposable
{
    private sealed class FalschesOrs : HttpMessageHandler
    {
        public readonly List<(HttpRequestMessage Anfrage, string Inhalt)> Anfragen = [];
        public HttpStatusCode Status = HttpStatusCode.OK;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage anfrage, CancellationToken ct)
        {
            Anfragen.Add((anfrage, anfrage.Content is null ? "" : await anfrage.Content.ReadAsStringAsync(ct)));
            if (Status != HttpStatusCode.OK) return new HttpResponseMessage(Status);
            var json = anfrage.RequestUri!.AbsolutePath.Contains("/reverse")
                ? """{"features":[{"properties":{"name":"Bahnhofstraße 5","street":"Bahnhofstraße","housenumber":"5","postalcode":"9020","locality":"Klagenfurt am Wörthersee","label":"Bahnhofstraße 5, Klagenfurt, Österreich"}}]}"""
                : """{"routes":[{"summary":{"distance":56.27,"duration":2940.5}}]}""";
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        }
    }

    private sealed class Fabrik(HttpMessageHandler h) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(h, false);
    }

    private readonly SqliteConnection _verbindung = new("DataSource=:memory:");
    private readonly BuchhaltungDb _db;
    private readonly EinstellungDienst _einstellungen;
    private readonly FalschesOrs _ors = new();
    private readonly EphemeralDataProtectionProvider _schutz = new();

    public OrsRoutendienstTests()
    {
        _verbindung.Open();
        _db = new BuchhaltungDb(new DbContextOptionsBuilder<BuchhaltungDb>().UseSqlite(_verbindung).Options);
        _db.Database.EnsureCreated();
        _einstellungen = new EinstellungDienst(_db, TimeProvider.System);
    }

    public void Dispose()
    {
        _db.Dispose();
        _verbindung.Dispose();
    }

    private (OrsRoutendienst Dienst, OrsZugang Zugang) Neu(Dictionary<string, string?>? umgebung = null)
    {
        var konfiguration = new ConfigurationBuilder().AddInMemoryCollection(umgebung ?? []).Build();
        var zugang = new OrsZugang(_schutz, konfiguration);
        return (new OrsRoutendienst(new Fabrik(_ors), zugang, _einstellungen), zugang);
    }

    [Fact]
    public async Task Ohne_Schluessel_nicht_eingerichtet()
    {
        var (d, _) = Neu();
        Assert.False(await d.EingerichtetAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => d.StreckeAsync(new(46.6, 14.3), new(46.8, 14.8)));
        Assert.Empty(_ors.Anfragen);
    }

    [Fact]
    public async Task Schluessel_aus_der_Einstellung_geht_vor_und_steht_im_Header()
    {
        var (_, zugang) = Neu();
        await _einstellungen.SetzenAsync(EinstellungDienst.OrsSchluessel, zugang.Verschluesseln("eigener-schluessel"), "Geri", geheim: true);
        var (d, _) = Neu(new() { ["Routen:OrsSchluessel"] = "aus-der-umgebung" });
        var r = await d.StreckeAsync(new(46.6247, 14.3053), new(46.8406, 14.8442));
        Assert.Equal(56.3m, r.Km);
        Assert.Equal(49, Math.Round(r.Minuten));
        var (anfrage, inhalt) = Assert.Single(_ors.Anfragen);
        Assert.Equal("https://api.heigit.org/openrouteservice/v2/directions/driving-car", anfrage.RequestUri!.ToString());
        Assert.Equal("eigener-schluessel", anfrage.Headers.GetValues("Authorization").Single());
        Assert.DoesNotContain("schluessel", anfrage.RequestUri.ToString());
        Assert.Contains("\"preference\":\"fastest\"", inhalt);
        Assert.Contains("[14.3053,46.6247]", inhalt);
        // Der Schlüssel steht verschlüsselt in der Datenbank, nie im Klartext und nicht im Protokoll.
        Assert.DoesNotContain("eigener-schluessel", (await _einstellungen.LesenAsync(EinstellungDienst.OrsSchluessel))!);
        Assert.DoesNotContain(await _db.Protokoll.ToListAsync(), p => (p.Text ?? "").Contains("eigener-schluessel"));
    }

    [Fact]
    public async Task Kuerzeste_Route_laut_Einstellung_und_Schluessel_aus_der_Umgebung()
    {
        await _einstellungen.RoutendienstSetzenAsync(new RoutendienstEinstellung(Routenwahl.Kuerzeste), "Geri");
        var (d, _) = Neu(new() { ["Routen:OrsSchluessel"] = "aus-der-umgebung", ["Routen:OrsBasisUrl"] = "https://ors.example/ors/" });
        var r = await d.StreckeAsync(new(46.6, 14.3), new(46.8, 14.8));
        Assert.Equal(Routenwahl.Kuerzeste, r.Wahl);
        var (anfrage, inhalt) = Assert.Single(_ors.Anfragen);
        Assert.StartsWith("https://ors.example/ors/v2/directions/", anfrage.RequestUri!.ToString());
        Assert.Equal("aus-der-umgebung", anfrage.Headers.GetValues("Authorization").Single());
        Assert.Contains("\"preference\":\"shortest\"", inhalt);
    }

    [Fact]
    public async Task Anschrift_aus_Reverse_Geocoding_kurz_ohne_Land()
    {
        var (d, _) = Neu(new() { ["Routen:OrsSchluessel"] = "k" });
        Assert.Equal("Bahnhofstraße 5, 9020 Klagenfurt am Wörthersee", await d.AnschriftAsync(new(46.6247, 14.3053)));
        var anfrage = Assert.Single(_ors.Anfragen).Anfrage;
        Assert.StartsWith("https://api.heigit.org/pelias/v1/reverse?point.lat=46.624700&point.lon=14.305300", anfrage.RequestUri!.ToString());
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, "Schlüssel")]
    [InlineData(HttpStatusCode.TooManyRequests, "Tageskontingent")]
    public async Task Fehler_des_Dienstes_mit_verstaendlichem_Text(HttpStatusCode status, string text)
    {
        _ors.Status = status;
        var (d, _) = Neu(new() { ["Routen:OrsSchluessel"] = "k" });
        var e = await Assert.ThrowsAsync<HttpRequestException>(() => d.StreckeAsync(new(46.6, 14.3), new(46.8, 14.8)));
        Assert.Contains(text, e.Message);
    }
}
