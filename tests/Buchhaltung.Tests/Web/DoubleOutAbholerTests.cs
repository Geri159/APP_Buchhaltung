using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Buchhaltung.Data;
using Buchhaltung.Data.Dienste;
using Buchhaltung.Data.Entities;
using Buchhaltung.Engine.Import;
using Buchhaltung.Web.Dienste;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Buchhaltung.Tests.Web;

/// <summary>Abholen gegen eine nachgebaute DoubleOut-Schnittstelle (Format wie docs/schnittstelle-doubleout.md).</summary>
public sealed class DoubleOutAbholerTests : IDisposable
{
    private const string Schluessel = "geheim-geheim-geheim-geheim-geheim-1234";

    /// <summary>DoubleOut zum Testen: Rechnungen im Speicher, prüft den Schlüssel, nimmt Zahlungen an (idempotent über die Referenz).</summary>
    private sealed class FalschesDoubleOut : HttpMessageHandler
    {
        public readonly List<(SsRechnung R, string Inhalt)> Rechnungen = [];
        public readonly List<string> Aufrufe = [];
        /// <summary>null = ältere DoubleOut-Version ohne <c>/kunden</c> (404).</summary>
        public List<SsVertragskunde>? Kunden;
        public DateTime Jetzt = new(2027, 6, 12, 8, 0, 0, DateTimeKind.Utc);

        public void Rechnung(string nummer, decimal brutto, string kunde, params SsZahlung[] zahlungen) =>
            Rechnung(nummer, brutto, new SsKunde("k1", kunde, "AT", null, null, null, null, null), zahlungen);

