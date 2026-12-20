using Buchhaltung.Data;
using Buchhaltung.Data.Dienste;
using Buchhaltung.Data.Entities;
using Buchhaltung.Engine.Ea;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Buchhaltung.Tests.Data;

public sealed class BelegeDienstTests : IDisposable
{
    private sealed class Uhr(DateTimeOffset jetzt) : TimeProvider
    {
        public DateTimeOffset Jetzt { get; set; } = jetzt;
        public override DateTimeOffset GetUtcNow() => Jetzt;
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

    private static readonly byte[] Pdf = "%PDF-1.4\n1 0 obj<<>>endobj\ntrailer<<>>\n%%EOF"u8.ToArray();

    private readonly SqliteConnection _verbindung = new("DataSource=:memory:");
    private readonly BuchhaltungDb _db;
    private readonly string _ordner = Path.Combine(Path.GetTempPath(), "belege-" + Guid.NewGuid().ToString("N"));
    private readonly Uhr _uhr = new(new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero));
    private readonly AusgabenDienst _ausgaben;
    private readonly FristenDienst _fristen;
    private readonly BelegeDienst _belege;

    public BelegeDienstTests()
    {
        _verbindung.Open();
        _db = new BuchhaltungDb(new DbContextOptionsBuilder<BuchhaltungDb>().UseSqlite(_verbindung).Options);
        _db.Database.EnsureCreated();
        var einst = new EinstellungDienst(_db, _uhr);
        _ausgaben = new AusgabenDienst(_db, _uhr, new Belegablage(_ordner), new GrenzwertDienst(_db, _uhr));
        _fristen = new FristenDienst(_db, _uhr, einst);
        _belege = new BelegeDienst(_db, _uhr, einst, _fristen);
    }

    public void Dispose()
    {
        _db.Dispose();
        _verbindung.Dispose();
        if (Directory.Exists(_ordner)) Directory.Delete(_ordner, true);
    }

    private Task<int> Buchen(string text, DateOnly bezahlt, Zahlungsweg weg = Zahlungsweg.Bank, string? notiz = null, NeuerBeleg? beleg = null) =>
        _ausgaben.BuchenAsync(new NeueAusgabe(text, "Software", null, bezahlt, 20m, weg, beleg, Notiz: notiz), "Geri");

    [Fact]
    public async Task Liste_ohne_Privat_Eigenbeleg_Gegenbuchung_und_mit_Beleg()
    {
        await Buchen("Hetzner", new DateOnly(2026, 1, 5));
        var neu = await Buchen("Domain", new DateOnly(2026, 12, 15));
        await Buchen("Fachbuch", new DateOnly(2026, 8, 1), Zahlungsweg.Privat);
        await Buchen("Strom-Anteil", new DateOnly(2026, 11, 30), notiz: "Eigenbeleg Anteil: 20 % von 100,00");
        await Buchen("Mit Beleg", new DateOnly(2026, 11, 1), beleg: new NeuerBeleg("r.pdf", Pdf));
        var falsch = await Buchen("Falsch gebucht", new DateOnly(2026, 10, 1));
        await _ausgaben.GegenbuchenAsync(falsch, new DateOnly(2026, 10, 2), "Tippfehler", "Geri");

        var liste = await _belege.ListeAsync();
        Assert.Equal(["Hetzner", "Domain"], liste.Select(z => z.Ausgabe.Text));
        Assert.True(liste[0].Faellig);
        Assert.False(liste[1].Faellig); // erst 5 Tage her

        await _ausgaben.BelegNachreichenAsync(neu, new NeuerBeleg("domain.pdf", Pdf), "Geri");
        Assert.Single(await _belege.ListeAsync());
    }

    [Fact]
    public async Task Erinnerung_nur_mit_Adresse_und_hoechstens_im_Abstand()
    {
        var post = new Postausgang();
        await Buchen("Hetzner", new DateOnly(2026, 1, 5));
        await Buchen("Domain", new DateOnly(2026, 12, 15));
        Assert.Equal(0, await _belege.ErinnernAsync(post));
        await _fristen.ErinnerungSetzenAsync(new Fristerinnerung(14, "geri@example.at"), "Geri");

        Assert.Equal(1, await _belege.ErinnernAsync(post));
        var mail = Assert.Single(post.Gesendet);
        Assert.Equal("Beleg fehlt: Hetzner", mail.Betreff);
        Assert.DoesNotContain("Domain", mail.Text);
        Assert.Equal(0, await _belege.ErinnernAsync(post)); // gleicher Tag

        _uhr.Jetzt = _uhr.Jetzt.AddDays(9); // 29.12.: Domain 14 Tage her, letzte Mail 9 Tage
        Assert.Equal(2, await _belege.ErinnernAsync(post)); // Domain jetzt auch fällig
        Assert.Equal("2 Belege fehlen", post.Gesendet[^1].Betreff);

        await _belege.ErinnerungSetzenAsync(new Belegerinnerungseinstellung(false), "Geri");
        _uhr.Jetzt = _uhr.Jetzt.AddDays(30);
        Assert.Equal(0, await _belege.ErinnernAsync(post));
        await Assert.ThrowsAsync<InvalidOperationException>(() => _belege.ErinnerungSetzenAsync(new(true, 14, 0), "Geri"));
    }
}
