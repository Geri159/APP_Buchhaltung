using System.Text;
using Buchhaltung.Data;
using Buchhaltung.Data.Dienste;
using Buchhaltung.Data.Entities;
using Buchhaltung.Engine.Bank;
using Buchhaltung.Engine.Import;
using Buchhaltung.Engine.Rechnungen;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Buchhaltung.Tests.Data;

public sealed class BankUndEinnahmenTests : IDisposable
{
    private sealed class Uhr(DateTimeOffset jetzt) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => jetzt;
    }

    private sealed class TestPdf : IRechnungsPdf
    {
        public byte[] Erzeugen(Rechnungsinhalt inhalt, Briefkopf kopf) => Encoding.UTF8.GetBytes("PDF " + inhalt.Nummer);
    }

    private const string Kopf = "Nummer;Art;Datum;Kunde;Land;UID Kunde;Leistung;Leistung von;Leistung bis;Netto;Umsatzsteuer;Brutto;Steuerfall;Bezahlt;Bezahlt am;Stand\r\n";
    private const string Export1 = Kopf +
        "2027-0005;Rechnung;28.05.2027;DC Pfeilwerk Linz;AT;;Jahresabo;01.06.2027;31.05.2028;380,00;0,00;380,00;Kleinunternehmer;380,00;03.06.2027;bezahlt\r\n" +
        "2027-0011;Rechnung;05.09.2027;DC Oche Innsbruck;AT;;Jahresabo;01.06.2027;31.05.2028;380,00;0,00;380,00;Kleinunternehmer;0,00;;offen\r\n";

    private readonly SqliteConnection _verbindung = new("DataSource=:memory:");
    private readonly BuchhaltungDb _db;
    private readonly string _ordner = Path.Combine(Path.GetTempPath(), "belege-" + Guid.NewGuid().ToString("N"));
    private readonly EinnahmenDienst _einnahmen;
    private readonly BankDienst _bank;
    private readonly RechnungDienst _rechnungen;
    private readonly AusgabenDienst _ausgaben;
    private readonly KundenDienst _kunden;

    public BankUndEinnahmenTests()
    {
        _verbindung.Open();
        _db = new BuchhaltungDb(new DbContextOptionsBuilder<BuchhaltungDb>().UseSqlite(_verbindung).Options);
        _db.Database.EnsureCreated();
        var uhr = new Uhr(new DateTimeOffset(2027, 10, 2, 8, 0, 0, TimeSpan.Zero));
        var ablage = new Belegablage(_ordner);
        var einst = new EinstellungDienst(_db, uhr);
        _einnahmen = new EinnahmenDienst(_db, uhr, einst);
        _rechnungen = new RechnungDienst(_db, uhr, ablage, new TestPdf(), einst);
        _ausgaben = new AusgabenDienst(_db, uhr, ablage, new GrenzwertDienst(_db, uhr));
        _bank = new BankDienst(_db, uhr, ablage, _einnahmen, _ausgaben, _rechnungen, einst);
        _kunden = new KundenDienst(_db, uhr);
    }

    public void Dispose()
    {
        _db.Dispose();
        _verbindung.Dispose();
        if (Directory.Exists(_ordner)) Directory.Delete(_ordner, true);
    }

    private static string Eintrag(string betrag, string richtung, string datum, string name, string zweck, string ref_) => $"""
        <Ntry><Amt Ccy="EUR">{betrag}</Amt><CdtDbtInd>{richtung}</CdtDbtInd><Sts><Cd>BOOK</Cd></Sts><BookgDt><Dt>{datum}</Dt></BookgDt>
          <NtryDtls><TxDtls><Refs><EndToEndId>{ref_}</EndToEndId></Refs>
          <RltdPties><{(richtung == "CRDT" ? "Dbtr" : "Cdtr")}><Pty><Nm>{name}</Nm></Pty></{(richtung == "CRDT" ? "Dbtr" : "Cdtr")}></RltdPties>
          <RmtInf><Ustrd>{zweck}</Ustrd></RmtInf></TxDtls></NtryDtls></Ntry>
        """;

    private static byte[] Auszug(params string[] eintraege) => Encoding.UTF8.GetBytes($"""
        <?xml version="1.0" encoding="UTF-8"?>
        <Document xmlns="urn:iso:std:iso:20022:tech:xsd:camt.053.001.08"><BkToCstmrStmt><GrpHdr><MsgId>M</MsgId><CreDtTm>2027-10-01T06:00:00</CreDtTm></GrpHdr>
        <Stmt><Id>A1</Id><Acct><Id><IBAN>AT611904300234573201</IBAN></Id><Ccy>EUR</Ccy></Acct>
        {string.Join("\n", eintraege)}
        </Stmt></BkToCstmrStmt></Document>
        """);

    [Fact]
    public async Task DoubleOut_Import_ist_wiederholbar_und_ergaenzt_nur_Zahlungen()
    {
        var lauf = await _einnahmen.ImportierenAsync(DoubleOutExport.Lesen(Export1), "vertraege-2027.csv", "Geri");
        Assert.Equal((2, 2, 0, 0), (lauf.Gelesen, lauf.Neu, lauf.ZahlungErgaenzt, lauf.Abweichungen));
        Assert.Equal(2, await _db.Kunden.CountAsync(k => k.AusDoubleOut));

        var nochmal = await _einnahmen.ImportierenAsync(DoubleOutExport.Lesen(Export1), "vertraege-2027.csv", "Geri");
        Assert.Equal((0, 2, 0), (nochmal.Neu, nochmal.Unveraendert, nochmal.ZahlungErgaenzt));
        Assert.Single(await _db.DoubleOutZahlungen.ToListAsync());

        var export2 = Export1.Replace("380,00;0,00;380,00;Kleinunternehmer;0,00;;offen", "380,00;0,00;380,00;Kleinunternehmer;380,00;20.09.2027;bezahlt")
            .Replace("28.05.2027;DC Pfeilwerk Linz", "29.05.2027;DC Pfeilwerk Linz");
        var dritter = await _einnahmen.ImportierenAsync(DoubleOutExport.Lesen(export2), "vertraege-2027b.csv", "Geri");
        Assert.Equal(1, dritter.ZahlungErgaenzt);
        Assert.Equal(1, dritter.Abweichungen);
        Assert.Equal(new DateOnly(2027, 5, 28), (await _db.DoubleOutRechnungen.SingleAsync(r => r.Nummer == "2027-0005")).Datum);   // nicht überschrieben

        var zeilen = await _einnahmen.ZeilenAsync(2027);
        Assert.Equal(760m, zeilen.Sum(z => z.BezahltImJahr));
        Assert.All(zeilen, z => Assert.False(z.IstOffen));
    }

    [Fact]
    public async Task Kontoauszug_wird_nur_einmal_uebernommen_und_Vorschlag_trifft_DoubleOut_und_eigene_Rechnung()
    {
        await _einnahmen.ImportierenAsync(DoubleOutExport.Lesen(Export1), "vertraege-2027.csv", "Geri");
        var kunde = await _kunden.SpeichernAsync(new Kunde { Name = "Huber", Stundensatz = 80m }, "Geri");
        var entwurf = await _rechnungen.EntwurfSpeichernAsync(0, kunde, new Rechnungsinhalt(Rechnungsart.Rechnung, null, new DateOnly(2027, 9, 20),
            new DateOnly(2027, 9, 1), new DateOnly(2027, 9, 20), 14, new Rechnungsempfaenger("Huber", null, null, null), [new Rechnungsposition("Betreuung", 2, "Std.", 80m)]), "Geri");
        await _rechnungen.AusstellenAsync(entwurf, "Geri");

        var datei = Auszug(
            Eintrag("380.00", "CRDT", "2027-09-25", "DC Oche Innsbruck", "Rechnung 2027-0011", "E1"),
            Eintrag("160.00", "CRDT", "2027-09-28", "Huber", "RE-2027-0001", "E2"),
            Eintrag("18.90", "DBIT", "2027-09-12", "HETZNER ONLINE GMBH", "Server", "E3"));
        var erg = await _bank.EinlesenAsync(datei, "camt.xml", "Geri");
        Assert.Equal(3, erg.Neu);
        var zweimal = await _bank.EinlesenAsync(datei, "camt.xml", "Geri");
        Assert.Equal((0, 3), (zweimal.Neu, zweimal.Doppelt));

        var zeilen = await _bank.ZeilenAsync();
        var oche = zeilen.Single(z => z.Umsatz.Gegenpartei == "DC Oche Innsbruck");
        Assert.Equal(["2027-0011"], oche.Vorschlag!.Rechnungen);
        Assert.True(oche.Vorschlag.Sicher);
        var huber = zeilen.Single(z => z.Umsatz.Gegenpartei == "Huber");
        Assert.Equal(["RE-2027-0001"], huber.Vorschlag!.Rechnungen);

        await _bank.BestaetigenAsync(oche.Umsatz.Id, new Bankentscheidung.Rechnungen(oche.Vorschlag.Rechnungen), "Geri");
        await _bank.BestaetigenAsync(huber.Umsatz.Id, new Bankentscheidung.Rechnungen(huber.Vorschlag.Rechnungen), "Geri");
        Assert.Empty(await _einnahmen.OffeneAsync());

        // Rückgängig: Gegenbetrag, Rechnung wieder offen, nichts gelöscht.
        await _bank.RueckgaengigAsync(oche.Umsatz.Id, "Geri");
        Assert.Equal(["2027-0011"], (await _einnahmen.OffeneAsync()).Select(e => e.Beleg));
        Assert.Equal(3, await _db.DoubleOutZahlungen.CountAsync());
    }

    [Fact]
    public async Task Ausgang_wird_zur_neuen_Ausgabe_und_Kategorie_wird_gelernt()
    {
        await _bank.EinlesenAsync(Auszug(
            Eintrag("18.90", "DBIT", "2027-08-12", "HETZNER ONLINE GMBH", "Server Aug", "H1"),
            Eintrag("18.90", "DBIT", "2027-09-12", "Hetzner  Online GmbH", "Server Sep", "H2")), "camt.xml", "Geri");
        var erste = (await _bank.ZeilenAsync()).First(z => z.Umsatz.Verwendungszweck == "Server Aug");
        Assert.Equal(Vorschlagsart.Keiner, erste.Vorschlag!.Art);
        await _bank.BestaetigenAsync(erste.Umsatz.Id, new Bankentscheidung.NeueAusgabe("Hetzner Online", "Server/Hosting"), "Geri");

        var zweite = (await _bank.ZeilenAsync()).First(z => z.Umsatz.Verwendungszweck == "Server Sep");
        Assert.Equal("Server/Hosting", zweite.Vorschlag!.Kategorie);

        var a = await _db.Ausgaben.SingleAsync();
        Assert.Equal((erste.Umsatz.Schluessel, 18.90m, Zahlungsweg.Bank), (a.Bankschluessel, a.Betrag, a.Zahlungsweg));

        await _bank.RueckgaengigAsync(erste.Umsatz.Id, "Geri");
        Assert.Equal(0m, await _db.Ausgaben.SumAsync(x => x.Betrag));   // Gegenbuchung
    }

    [Fact]
    public async Task Schon_erfasste_Ausgabe_wird_vorgeschlagen()
    {
        var id = await _ausgaben.BuchenAsync(new NeueAusgabe("Hetzner", "Server/Hosting", null, new DateOnly(2027, 9, 10), 18.90m, Zahlungsweg.Bank), "Geri");
        await _bank.EinlesenAsync(Auszug(Eintrag("18.90", "DBIT", "2027-09-12", "HETZNER", "Server", "H3")), "camt.xml", "Geri");
        var z = Assert.Single(await _bank.ZeilenAsync());
        Assert.Equal(id, z.Vorschlag!.AusgabeId);
        await _bank.BestaetigenAsync(z.Umsatz.Id, new Bankentscheidung.VorhandeneAusgabe(id), "Geri");
        Assert.Equal(z.Umsatz.Schluessel, (await _db.Ausgaben.SingleAsync()).Bankschluessel);
    }

    [Fact]
    public async Task Kein_CAMT_wird_abgelehnt() =>
        await Assert.ThrowsAsync<InvalidOperationException>(() => _bank.EinlesenAsync("Datum;Betrag\n1;2"u8.ToArray(), "x.csv", "Geri"));

    [Fact]
    public void Eigene_Nummer_wird_nicht_mit_DoubleOut_verwechselt()
    {
        var b = new Bankimport.Bankbuchung("k", new DateOnly(2027, 9, 1), null, 100m, "EUR", "X", null, "RE-2027-0001 und 2027-0002", null, false, true);
        Assert.Equal(["RE-2027-0001", "2027-0002"], Zuordnung.NummernIn(b));
    }

    [Fact]
    public async Task CSV_nach_CAMT_uebernimmt_nur_Neues()
    {
        await _bank.EinlesenAsync(Auszug(Eintrag("18.90", "DBIT", "2027-09-12", "HETZNER ONLINE GMBH", "Server", "E3")), "camt.xml", "Geri");
        var csv = Encoding.UTF8.GetBytes("Buchungsdatum;Partnername;Verwendungszweck;Betrag\r\n" +
            "12.09.2027;HETZNER ONLINE GMBH;Server;-18,90\r\n" +
            "14.09.2027;A1 Telekom;Handy;-25,00\r\n");
        var erg = await _bank.EinlesenAsync(csv, "umsaetze.csv", "Geri");
        Assert.Equal((1, 1), (erg.Neu, erg.Doppelt));
        Assert.Equal((0, 2), ((await _bank.EinlesenAsync(csv, "umsaetze.csv", "Geri")).Neu, 2));
        Assert.Equal(2, await _db.Bankumsaetze.CountAsync());
        Assert.Equal("text/csv", (await _db.Belege.OrderBy(b => b.Id).LastAsync()).Typ);
    }
}
