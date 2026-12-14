using Buchhaltung.Data;
using Buchhaltung.Data.Dienste;
using Buchhaltung.Data.Entities;
using Buchhaltung.Engine.Rechnungen;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Buchhaltung.Tests.Data;

/// <summary>Mahnwesen der eigenen Rechnungen (ohne Mailserver).</summary>
public sealed class MahnDienstTests : IDisposable
{
    private sealed class TestPdf : IRechnungsPdf
    {
        public byte[] Erzeugen(Rechnungsinhalt inhalt, Briefkopf kopf) => System.Text.Encoding.UTF8.GetBytes($"%PDF- {inhalt.Nummer}");
    }

    private sealed class Uhr(DateTimeOffset jetzt) : TimeProvider
    {
        public DateTimeOffset Jetzt { get; set; } = jetzt;
        public override DateTimeOffset GetUtcNow() => Jetzt;
    }

    private sealed class TestVersand : IMailVersand
    {
        public List<MailNachricht> Gesendet { get; } = [];
        public string? Fehler { get; set; }

        public Task<Versandergebnis> SendenAsync(MailNachricht n, CancellationToken ct = default)
        {
            if (Fehler is not null) throw new InvalidOperationException(Fehler);
            Gesendet.Add(n);
            return Task.FromResult(new Versandergebnis(null));
        }
    }

    private readonly SqliteConnection _verbindung = new("DataSource=:memory:");
    private readonly BuchhaltungDb _db;
    private readonly string _ordner = Path.Combine(Path.GetTempPath(), "belege-" + Guid.NewGuid().ToString("N"));
    private readonly Uhr _uhr = new(new DateTimeOffset(2027, 9, 15, 10, 0, 0, TimeSpan.Zero));
    private readonly RechnungDienst _rechnungen;
    private readonly EinstellungDienst _einstellungen;
    private readonly TestVersand _versand = new();
    private readonly MahnDienst _mahn;

    public MahnDienstTests()
    {
        _verbindung.Open();
        _db = new BuchhaltungDb(new DbContextOptionsBuilder<BuchhaltungDb>().UseSqlite(_verbindung).Options);
        _db.Database.EnsureCreated();
        _einstellungen = new EinstellungDienst(_db, _uhr);
        _rechnungen = new RechnungDienst(_db, _uhr, new Belegablage(_ordner), new TestPdf(), _einstellungen);
        _mahn = new MahnDienst(_db, _uhr, _rechnungen, _einstellungen, _versand);
    }

    public void Dispose()
    {
        _db.Dispose();
        _verbindung.Dispose();
        if (Directory.Exists(_ordner)) Directory.Delete(_ordner, true);
    }

    /// <summary>Rechnung vom 15.09.2027 über 160 €, fällig 29.09.2027.</summary>
    private async Task<int> RechnungAsync()
    {
        var kunde = await new KundenDienst(_db, _uhr).SpeichernAsync(new Kunde { Name = "DC Wolfsberg", Email = "kassier@dc.at" }, "Geri");
        var id = await _rechnungen.EntwurfSpeichernAsync(0, kunde, new Rechnungsinhalt(Rechnungsart.Rechnung, null, new DateOnly(2027, 9, 15),
            new DateOnly(2027, 9, 1), new DateOnly(2027, 9, 15), 14, new Rechnungsempfaenger("", null, null, null),
            [new Rechnungsposition("Wartung", 2, "Stunden", 80m)]), "Geri");
        Assert.Empty(await _rechnungen.AusstellenAsync(id, "Geri"));
        return id;
    }

