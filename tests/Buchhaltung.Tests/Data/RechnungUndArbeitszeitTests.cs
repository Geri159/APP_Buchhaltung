using Buchhaltung.Data;
using Buchhaltung.Data.Dienste;
using Buchhaltung.Data.Entities;
using Buchhaltung.Engine.Arbeitszeit;
using Buchhaltung.Engine.Rechnungen;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Buchhaltung.Tests.Data;

public sealed class RechnungUndArbeitszeitTests : IDisposable
{
    private sealed class TestPdf : IRechnungsPdf
    {
        public byte[] Erzeugen(Rechnungsinhalt inhalt, Briefkopf kopf) =>
            System.Text.Encoding.UTF8.GetBytes($"PDF {inhalt.Nummer} {inhalt.Summe.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)}");
    }

    private sealed class Uhr(DateTimeOffset jetzt) : TimeProvider
    {
        public DateTimeOffset Jetzt { get; set; } = jetzt;
        public override DateTimeOffset GetUtcNow() => Jetzt;
    }

    private readonly SqliteConnection _verbindung = new("DataSource=:memory:");
    private readonly BuchhaltungDb _db;
    private readonly string _ordner = Path.Combine(Path.GetTempPath(), "belege-" + Guid.NewGuid().ToString("N"));
    private readonly Uhr _uhr = new(new DateTimeOffset(2027, 9, 15, 11, 44, 0, TimeSpan.Zero)); // 13:44 in Wien
    private readonly EinstellungDienst _einstellungen;
    private readonly RechnungDienst _rechnungen;
    private readonly ArbeitszeitDienst _zeit;
    private readonly KundenDienst _kunden;

    public RechnungUndArbeitszeitTests()
    {
        _verbindung.Open();
        _db = new BuchhaltungDb(new DbContextOptionsBuilder<BuchhaltungDb>().UseSqlite(_verbindung).Options);
        _db.Database.EnsureCreated();
        _einstellungen = new EinstellungDienst(_db, _uhr);
        _rechnungen = new RechnungDienst(_db, _uhr, new Belegablage(_ordner), new TestPdf(), _einstellungen);
        _zeit = new ArbeitszeitDienst(_db, _uhr, _einstellungen);
        _kunden = new KundenDienst(_db, _uhr);
    }

    public void Dispose()
    {
        _db.Dispose();
        _verbindung.Dispose();
        if (Directory.Exists(_ordner)) Directory.Delete(_ordner, true);
    }

    private Task<int> HuberAsync() => _kunden.SpeichernAsync(
        new Kunde { Name = "Huber Steuerberatung", Strasse = "Hauptplatz 5", Plz = "6060", Ort = "Hall in Tirol", Stundensatz = 80m }, "Geri");

    private static Rechnungsinhalt Inhalt(params Rechnungsposition[] p) => new(Rechnungsart.Rechnung, null, new DateOnly(2027, 9, 15),
        new DateOnly(2027, 9, 1), new DateOnly(2027, 9, 15), 14, new Rechnungsempfaenger("", null, null, null), p);