        public void Rechnung(string nummer, decimal brutto, SsKunde kunde, params SsZahlung[] zahlungen)
        {
            var inhalt = $$"""{"titel":"Rechnung","nummer":"{{nummer}}","brutto":{{brutto.ToString(System.Globalization.CultureInfo.InvariantCulture)}}}""";
            var summe = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(inhalt)));
            Rechnungen.Add((new SsRechnung(nummer, "Rechnung", new DateOnly(2027, 6, 1), new DateOnly(2027, 6, 15),
                kunde, "Jahresabo 2027/28", new DateOnly(2027, 6, 1), new DateOnly(2028, 5, 31),
                brutto, 0m, brutto, "Kleinunternehmer", "offen", zahlungen.Sum(z => z.Betrag), null, null, zahlungen, summe, Jetzt), inhalt));
        }

        public void Zahlung(string nummer, SsZahlung z)
        {
            var i = Rechnungen.FindIndex(x => x.R.Nummer == nummer);
            var r = Rechnungen[i].R;
            var neu = (r.Zahlungen ?? []).Append(z).ToList();
            Rechnungen[i] = (r with { Zahlungen = neu, Bezahlt = neu.Sum(x => x.Betrag), GeaendertAm = Jetzt }, Rechnungen[i].Inhalt);
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage anfrage, CancellationToken ct)
        {
            var pfad = anfrage.RequestUri!.AbsolutePath;
            Aufrufe.Add($"{anfrage.Method} {anfrage.RequestUri.PathAndQuery}");
            if (pfad == "/gesund") return new HttpResponseMessage(HttpStatusCode.OK);
            if (!anfrage.Headers.TryGetValues(DoubleOutSchnittstelle.Header, out var s) || s.Single() != Schluessel)
                return Json(HttpStatusCode.Unauthorized, new { fehler = "Schlüssel falsch" });
            if (pfad == "/api/buchhaltung/ping") return Json(HttpStatusCode.OK, new SsPing("doubleout", "1.5.0", Jetzt));
            if (pfad == "/api/buchhaltung/kunden")
                return Kunden is null ? Json(HttpStatusCode.NotFound, new { fehler = "unbekannt" }) : Json(HttpStatusCode.OK, new SsKundenliste(Jetzt, Kunden));
            if (pfad == "/api/buchhaltung/rechnungen")
            {
                var q = System.Web.HttpUtility.ParseQueryString(anfrage.RequestUri.Query)["seit"];
                DateTime? seit = q is null ? null : DateTime.Parse(q, null, System.Globalization.DateTimeStyles.AdjustToUniversal);
                return Json(HttpStatusCode.OK, new SsListe(Jetzt, Rechnungen.Select(x => x.R).Where(r => seit is null || r.GeaendertAm > seit).ToList()));
            }
            var teile = pfad.Split('/', StringSplitOptions.RemoveEmptyEntries);
            var eintrag = Rechnungen.SingleOrDefault(x => x.R.Nummer == Uri.UnescapeDataString(teile[3]));
            if (eintrag.R is null) return Json(HttpStatusCode.NotFound, new { fehler = "Rechnung unbekannt" });
            if (teile.Length == 4) return Json(HttpStatusCode.OK, new { rechnung = eintrag.R, inhaltRoh = eintrag.Inhalt });
            if (teile[4] == "beleg") return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html>" + eintrag.R.Nummer + "</html>", Encoding.UTF8, "text/html") };
            var meldung = (await anfrage.Content!.ReadFromJsonAsync<SsZahlungMelden>(DoubleOutSchnittstelle.Json, ct))!;
            if (eintrag.R.Zahlungen?.Any(z => DoubleOutSchnittstelle.VonReferenz(z, meldung.Referenz)) != true)
                Zahlung(eintrag.R.Nummer, new SsZahlung(Guid.NewGuid().ToString(), meldung.Datum, meldung.Betrag, DoubleOutSchnittstelle.Notizvorsilbe + meldung.Referenz + DoubleOutSchnittstelle.Notiztrenner + meldung.Notiz));
            return Json(HttpStatusCode.Created, Rechnungen.Single(x => x.R.Nummer == eintrag.R.Nummer).R);
        }

        private static HttpResponseMessage Json(HttpStatusCode code, object wert) =>
            new(code) { Content = JsonContent.Create(wert, options: DoubleOutSchnittstelle.Json) };
    }

    private sealed class Fabrik(HttpMessageHandler h) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(h, disposeHandler: false);
    }

    private sealed class Uhr : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2027, 6, 12, 9, 0, 0, TimeSpan.Zero);
    }

    private readonly SqliteConnection _verbindung = new("DataSource=:memory:");
    private readonly string _ordner = Path.Combine(Path.GetTempPath(), "belege-" + Guid.NewGuid().ToString("N"));
    private readonly ServiceProvider _dienste;
    private readonly FalschesDoubleOut _do = new();
    private readonly DoubleOutAbholer _abholer;

    public DoubleOutAbholerTests()
    {
        _verbindung.Open();
        var d = new ServiceCollection();
        d.AddDbContext<BuchhaltungDb>(o => o.UseSqlite(_verbindung));
        d.AddSingleton<TimeProvider>(new Uhr());
        d.AddSingleton(new Belegablage(_ordner));
        d.AddScoped<EinstellungDienst>();
        d.AddScoped<EinnahmenDienst>();
        d.AddScoped<DoubleOutAbgleichDienst>();
        d.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
        d.AddSingleton<IHttpClientFactory>(new Fabrik(_do));
        d.AddSingleton<DoubleOutAnbindung>();
        d.AddSingleton(typeof(Microsoft.Extensions.Logging.ILogger<>), typeof(NullLogger<>));
        d.AddSingleton<DoubleOutAbholer>();
        _dienste = d.BuildServiceProvider();
        using (var s = _dienste.CreateScope()) s.ServiceProvider.GetRequiredService<BuchhaltungDb>().Database.EnsureCreated();
        _abholer = _dienste.GetRequiredService<DoubleOutAbholer>();
    }

    public void Dispose()
    {
        _dienste.Dispose();
        _verbindung.Dispose();
        if (Directory.Exists(_ordner)) Directory.Delete(_ordner, true);
    }

    private async Task Verbinden(DoubleOutArt art, string adresse, string schluessel = Schluessel)
    {
        using var s = _dienste.CreateScope();
        var e = s.ServiceProvider.GetRequiredService<EinstellungDienst>();
        await e.DoubleOutSetzenAsync(new DoubleOutVerbindung(art, adresse), "Geri");
        await e.SetzenAsync(EinstellungDienst.DoubleOutSchluessel, _dienste.GetRequiredService<DoubleOutAnbindung>().Verschluesseln(schluessel), "Geri", geheim: true);
    }

    private T Db<T>(Func<BuchhaltungDb, T> f)
    {
        using var s = _dienste.CreateScope();
        return f(s.ServiceProvider.GetRequiredService<BuchhaltungDb>());
    }

    [Fact]
    public async Task Holt_Rechnungen_Zahlungen_einzeln_und_Belege()
    {
        await Verbinden(DoubleOutArt.Https, "https://service.double-out.at");
        _do.Rechnung("2027-0012", 380m, "DC Power Dart", new SsZahlung("z1", new DateOnly(2026, 12, 28), 200m, null), new SsZahlung("z2", new DateOnly(2027, 1, 5), 180m, null));
        _do.Rechnung("2027-0013", 380m, "DC Oche Innsbruck");

        var bericht = await _abholer.JetztAsync("Geri");
        Assert.True(bericht.Ok, bericht.Text);
        Assert.StartsWith("2 Rechnungen geprüft, 2 neu", bericht.Text);

        var zahlungen = Db(db => db.DoubleOutZahlungen.OrderBy(z => z.Datum).ToList());
        Assert.Equal([(new DateOnly(2026, 12, 28), 200m), (new DateOnly(2027, 1, 5), 180m)], zahlungen.Select(z => (z.Datum, z.Betrag)));
        var r = Db(db => db.DoubleOutRechnungen.Single(x => x.Nummer == "2027-0012"));
        Assert.Equal(new DateOnly(2027, 6, 15), r.Faellig);
        Assert.NotNull(r.BelegId);
        var html = await new Belegablage(_ordner).LesenAsync(Db(db => db.Belege.Single(b => b.Id == r.BelegId).Datei));
        Assert.Equal("<html>2027-0012</html>", Encoding.UTF8.GetString(html));

        // Zweites Abholen fragt ab dem Stand und legt nichts doppelt an.
        _do.Aufrufe.Clear();
        bericht = await _abholer.JetztAsync("Geri");
        Assert.True(bericht.Ok, bericht.Text);
        Assert.Contains(_do.Aufrufe, a => a.StartsWith("GET /api/buchhaltung/rechnungen?seit=2027-06-12T07%3A55"));
        Assert.Equal(2, Db(db => db.DoubleOutZahlungen.Count()));
        Assert.Equal(4, Db(db => db.Belege.Count()));
    }

    [Fact]
    public async Task Kunde_kommt_mit_Anschrift_und_E_Mail_und_Vorhandenes_bleibt()
    {
        using (var s = _dienste.CreateScope())
        {
            var db = s.ServiceProvider.GetRequiredService<BuchhaltungDb>();
            db.Kunden.Add(new Kunde { Name = "DC Oche Innsbruck", Ort = "Innsbruck (Vereinslokal)", AngelegtAmUtc = DateTime.UtcNow });
            await db.SaveChangesAsync();
        }
        await Verbinden(DoubleOutArt.Https, "https://service.double-out.at");
        _do.Rechnung("2027-0012", 380m, new SsKunde("k1", "DC Power Dart", "AT", "ATU12345678", "Hauptstraße 1", "6020", "Innsbruck", "obmann@powerdart.at"));
        _do.Rechnung("2027-0013", 380m, new SsKunde("k2", "DC Oche Innsbruck", "AT", null, "Museumstraße 5", "6020", "Innsbruck", "info@oche.at"));

        var bericht = await _abholer.JetztAsync("Geri");
        Assert.True(bericht.Ok, bericht.Text);

        var neu = Db(db => db.Kunden.Single(k => k.Name == "DC Power Dart"));
        Assert.Equal(("Hauptstraße 1", "6020", "Innsbruck", "obmann@powerdart.at", "ATU12345678"), (neu.Strasse, neu.Plz, neu.Ort, neu.Email, neu.Uid));
        Assert.True(neu.AusDoubleOut);
        var alt = Db(db => db.Kunden.Single(k => k.Name == "DC Oche Innsbruck"));
        Assert.Equal(("Museumstraße 5", "6020", "Innsbruck (Vereinslokal)", "info@oche.at"), (alt.Strasse, alt.Plz, alt.Ort, alt.Email));
        Assert.Equal(2, Db(db => db.Kunden.Count()));
    }

    [Fact]
    public async Task Vertragskunden_ohne_Rechnung_kommen_auch()
    {
        await Verbinden(DoubleOutArt.GleicherServer, "http://127.0.0.1:5100");
        _do.Rechnung("2027-0013", 380m, "DC Oche Innsbruck");
        _do.Kunden =
        [
            new("k1", "DC Power Dart", "AT", null, "Hauptstraße 1", "6020", "Innsbruck", "obmann@powerdart.at", new DateOnly(2026, 11, 20), null),
            new("k2", "DC Oche Innsbruck", "AT", null, "Museumstraße 5", "6020", "Innsbruck", null, new DateOnly(2026, 6, 1), null),
        ];

        var bericht = await _abholer.JetztAsync("Geri");
        Assert.True(bericht.Ok, bericht.Text);
        Assert.Contains("1 Kunde neu", bericht.Text);
        var kunden = Db(db => db.Kunden.OrderBy(k => k.Name).ToList());
        Assert.Equal(["DC Oche Innsbruck", "DC Power Dart"], kunden.Select(k => k.Name));
        Assert.All(kunden, k => Assert.True(k.AusDoubleOut));
        Assert.Equal(("Hauptstraße 1", "obmann@powerdart.at"), (kunden[1].Strasse, kunden[1].Email));
        Assert.Equal("Museumstraße 5", kunden[0].Strasse);

        // Zweites Abholen legt nichts doppelt an.
        bericht = await _abholer.JetztAsync("Geri");
        Assert.True(bericht.Ok, bericht.Text);
        Assert.DoesNotContain("Kunde", bericht.Text);
        Assert.Equal(2, Db(db => db.Kunden.Count()));
    }

    [Fact]
    public async Task CSV_Zahlung_wird_durch_die_einzelnen_Zahlungen_ersetzt()
    {
        using (var s = _dienste.CreateScope())
        {
            var csv = "Nummer;Art;Datum;Kunde;Land;UID Kunde;Leistung;Leistung von;Leistung bis;Netto;Umsatzsteuer;Brutto;Steuerfall;Bezahlt;Bezahlt am;Stand\r\n"
                + "2027-0012;Rechnung;01.06.2027;DC Power Dart;AT;;Jahresabo;01.06.2027;31.05.2028;380,00;0,00;380,00;Kleinunternehmer;380,00;05.01.2027;bezahlt\r\n";
            await s.ServiceProvider.GetRequiredService<EinnahmenDienst>().ImportierenAsync(DoubleOutExport.Lesen(csv), "vertraege-2027.csv", "Geri");
        }
        await Verbinden(DoubleOutArt.Https, "https://service.double-out.at");
        _do.Rechnung("2027-0012", 380m, "DC Power Dart", new SsZahlung("z1", new DateOnly(2026, 12, 28), 200m, null), new SsZahlung("z2", new DateOnly(2027, 1, 5), 180m, null));

        var bericht = await _abholer.JetztAsync("Geri");
        Assert.True(bericht.Ok, bericht.Text);
        var je = Db(db => db.DoubleOutZahlungen.ToList()).GroupBy(z => z.Datum.Year).ToDictionary(g => g.Key, g => g.Sum(z => z.Betrag));
        Assert.Equal(200m, je[2026]);
        Assert.Equal(180m, je[2027]);
        Assert.Equal(4, Db(db => db.DoubleOutZahlungen.Count()));
    }

    [Fact]
    public async Task Gleicher_Server_meldet_Bankzahlung_zurueck_und_bucht_sie_nicht_doppelt()
    {
        await Verbinden(DoubleOutArt.GleicherServer, "http://127.0.0.1:5100");
        _do.Rechnung("2027-0013", 380m, "DC Oche Innsbruck");
        Assert.True((await _abholer.JetztAsync("Geri")).Ok);
        using (var s = _dienste.CreateScope())
            await s.ServiceProvider.GetRequiredService<EinnahmenDienst>().DoubleOutZahlungAsync("2027-0013", new DateOnly(2027, 6, 11), 380m, "Bank:abc", "Geri");

        var bericht = await _abholer.JetztAsync("Geri");
        Assert.True(bericht.Ok, bericht.Text);
        Assert.Contains("1 Zahlung an DoubleOut gemeldet", bericht.Text);
        Assert.Equal(380m, _do.Rechnungen.Single().R.Bezahlt);
        var z = Db(db => db.DoubleOutZahlungen.Single());
        Assert.Equal(_do.Rechnungen.Single().R.Zahlungen!.Single().Id, z.DoubleOutId);

        // Weitere Läufe melden nichts mehr und buchen nichts dazu.
        Assert.True((await _abholer.JetztAsync("Geri")).Ok);
        Assert.Single(_do.Rechnungen.Single().R.Zahlungen!);
        Assert.Equal(1, Db(db => db.DoubleOutZahlungen.Count()));
    }

    [Fact]
    public async Task HTTPS_meldet_nichts_zurueck()
    {
        await Verbinden(DoubleOutArt.Https, "https://service.double-out.at");
        _do.Rechnung("2027-0013", 380m, "DC Oche Innsbruck");
        Assert.True((await _abholer.JetztAsync("Geri")).Ok);
        using (var s = _dienste.CreateScope())
            await s.ServiceProvider.GetRequiredService<EinnahmenDienst>().DoubleOutZahlungAsync("2027-0013", new DateOnly(2027, 6, 11), 380m, "Bank:abc", "Geri");
        var bericht = await _abholer.JetztAsync("Geri");
        Assert.DoesNotContain(_do.Aufrufe, a => a.StartsWith("POST"));
        Assert.Contains("noch nicht als Zahlung", bericht.Text);
    }

    [Fact]
    public async Task Falscher_Schluessel_wird_verstaendlich_gemeldet_und_vermerkt()
    {
        await Verbinden(DoubleOutArt.Https, "https://service.double-out.at", "falsch");
        var bericht = await _abholer.JetztAsync("Geri");
        Assert.False(bericht.Ok);
        Assert.Contains("lehnt den Schlüssel ab", bericht.Text);
        var lauf = Db(db => db.DoubleOutImporte.Single());
        Assert.Null(lauf.StandUtc);

        var (ok, text) = await _dienste.GetRequiredService<DoubleOutAnbindung>().TestenAsync("https://service.double-out.at", Schluessel);
        Assert.True(ok, text);
        Assert.Contains("1.5.0", text);
    }

    [Fact]
    public async Task Falsche_Pruefsumme_legt_keinen_Beleg_ab()
    {
        await Verbinden(DoubleOutArt.Https, "https://service.double-out.at");
        _do.Rechnung("2027-0013", 380m, "DC Oche Innsbruck");
        _do.Rechnungen[0] = (_do.Rechnungen[0].R, _do.Rechnungen[0].Inhalt + " ");
        var bericht = await _abholer.JetztAsync("Geri");
        Assert.Contains("Prüfsumme des Inhalts stimmt nicht", bericht.Text);
        Assert.Equal(0, Db(db => db.Belege.Count()));
    }
}