    private void Tag(int monat, int tag) => _uhr.Jetzt = new DateTimeOffset(2027, monat, tag, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Nicht_faellige_Rechnung_steht_nicht_in_der_Mahnliste()
    {
        await RechnungAsync();
        Assert.Empty(await _mahn.UeberfaelligAsync());
    }

    [Fact]
    public async Task Ueberfaellige_Rechnung_bekommt_nach_sieben_Tagen_die_Erinnerung()
    {
        var id = await RechnungAsync();
        Tag(10, 3);
        var z = Assert.Single(await _mahn.UeberfaelligAsync());
        Assert.False(z.Naechste!.Faellig);
        Tag(10, 6);
        z = Assert.Single(await _mahn.UeberfaelligAsync());
        Assert.True(z.Naechste!.Faellig);
        Assert.Equal(1, await MahnDienst.AnzahlFaelligAsync(_db, new DateOnly(2027, 10, 6), Mahnwesen.Vorschlag));

        var e = await _mahn.EntwurfAsync(id);
        Assert.Equal("Zahlungserinnerung", e.StufeName);
        Assert.Equal("kassier@dc.at", e.An);
        Assert.Equal(new DateOnly(2027, 10, 20), e.NeueFrist);
        Assert.Contains("Offen sind 160,00 €", e.Text);
    }

    [Fact]
    public async Task Mahnung_per_Mail_haengt_die_Rechnung_an_und_zaehlt_als_Stufe()
    {
        var id = await RechnungAsync();
        Tag(10, 6);
        var e = await _mahn.EntwurfAsync(id);
        var m = await _mahn.SendenAsync(id, e.Stufe, e.NeueFrist, "kassier@dc.at", e.Betreff, e.Text, "Geri");
        Assert.True(m.Ok);
        var mail = Assert.Single(_versand.Gesendet);
        Assert.Equal("RE-2027-0001.pdf", Assert.Single(mail.Anhaenge).Dateiname);
        var z = Assert.Single(await _mahn.UeberfaelligAsync());
        Assert.Equal("Zahlungserinnerung", z.Bisher!.StufeName);
        Assert.Equal(2, z.Naechste!.Stufe);
        Assert.False(z.Naechste.Faellig);
        Assert.Contains(await _db.Protokoll.ToListAsync(), p => p.Aktion == "Zahlungserinnerung per E-Mail");
        // Rechnung bleibt unverändert.
        Assert.Equal(160m, (await _db.Rechnungen.SingleAsync(r => r.Id == id)).Betrag);
    }

    [Fact]
    public async Task Fehlgeschlagener_Versand_bleibt_im_Verlauf_zaehlt_aber_nicht()
    {
        var id = await RechnungAsync();
        Tag(10, 6);
        _versand.Fehler = "Server nicht erreichbar";
        var e = await _mahn.EntwurfAsync(id);
        await Assert.ThrowsAsync<InvalidOperationException>(() => _mahn.SendenAsync(id, 1, e.NeueFrist, "kassier@dc.at", e.Betreff, e.Text, "Geri"));
        Assert.False(Assert.Single(await _mahn.VerlaufAsync(id)).Ok);
        Assert.Equal(1, Assert.Single(await _mahn.UeberfaelligAsync()).Naechste!.Stufe);
    }

    [Fact]
    public async Task Vermerkte_Mahnung_und_Teilzahlung_und_Gutschrift_mindern_den_offenen_Betrag()
    {
        var id = await RechnungAsync();
        Tag(10, 6);
        await _mahn.VermerkenAsync(id, 1, new DateOnly(2027, 10, 20), "Erinnerung", "telefonisch erinnert", "Geri");
        await _rechnungen.ZahlungErfassenAsync(id, new DateOnly(2027, 10, 8), 100m, "Bank", "Geri");
        await _rechnungen.GutschriftAsync(id, new DateOnly(2027, 10, 9), "Nachlass", 10m, "Geri");
        var z = Assert.Single(await _mahn.UeberfaelligAsync());
        Assert.Equal(50m, z.Offen);
        Assert.Equal(MahnDienst.WegVermerkt, z.Bisher!.Weg);
    }

    [Fact]
    public async Task Bezahlte_und_stornierte_Rechnungen_werden_nicht_gemahnt()
    {
        var bezahlt = await RechnungAsync();
        var storniert = await RechnungAsync();
        await _rechnungen.ZahlungErfassenAsync(bezahlt, new DateOnly(2027, 9, 20), 160m, "Bank", "Geri");
        await _rechnungen.StornierenAsync(storniert, new DateOnly(2027, 9, 20), "Geri");
        Tag(11, 1);
        Assert.Empty(await _mahn.UeberfaelligAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => _mahn.EntwurfAsync(bezahlt));
    }

    [Fact]
    public async Task Eigene_Mahnstufen_werden_gespeichert_und_geprueft()
    {
        await _einstellungen.MahnstufenSetzenAsync([new Mahnstufe("Erinnerung", 3, 10, "Erinnerung {Nummer}", "Bitte zahlen bis {NeueFrist}.")], "Geri");
        Assert.Equal("Erinnerung", Assert.Single(await _einstellungen.MahnstufenAsync()).Name);
        await Assert.ThrowsAsync<InvalidOperationException>(() => _einstellungen.MahnstufenSetzenAsync([], "Geri"));
    }
}
