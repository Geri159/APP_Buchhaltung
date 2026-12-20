using Buchhaltung.Data;
using Buchhaltung.Data.Dienste;
using Buchhaltung.Data.Entities;
using Buchhaltung.Engine.Ampel;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Buchhaltung.Tests.Data;

public sealed class WarnDienstTests : IDisposable
{
    private sealed class Uhr(DateTimeOffset jetzt) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => jetzt;
    }

    private sealed class Postausgang : IMailVersand
    {
        public List<MailNachricht> Gesendet { get; } = [];
        public Task<Versandergebnis> SendenAsync(MailNachricht nachricht, CancellationToken ct = default)
        {
            Gesendet.Add(nachricht);
            return Task.FromResult(new Versandergebnis(null));
        }
    }

    private readonly SqliteConnection _verbindung = new("DataSource=:memory:");
    private readonly BuchhaltungDb _db;
    private readonly string _ordner = Path.Combine(Path.GetTempPath(), "belege-" + Guid.NewGuid().ToString("N"));
    private readonly WarnDienst _warn;
    private readonly FristenDienst _fristen;

    public WarnDienstTests()
    {
        _verbindung.Open();
        _db = new BuchhaltungDb(new DbContextOptionsBuilder<BuchhaltungDb>().UseSqlite(_verbindung).Options);
        _db.Database.EnsureCreated();
        var uhr = new Uhr(new DateTimeOffset(2027, 9, 15, 10, 0, 0, TimeSpan.Zero));
        var ablage = new Belegablage(_ordner);
        var grenzwerte = new GrenzwertDienst(_db, uhr);
        var einst = new EinstellungDienst(_db, uhr);
        var ausgaben = new AusgabenDienst(_db, uhr, ablage, grenzwerte);
        var uebersicht = new UebersichtDienst(_db, uhr, new EinnahmenDienst(_db, uhr, einst), new AnlagenDienst(_db, uhr, ablage, ausgaben), grenzwerte);
        _fristen = new FristenDienst(_db, uhr, einst);
        _warn = new WarnDienst(uhr, uebersicht, einst, _fristen);
    }

    public void Dispose()
    {
        _db.Dispose();
        _verbindung.Dispose();
        if (Directory.Exists(_ordner)) Directory.Delete(_ordner, true);
    }

    private async Task Umsatz(string nummer, decimal betrag)
    {
        var d = new DateOnly(2027, 6, 1);
        _db.DoubleOutRechnungen.Add(new DoubleOutRechnungseintrag { Nummer = nummer, Art = "Rechnung", Datum = d, Kunde = "DC Oche", Land = "AT", Leistung = "Abo",
            LeistungVon = d, LeistungBis = d.AddYears(1), Netto = betrag, Brutto = betrag, Stand = "bezahlt" });
        _db.DoubleOutZahlungen.Add(new DoubleOutZahlung { Nummer = nummer, Datum = d.AddDays(5), Betrag = betrag, Quelle = "Test" });
        await _db.SaveChangesAsync();
    }

    [Fact]
    public async Task Warnt_je_Stufe_einmal_und_nur_mit_Adresse()
    {
        var post = new Postausgang();
        await Umsatz("2027-0001", 42000m); // 76 % von 55.000
        Assert.Null(await _warn.KleinunternehmerWarnenAsync(post)); // keine Adresse
        await _fristen.ErinnerungSetzenAsync(new Fristerinnerung(14, "geri@example.at"), "Geri");

        Assert.Equal(KuStufe.Gelb, await _warn.KleinunternehmerWarnenAsync(post));
        Assert.Null(await _warn.KleinunternehmerWarnenAsync(post)); // gleiche Stufe: nicht noch einmal
        var mail = Assert.Single(post.Gesendet);
        Assert.Equal("geri@example.at", mail.An);
        Assert.StartsWith("Kleinunternehmergrenze 2027: Achtung", mail.Betreff);
        Assert.Contains("42.000,00", mail.Text);

        await Umsatz("2027-0002", 15000m); // 57.000: über der Grenze, in der Toleranz
        Assert.Equal(KuStufe.UeberGrenze, await _warn.KleinunternehmerWarnenAsync(post));
        Assert.Contains("ab 2028 mit Umsatzsteuer", post.Gesendet[^1].Text);
        Assert.Equal(2, post.Gesendet.Count);
    }

    [Fact]
    public async Task Grundlage_fuer_neue_Rechnungen_kommt_aus_der_Uebersicht()
    {
        await Umsatz("2027-0001", 10000m);
        var b = await _warn.KuBasisAsync(2027, "Geri");
        Assert.Equal((2027, 10000m, 55000m, 60500m), (b.Jahr, b.Hochrechnung, b.Grenze, b.Toleranz));
    }
}
