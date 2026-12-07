using Buchhaltung.Data;
using Buchhaltung.Data.Dienste;
using Buchhaltung.Data.Entities;
using Buchhaltung.Engine.Rechnungen;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Buchhaltung.Tests.Data;

/// <summary>Rechnungen per E-Mail senden und Postfach einlesen (ohne Mailserver).</summary>
public sealed class PostTests : IDisposable
{
    private sealed class TestPdf : IRechnungsPdf
    {
        public byte[] Erzeugen(Rechnungsinhalt inhalt, Briefkopf kopf) => System.Text.Encoding.UTF8.GetBytes($"%PDF- {inhalt.Nummer}");
    }

    private sealed class Uhr(DateTimeOffset jetzt) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => jetzt;
    }

    /// <summary>Merkt sich die Mails; mit <see cref="Fehler"/> schlägt der Versand fehl, mit <see cref="Umleiten"/> wie im Testbetrieb.</summary>
    private sealed class TestVersand : IMailVersand
    {
        public List<MailNachricht> Gesendet { get; } = [];
        public string? Fehler { get; set; }
        public string? Umleiten { get; set; }

        public Task<Versandergebnis> SendenAsync(MailNachricht n, CancellationToken ct = default)
        {
            if (Fehler is not null) throw new InvalidOperationException(Fehler);
            Gesendet.Add(n);
            return Task.FromResult(new Versandergebnis(Umleiten));
        }
    }

    private readonly SqliteConnection _verbindung = new("DataSource=:memory:");
    private readonly BuchhaltungDb _db;
    private readonly string _ordner = Path.Combine(Path.GetTempPath(), "belege-" + Guid.NewGuid().ToString("N"));
    private readonly Uhr _uhr = new(new DateTimeOffset(2027, 9, 15, 11, 44, 0, TimeSpan.Zero));
    private readonly Belegablage _ablage;
    private readonly EinstellungDienst _einstellungen;
    private readonly RechnungDienst _rechnungen;
    private readonly TestVersand _versand = new();
    private readonly RechnungsversandDienst _post;
    private readonly AusgabenDienst _ausgaben;
    private readonly PostfachDienst _postfach;

    public PostTests()
    {
        _verbindung.Open();
        _db = new BuchhaltungDb(new DbContextOptionsBuilder<BuchhaltungDb>().UseSqlite(_verbindung).Options);
        _db.Database.EnsureCreated();
        _ablage = new Belegablage(_ordner);
        _einstellungen = new EinstellungDienst(_db, _uhr);
        _rechnungen = new RechnungDienst(_db, _uhr, _ablage, new TestPdf(), _einstellungen);
        _post = new RechnungsversandDienst(_db, _uhr, _rechnungen, _einstellungen, _versand);
        _ausgaben = new AusgabenDienst(_db, _uhr, _ablage, new GrenzwertDienst(_db, _uhr));
        _postfach = new PostfachDienst(_db, _uhr, _ablage, _ausgaben);
    }

    public void Dispose()
    {
        _db.Dispose();
        _verbindung.Dispose();
        if (Directory.Exists(_ordner)) Directory.Delete(_ordner, true);
    }

    private async Task<int> AusgestellteRechnungAsync(string? email = "office@huber.at")
    {
        var kunde = await new KundenDienst(_db, _uhr).SpeichernAsync(new Kunde { Name = "Huber Steuerberatung", Email = email }, "Geri");
        var id = await _rechnungen.EntwurfSpeichernAsync(0, kunde, new Rechnungsinhalt(Rechnungsart.Rechnung, null, new DateOnly(2027, 9, 15),
            new DateOnly(2027, 9, 1), new DateOnly(2027, 9, 15), 14, new Rechnungsempfaenger("", null, null, null),
            [new Rechnungsposition("Wartung", 2, "Stunden", 80m)]), "Geri");
        Assert.Empty(await _rechnungen.AusstellenAsync(id, "Geri"));
        return id;
    }

    [Fact]
    public async Task Vorschlag_nimmt_Kundenadresse_und_Vorlage()
    {
        await _einstellungen.FirmaSetzenAsync(new Firmenangaben(Name: "Gerold Mader IT"), "Geri");
        var id = await AusgestellteRechnungAsync();
        var v = await _post.VorschlagAsync(id);
        Assert.Equal("office@huber.at", v.An);
        Assert.Equal("Rechnung RE-2027-0001 – Gerold Mader IT", v.Betreff);
        Assert.Contains("160,00 €", v.Text);
        Assert.Equal("RE-2027-0001.pdf", v.Dateiname);
    }

    [Fact]
    public async Task Senden_haengt_das_abgelegte_PDF_an_und_protokolliert()
    {
        var id = await AusgestellteRechnungAsync();
        var (pdf, _) = await _rechnungen.PdfAsync(id);
        var v = await _post.SendenAsync(id, " office@huber.at ", "Rechnung RE-2027-0001", "Text", "Geri");

        var mail = Assert.Single(_versand.Gesendet);
        Assert.Equal("office@huber.at", mail.An);
        var anhang = Assert.Single(mail.Anhaenge);
        Assert.Equal(("RE-2027-0001.pdf", "application/pdf"), (anhang.Dateiname, anhang.Typ));
        Assert.Equal(pdf, anhang.Daten);
        Assert.True(v.Ok);
        Assert.Equal(Belegablage.Pruefsumme(pdf), v.PdfPruefsumme);
        Assert.Single(await _post.VerlaufAsync(id));
        Assert.Contains(await _db.Protokoll.ToListAsync(), p => p.Aktion == "per E-Mail gesendet" && p.Text!.Contains("RE-2027-0001 an office@huber.at"));
    }

    [Fact]
    public async Task Fehlgeschlagener_Versand_steht_trotzdem_im_Verlauf()
    {
        var id = await AusgestellteRechnungAsync();
        _versand.Fehler = "Anmeldung am SMTP-Server fehlgeschlagen";
        var e = await Assert.ThrowsAsync<InvalidOperationException>(() => _post.SendenAsync(id, "office@huber.at", "B", "T", "Geri"));
        Assert.Equal("Anmeldung am SMTP-Server fehlgeschlagen", e.Message);
        var v = Assert.Single(await _post.VerlaufAsync(id));
        Assert.False(v.Ok);
        Assert.Equal("Anmeldung am SMTP-Server fehlgeschlagen", v.Fehler);
        Assert.Contains(await _db.Protokoll.ToListAsync(), p => p.Aktion == "E-Mail fehlgeschlagen");
    }

    [Fact]
    public async Task Testbetrieb_haelt_die_Umleitung_fest()
    {
        var id = await AusgestellteRechnungAsync();
        _versand.Umleiten = "geri@test.at";
        var v = await _post.SendenAsync(id, "office@huber.at", "B", "T", "Geri");
        Assert.Equal("geri@test.at", v.UmgeleitetAn);
        Assert.Equal("office@huber.at", v.An);
    }

    [Fact]
    public async Task Entwurf_und_falsche_Adresse_werden_nicht_gesendet()
    {
        var id = await AusgestellteRechnungAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() => _post.SendenAsync(id, "a@huber.at; b@huber.at", "B", "T", "Geri"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => _post.SendenAsync(id, "office@huber.at", " ", "T", "Geri"));
        var kunde = (await _db.Rechnungen.SingleAsync()).KundeId;
        var entwurf = await _rechnungen.EntwurfSpeichernAsync(0, kunde, new Rechnungsinhalt(Rechnungsart.Rechnung, null, new DateOnly(2027, 9, 15),
            new DateOnly(2027, 9, 1), new DateOnly(2027, 9, 15), 14, new Rechnungsempfaenger("", null, null, null), [new Rechnungsposition("x", 1, "Stück", 1m)]), "Geri");
        await Assert.ThrowsAsync<InvalidOperationException>(() => _post.SendenAsync(entwurf, "office@huber.at", "B", "T", "Geri"));
        Assert.Empty(_versand.Gesendet);
    }

    [Fact]
    public async Task Veraendertes_PDF_wird_nicht_gesendet()
    {
        var id = await AusgestellteRechnungAsync();
        var datei = (await _db.Rechnungen.SingleAsync(r => r.Id == id)).PdfDatei!;
        await File.WriteAllTextAsync(Path.Combine(_ordner, datei), "%PDF- manipuliert");
        await Assert.ThrowsAsync<InvalidOperationException>(() => _post.SendenAsync(id, "office@huber.at", "B", "T", "Geri"));
        Assert.Empty(_versand.Gesendet);
    }

    // --- Postfach ---

    private static readonly byte[] Pdf = [.. "%PDF-1.7 Rechnung A1 Hosting"u8];

    private static EingangsMail Mail(string id = "abc@lieferant.at", string von = "Rechnung@Hoster.at", params MailAnhang[] anhaenge) =>
        new(id, new DateTime(2027, 9, 14, 8, 0, 0, DateTimeKind.Utc), von, "Hoster GmbH", "Ihre Rechnung 4711",
            "Sehr geehrter Kunde,\n\nanbei Ihre Rechnung.\n\n> zitiert\n-- \nSignatur", anhaenge);

    [Fact]
    public async Task Mail_wird_einmal_eingelesen_und_der_PDF_Anhang_abgelegt()
    {
        var m = Mail(anhaenge: [new MailAnhang("Rechnung_4711.pdf", "application/pdf", Pdf), new MailAnhang("agb.docx", "application/msword", [1, 2, 3]),
            new MailAnhang("logo.png", "image/png", [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0])]);
        Assert.True(await _postfach.EinlesenAsync(m, ["buchhaltung@double-out.at"]));
        Assert.False(await _postfach.EinlesenAsync(m, ["buchhaltung@double-out.at"]));

        var p = Assert.Single(await _postfach.ListeAsync(Postfachstand.Neu));
        Assert.Equal("rechnung@hoster.at", p.Von);
        Assert.Equal("agb.docx", p.AndereAnhaenge);
        Assert.StartsWith("Sehr geehrter Kunde, anbei Ihre Rechnung.", p.Auszug);
        var a = Assert.Single(p.Anhaenge); // das kleine Logo zählt nicht als Beleg
        Assert.Equal(("Rechnung_4711.pdf", "application/pdf"), (a.Dateiname, a.Typ));
        Assert.StartsWith("postfach/2027/", a.Datei);
        var (inhalt, _) = await _postfach.AnhangLesenAsync(a.Id);
        Assert.Equal(Pdf, inhalt);
        Assert.Equal(1, await _postfach.AnzahlNeuAsync());
    }

    [Fact]
    public async Task Frueher_als_eigen_ignorierte_Mail_wird_neu_eingelesen()
    {
        // Bis jetzt galt auch die Firmen-E-Mail als eigen: Weitergeleitetes landete unsichtbar unter „ignoriert“ (Geri 07.12.).
        var m = Mail(von: "office@firma.at", anhaenge: new MailAnhang("Rechnung.pdf", "application/pdf", Pdf));
        Assert.True(await _postfach.EinlesenAsync(m, ["office@firma.at", "buchhaltung@double-out.at"]));
        Assert.Contains(m.MessageId, await _postfach.BekannteAsync([m.MessageId], ["office@firma.at"]));
        Assert.Empty(await _postfach.BekannteAsync([m.MessageId], ["buchhaltung@double-out.at"]));

        Assert.True(await _postfach.EinlesenAsync(m, ["buchhaltung@double-out.at"]));
        var p = Assert.Single(await _postfach.ListeAsync(Postfachstand.Neu));
        Assert.Single(p.Anhaenge);
        Assert.Null(p.ErledigtVon);
        Assert.Contains(m.MessageId, await _postfach.BekannteAsync([m.MessageId], ["buchhaltung@double-out.at"]));
        Assert.False(await _postfach.EinlesenAsync(m, ["buchhaltung@double-out.at"]));
        Assert.Equal(1, (await _postfach.AnzahlAsync())[Postfachstand.Neu]);
    }

    [Fact]
    public async Task Von_Hand_ignorierte_Mail_bleibt_ignoriert()
    {
        var m = Mail(anhaenge: new MailAnhang("Rechnung.pdf", "application/pdf", Pdf));
        await _postfach.EinlesenAsync(m, []);
        await _postfach.StandSetzenAsync((await _postfach.ListeAsync(Postfachstand.Neu)).Single().Id, Postfachstand.Ignoriert, "Geri");
        Assert.Contains(m.MessageId, await _postfach.BekannteAsync([m.MessageId], []));
        Assert.False(await _postfach.EinlesenAsync(m, []));
    }

    [Fact]
    public async Task Mail_von_der_eigenen_Adresse_wird_ignoriert()
    {
        Assert.True(await _postfach.EinlesenAsync(Mail(von: "Buchhaltung@Double-Out.at", anhaenge: new MailAnhang("RE-2027-0001.pdf", "application/pdf", Pdf)),
            ["buchhaltung@double-out.at"]));
        Assert.Empty(await _postfach.ListeAsync(Postfachstand.Neu));
        var p = Assert.Single(await _postfach.ListeAsync(Postfachstand.Ignoriert));
        Assert.Empty(p.Anhaenge);
    }

    [Fact]
    public async Task Anhang_als_Ausgabe_buchen_erledigt_die_Mail()
    {
        await _postfach.EinlesenAsync(Mail(anhaenge: new MailAnhang("Rechnung_4711.pdf", "application/pdf", Pdf)), []);
        var a = (await _postfach.ListeAsync(Postfachstand.Neu)).Single().Anhaenge.Single();
        var id = await _postfach.AlsAusgabeBuchenAsync(a.Id, new NeueAusgabe("Hosting September", "Server/Hosting", new DateOnly(2027, 9, 1),
            new DateOnly(2027, 9, 14), 12.90m, Zahlungsweg.Bank), "Geri");

        var ausgabe = await _db.Ausgaben.SingleAsync(x => x.Id == id);
        var (beleg, b) = await _ausgaben.BelegLesenAsync(ausgabe.BelegId!.Value);
        Assert.Equal(Pdf, beleg);
        Assert.Equal("Rechnung_4711.pdf", b.Dateiname);
        Assert.StartsWith("ausgaben/2027/", b.Datei);
        Assert.Empty(await _postfach.ListeAsync(Postfachstand.Neu));
        Assert.Equal(id, (await _postfach.ListeAsync(Postfachstand.Erledigt)).Single().Anhaenge.Single().AusgabeId);
        await Assert.ThrowsAsync<InvalidOperationException>(() => _postfach.AlsAusgabeBuchenAsync(a.Id, new NeueAusgabe("x", "Server/Hosting", null,
            new DateOnly(2027, 9, 14), 1m, Zahlungsweg.Bank), "Geri"));
        Assert.Single(await _db.Ausgaben.ToListAsync());
    }

    [Fact]
    public async Task Fehler_beim_Buchen_laesst_den_Anhang_offen()
    {
        await _postfach.EinlesenAsync(Mail(anhaenge: new MailAnhang("r.pdf", "application/pdf", Pdf)), []);
        var a = (await _postfach.ListeAsync(Postfachstand.Neu)).Single().Anhaenge.Single();
        await Assert.ThrowsAsync<InvalidOperationException>(() => _postfach.AlsAusgabeBuchenAsync(a.Id, new NeueAusgabe("", "Server/Hosting", null,
            new DateOnly(2027, 9, 14), 12.90m, Zahlungsweg.Bank), "Geri"));
        _db.ChangeTracker.Clear();
        Assert.Null((await _postfach.ListeAsync(Postfachstand.Neu)).Single().Anhaenge.Single().AusgabeId);
        Assert.Empty(await _db.Ausgaben.ToListAsync());
    }

    [Fact]
    public async Task Anhang_als_Beleg_zu_einer_Ausgabe_ohne_Beleg_nachreichen()
    {
        var ausgabe = await _ausgaben.BuchenAsync(new NeueAusgabe("A1 Internet", "Internet/Telefon", null, new DateOnly(2027, 9, 10), 39.90m,
            Zahlungsweg.Bank), "Bankabgleich");
        Assert.Contains(await _postfach.AusgabenOhneBelegAsync(), o => o.Id == ausgabe && o.Betrag == 39.90m);
        await _postfach.EinlesenAsync(Mail(anhaenge: new MailAnhang("A1.pdf", "application/pdf", Pdf)), []);
        var a = (await _postfach.ListeAsync(Postfachstand.Neu)).Single().Anhaenge.Single();

        await _postfach.BelegNachreichenAsync(a.Id, ausgabe, "Geri");
        Assert.NotNull((await _db.Ausgaben.AsNoTracking().SingleAsync(x => x.Id == ausgabe)).BelegId);
        Assert.DoesNotContain(await _postfach.AusgabenOhneBelegAsync(), o => o.Id == ausgabe);
        Assert.Single(await _postfach.ListeAsync(Postfachstand.Erledigt));
    }

    [Fact]
    public async Task Mail_ohne_Beleg_kann_erledigt_und_zurueckgeholt_werden()
    {
        await _postfach.EinlesenAsync(Mail(), []);
        var id = (await _postfach.ListeAsync(Postfachstand.Neu)).Single().Id;
        await _postfach.StandSetzenAsync(id, Postfachstand.Ignoriert, "Geri");
        Assert.Equal("Geri", (await _postfach.ListeAsync(Postfachstand.Ignoriert)).Single().ErledigtVon);
        await _postfach.StandSetzenAsync(id, Postfachstand.Neu, "Geri");
        Assert.Null((await _postfach.ListeAsync(Postfachstand.Neu)).Single().ErledigtAmUtc);
        Assert.Equal(2, await _db.Protokoll.CountAsync(p => p.Bereich == "Postfach"));
    }

    [Fact]
    public async Task Auszug_ohne_Zitat_und_Weiterleitung() =>
        Assert.Equal("Hallo, Rechnung anbei.", PostfachDienst.Auszug("Hallo,\r\n\r\nRechnung anbei.\r\n\r\n-----Original Message-----\r\nVon: x"));

    [Fact]
    public async Task Mailvorlage_wird_gespeichert_und_leer_abgelehnt()
    {
        Assert.Equal(Buchhaltung.Engine.Post.Rechnungsmail.Vorschlag, await _einstellungen.MailvorlageAsync());
        await _einstellungen.MailvorlageSetzenAsync(new("Rechnung {Nummer}", "Text"), "Geri");
        Assert.Equal("Rechnung {Nummer}", (await _einstellungen.MailvorlageAsync()).Betreff);
        await Assert.ThrowsAsync<InvalidOperationException>(() => _einstellungen.MailvorlageSetzenAsync(new("", "Text"), "Geri"));
        await _einstellungen.MailSetzenAsync(new MailEinstellung(SmtpHost: "smtp.test", Absender: "buchhaltung@double-out.at", Abruf: true), "Geri");
        Assert.True((await _einstellungen.MailAsync()).Abruf);
    }
}