    [Fact]
    public async Task Ausstellen_vergibt_Nummer_friert_ein_legt_PDF_ab_und_verrechnet_Stunden()
    {
        var huber = await HuberAsync();
        var z = await _zeit.NachtragenAsync(huber, "Drucker eingebunden", new DateOnly(2027, 9, 14), new TimeOnly(16, 0), new TimeOnly(16, 29), "Geri");
        var posten = await _zeit.PostenAsync();
        var stunden = Stundenuebernahme.AlsPositionen(posten, huber, 80m);
        Assert.Equal(30, posten.Single().Minuten);

        var id = await _rechnungen.EntwurfSpeichernAsync(0, huber, Inhalt([new("Pauschale", 1, "Pauschale", 120m), .. stunden]), "Geri");
        Assert.Empty(await _rechnungen.AusstellenAsync(id, "Geri"));

        var (r, inhalt) = (await _rechnungen.LadenAsync(id))!.Value;
        Assert.Equal("RE-2027-0001", r.Nummer);
        Assert.Equal("Huber Steuerberatung", inhalt.Empfaenger.Name);
        Assert.Equal(160m, r.Betrag);
        Assert.Equal(RechnungDienst.InhaltPruefsumme(r.Inhalt), r.Pruefsumme);
        var (pdf, name) = await _rechnungen.PdfAsync(id);
        Assert.Equal("RE-2027-0001.pdf", name);
        Assert.Equal("PDF RE-2027-0001 160.00", System.Text.Encoding.UTF8.GetString(pdf));
        Assert.Equal("RE-2027-0001", (await _zeit.PostenAsync()).Single(p => p.Id == z).Verrechnet);

        await Assert.ThrowsAsync<InvalidOperationException>(() => _rechnungen.EntwurfSpeichernAsync(id, huber, Inhalt(new Rechnungsposition("x", 1, "Stück", 1m)), "Geri"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => _zeit.VerwerfenAsync(z, "Geri"));
    }

    [Fact]
    public async Task Ausstellen_meldet_Fehler_und_laesst_den_Entwurf_unveraendert()
    {
        var huber = await HuberAsync();
        var id = await _rechnungen.EntwurfSpeichernAsync(0, huber, Inhalt(new Rechnungsposition("", 0, "Stück", 10m)), "Geri");
        var fehler = await _rechnungen.AusstellenAsync(id, "Geri");
        Assert.NotEmpty(fehler);
        Assert.Equal(Rechnungsstand.Entwurf, (await _rechnungen.LadenAsync(id))!.Value.Rechnung.Stand);
        Assert.False(Directory.Exists(_ordner));
    }

    [Fact]
    public async Task Storno_hat_eigene_Nummer_und_gibt_die_Stunden_wieder_frei()
    {
        var huber = await HuberAsync();
        await _zeit.NachtragenAsync(huber, "Notebook", new DateOnly(2027, 9, 10), new TimeOnly(9, 0), new TimeOnly(10, 0), "Geri");
        var stunden = Stundenuebernahme.AlsPositionen(await _zeit.PostenAsync(), huber, 80m);
        var id = await _rechnungen.EntwurfSpeichernAsync(0, huber, Inhalt([.. stunden]), "Geri");
        await _rechnungen.AusstellenAsync(id, "Geri");

        var storno = await _rechnungen.StornierenAsync(id, new DateOnly(2027, 9, 16), "Geri");
        var liste = await _rechnungen.ListeAsync(2027);
        Assert.Equal("RE-2027-0002", liste.Single(z => z.Id == storno).Nummer);
        Assert.Equal(-80m, liste.Single(z => z.Id == storno).Betrag);
        Assert.Equal("RE-2027-0001", liste.Single(z => z.Id == storno).BezugNummer);
        Assert.Equal("RE-2027-0002", liste.Single(z => z.Id == id).StorniertDurch);
        Assert.False(liste.Single(z => z.Id == id).IstOffen);
        Assert.Equal(Zeitstand.Offen, (await _zeit.PostenAsync()).Single().Stand);
        await Assert.ThrowsAsync<InvalidOperationException>(() => _rechnungen.StornierenAsync(id, new DateOnly(2027, 9, 16), "Geri"));
    }

    [Fact]
    public async Task Nach_einer_Zahlung_nur_Gutschrift_statt_Storno()
    {
        var huber = await HuberAsync();
        var id = await _rechnungen.EntwurfSpeichernAsync(0, huber, Inhalt(new Rechnungsposition("Pauschale", 1, "Pauschale", 120m)), "Geri");
        await _rechnungen.AusstellenAsync(id, "Geri");
        await _rechnungen.ZahlungErfassenAsync(id, new DateOnly(2027, 9, 20), 120m, "Bank", "Geri");
        Assert.False((await _rechnungen.ListeAsync(2027)).Single().IstOffen);
        await Assert.ThrowsAsync<InvalidOperationException>(() => _rechnungen.StornierenAsync(id, new DateOnly(2027, 9, 21), "Geri"));
        var g = await _rechnungen.GutschriftAsync(id, new DateOnly(2027, 9, 21), "Nachlass", 20m, "Geri");
        Assert.Equal(-20m, (await _rechnungen.LadenAsync(g))!.Value.Rechnung.Betrag);
        Assert.True(await _db.Protokoll.CountAsync(p => p.Bereich == "Rechnung") >= 4);
    }

    [Fact]
    public async Task Fremde_oder_schon_verrechnete_Stunden_lassen_sich_nicht_uebernehmen()
    {
        var huber = await HuberAsync();
        var oche = await _kunden.SpeichernAsync(new Kunde { Name = "DC Oche Innsbruck", Stundensatz = 75m }, "Geri");
        await _zeit.NachtragenAsync(oche, "Schulung", new DateOnly(2027, 9, 14), new TimeOnly(9, 0), new TimeOnly(12, 0), "Geri");
        var fremd = Stundenuebernahme.AlsPositionen(await _zeit.PostenAsync(), oche, 75m);
        await Assert.ThrowsAsync<InvalidOperationException>(() => _rechnungen.EntwurfSpeichernAsync(0, huber, Inhalt([.. fremd]), "Geri"));

        await _zeit.DoubleOutZuordnenAsync([fremd[0].ZeiteintragIds![0]], "2027-0012", "Geri");
        await Assert.ThrowsAsync<InvalidOperationException>(() => _rechnungen.EntwurfSpeichernAsync(0, oche, Inhalt([.. fremd]), "Geri"));
        Assert.Equal(Zeitstand.Verrechnet, (await _zeit.PostenAsync()).Single().Stand);
    }

    [Fact]
    public async Task Stoppuhr_rundet_auf_den_Takt_und_stoppt_vor_einem_neuen_Start()
    {
        var huber = await HuberAsync();
        await _einstellungen.SetzenAsync(EinstellungDienst.Abrechnungstakt, "15", "Geri");
        await _zeit.StartenAsync(huber, "Turnierbaum", "Geri");
        Assert.NotNull(await _zeit.LaufendAsync());
        Assert.Equal(new DateOnly(2027, 9, 15), (await _zeit.LaufendAsync())!.Datum);

        _uhr.Jetzt = _uhr.Jetzt.AddMinutes(72).AddSeconds(40);
        await _zeit.StartenAsync(null, "Updates", "Geri");
        _uhr.Jetzt = _uhr.Jetzt.AddMinutes(10);
        Assert.Equal(15, await _zeit.StoppenAsync("Geri"));
        Assert.Null(await _zeit.StoppenAsync("Geri"));

        var zeilen = await _zeit.ZeilenAsync(new DateOnly(2027, 9, 1));
        Assert.Equal([15, 75], zeilen.Select(z => z.Posten.Minuten!.Value));
        Assert.Equal(new TimeOnly(13, 44), zeilen[1].Von);
        Assert.Equal(Zeitstand.Intern, zeilen[0].Posten.Stand);
    }

    [Fact]
    public async Task Nachtragen_ueber_Mitternacht_und_Kundenaenderung_im_Protokoll()
    {
        var huber = await HuberAsync();
        await _zeit.NachtragenAsync(huber, "Wartung", new DateOnly(2027, 9, 14), new TimeOnly(23, 30), new TimeOnly(0, 30), "Geri");
        Assert.Equal(60, (await _zeit.PostenAsync()).Single().Minuten);

        var k = (await _kunden.LadenAsync(huber))!;
        k.Stundensatz = 85m;
        await _kunden.SpeichernAsync(k, "Geri");
        var eintrag = await _db.Protokoll.Where(p => p.Bereich == "Kunde" && p.Aktion == "geändert").SingleAsync();
        Assert.Contains("Stundensatz: 80", eintrag.Text);
    }
    [Fact]
    public async Task Offenen_Eintrag_aendern_rundet_neu_und_schreibt_alt_und_neu_ins_Protokoll()
    {
        var huber = await HuberAsync();
        var oche = await _kunden.SpeichernAsync(new Kunde { Name = "DC Oche Innsbruck", Stundensatz = 75m }, "Geri");
        await _einstellungen.SetzenAsync(EinstellungDienst.Abrechnungstakt, "15", "Geri");
        var id = await _zeit.NachtragenAsync(huber, "Drucker", new DateOnly(2027, 9, 14), new TimeOnly(16, 0), new TimeOnly(16, 29), "Geri");

        Assert.True(await _zeit.AendernAsync(id, oche, " Turnierbaum eingerichtet ", new DateOnly(2027, 9, 13), new TimeOnly(9, 0), new TimeOnly(10, 5), "Geri"));

        var p = (await _zeit.PostenAsync()).Single();
        Assert.Equal((oche, "DC Oche Innsbruck", "Turnierbaum eingerichtet", new DateOnly(2027, 9, 13), 75), (p.KundeId, p.Kunde, p.Taetigkeit, p.Datum, p.Minuten));
        var zeile = (await _zeit.ZeilenAsync(new DateOnly(2027, 9, 1))).Single();
        Assert.Equal((new TimeOnly(9, 0), (TimeOnly?)new TimeOnly(10, 5)), (zeile.Von, zeile.Bis));
        var eintrag = await _db.Protokoll.SingleAsync(x => x.Bereich == "Zeiteintrag" && x.Aktion == "geändert");
        Assert.Equal(id.ToString(), eintrag.Schluessel);
        Assert.Equal("Kunde: Huber Steuerberatung → DC Oche Innsbruck; Tätigkeit: Drucker → Turnierbaum eingerichtet; "
            + "Zeit: 14.09.2027 16:00–16:29 → 13.09.2027 09:00–10:05; Dauer: 30 → 75 Min.", eintrag.Text);
    }

    [Fact]
    public async Task Aendern_ohne_Unterschied_schreibt_nichts_und_intern_geht_ueber_Mitternacht()
    {
        var huber = await HuberAsync();
        var id = await _zeit.NachtragenAsync(huber, "Wartung", new DateOnly(2027, 9, 14), new TimeOnly(9, 0), new TimeOnly(10, 0), "Geri");
        Assert.False(await _zeit.AendernAsync(id, huber, "Wartung", new DateOnly(2027, 9, 14), new TimeOnly(9, 0), new TimeOnly(10, 0), "Geri"));
        Assert.False(await _db.Protokoll.AnyAsync(x => x.Aktion == "geändert"));

        Assert.True(await _zeit.AendernAsync(id, null, "Wartung", new DateOnly(2027, 9, 14), new TimeOnly(23, 30), new TimeOnly(0, 30), "Geri"));
        var p = (await _zeit.PostenAsync()).Single();
        Assert.Equal((Zeitstand.Intern, 60), (p.Stand, p.Minuten!.Value));
        Assert.StartsWith("Kunde: Huber Steuerberatung → Intern;", (await _db.Protokoll.SingleAsync(x => x.Aktion == "geändert")).Text);
    }

    [Fact]
    public async Task Laufende_Stoppuhr_nur_Kunde_Taetigkeit_und_Beginn_aendern()
    {
        var huber = await HuberAsync();
        var id = await _zeit.StartenAsync(null, "Updates", "Geri");
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _zeit.AendernAsync(id, huber, "Updates", new DateOnly(2027, 9, 15), new TimeOnly(13, 0), new TimeOnly(14, 0), "Geri"));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _zeit.AendernAsync(id, huber, "Updates", new DateOnly(2027, 9, 15), new TimeOnly(14, 30), null, "Geri"));

        Assert.True(await _zeit.AendernAsync(id, huber, "Server-Updates", new DateOnly(2027, 9, 15), new TimeOnly(13, 0), null, "Geri"));
        var l = (await _zeit.LaufendAsync())!;
        Assert.Equal((huber, "Server-Updates", (DateTime?)null), (l.KundeId, l.Taetigkeit, l.EndeUtc));
        _uhr.Jetzt = _uhr.Jetzt.AddMinutes(1);
        Assert.Equal(45, await _zeit.StoppenAsync("Geri"));
    }

    [Fact]
    public async Task Verrechnete_verworfene_und_fehlerhafte_Aenderungen_werden_abgelehnt()
    {
        var huber = await HuberAsync();
        var tag = new DateOnly(2027, 9, 14);
        var verrechnet = await _zeit.NachtragenAsync(huber, "Schulung", tag, new TimeOnly(9, 0), new TimeOnly(10, 0), "Geri");
        await _zeit.DoubleOutZuordnenAsync([verrechnet], "2027-0012", "Geri");
        var verworfen = await _zeit.NachtragenAsync(huber, "Doppelt", tag, new TimeOnly(11, 0), new TimeOnly(12, 0), "Geri");
        await _zeit.VerwerfenAsync(verworfen, "Geri");
        var offen = await _zeit.NachtragenAsync(huber, "Offen", tag, new TimeOnly(13, 0), new TimeOnly(14, 0), "Geri");

        await Assert.ThrowsAsync<InvalidOperationException>(() => _zeit.AendernAsync(verrechnet, huber, "Neu", tag, new TimeOnly(9, 0), new TimeOnly(11, 0), "Geri"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => _zeit.AendernAsync(verworfen, huber, "Neu", tag, new TimeOnly(11, 0), new TimeOnly(12, 0), "Geri"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => _zeit.AendernAsync(offen, 999, "Offen", tag, new TimeOnly(13, 0), new TimeOnly(14, 0), "Geri"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => _zeit.AendernAsync(offen, huber, "  ", tag, new TimeOnly(13, 0), new TimeOnly(14, 0), "Geri"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => _zeit.AendernAsync(offen, huber, "Offen", tag, new TimeOnly(13, 0), null, "Geri"));

        var posten = await _zeit.PostenAsync();
        Assert.Equal(("Schulung", 60), (posten.Single(x => x.Id == verrechnet).Taetigkeit, posten.Single(x => x.Id == verrechnet).Minuten!.Value));
        Assert.Equal("Offen", posten.Single(x => x.Id == offen).Taetigkeit);
        Assert.False(await _db.Protokoll.AnyAsync(x => x.Aktion == "geändert"));
    }
}
