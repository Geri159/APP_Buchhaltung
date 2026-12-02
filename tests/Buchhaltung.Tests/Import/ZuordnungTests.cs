using Buchhaltung.Bankimport;
using Buchhaltung.Engine.Bank;
using Buchhaltung.Engine.Ea;

namespace Buchhaltung.Tests.Import;

public class ZuordnungTests
{
    private static readonly Einnahme[] Offen =
    [
        new("2027-0007", new DateOnly(2027, 7, 20), new DateOnly(2027, 8, 3), null, 380m),
        new("2027-0011", new DateOnly(2027, 9, 5), new DateOnly(2027, 9, 19), null, 380m),
        new("2027-0012", new DateOnly(2027, 9, 6), new DateOnly(2027, 9, 20), null, 380m),
        new("2027-0013", new DateOnly(2027, 9, 6), new DateOnly(2027, 9, 20), null, 450m),
    ];

    private static readonly Dictionary<string, string> Kategorien = new() { ["HETZNER ONLINE GMBH"] = "Server/Hosting" };

    private static Bankbuchung Buchung(decimal betrag, string zweck, string? partei = null, string? referenz = null) =>
        new("k", new DateOnly(2027, 9, 15), null, betrag, "EUR", partei, null, zweck, referenz, false, true);

    [Fact]
    public void Rechnungsnummer_und_Betrag_passen_ergibt_sicheren_Vorschlag()
    {
        var v = Zuordnung.Vorschlagen(Buchung(380m, "RE 2027-0011 Jahresabo"), Offen, Kategorien);

        Assert.Equal(Vorschlagsart.Rechnung, v.Art);
        Assert.Equal(["2027-0011"], v.Rechnungen);
        Assert.True(v.Sicher);
    }

    [Fact]
    public void Zwei_Rechnungen_in_einer_Zahlung()
    {
        var v = Zuordnung.Vorschlagen(Buchung(760m, "Lizenz 2027-0007 und 2027-0012"), Offen, Kategorien);

        Assert.Equal(["2027-0007", "2027-0012"], v.Rechnungen);
        Assert.True(v.Sicher);
    }

    [Fact]
    public void Nummer_passt_aber_Betrag_nicht_ergibt_unsicheren_Vorschlag_mit_Grund()
    {
        var v = Zuordnung.Vorschlagen(Buchung(300m, "2027-0011"), Offen, Kategorien);

        Assert.False(v.Sicher);
        Assert.Contains("300", v.Grund);
    }

    [Fact]
    public void Nummer_in_der_Referenz_wird_auch_gefunden()
    {
        var v = Zuordnung.Vorschlagen(Buchung(450m, "Danke", referenz: "2027-0013"), Offen, Kategorien);
        Assert.Equal(["2027-0013"], v.Rechnungen);
    }

    [Fact]
    public void Ohne_Nummer_hilft_ein_eindeutiger_Betrag_nur_als_Hinweis()
    {
        var v = Zuordnung.Vorschlagen(Buchung(450m, "Abo"), Offen, Kategorien);
        Assert.Equal(["2027-0013"], v.Rechnungen);
        Assert.False(v.Sicher);

        var mehrdeutig = Zuordnung.Vorschlagen(Buchung(380m, "Abo"), Offen, Kategorien);
        Assert.Equal(Vorschlagsart.Keiner, mehrdeutig.Art);
    }

    [Fact]
    public void Ausgang_an_bekannten_Empfaenger_bekommt_dessen_Kategorie()
    {
        var v = Zuordnung.Vorschlagen(Buchung(-18.90m, "Invoice", "Hetzner  Online GmbH"), Offen, Kategorien);

        Assert.Equal(Vorschlagsart.Ausgabe, v.Art);
        Assert.Equal("Server/Hosting", v.Kategorie);
    }

    [Fact]
    public void Unbekannter_Empfaenger_ergibt_keinen_Vorschlag() =>
        Assert.Equal(Vorschlagsart.Keiner, Zuordnung.Vorschlagen(Buchung(-49m, "Grundumlage", "WKO"), Offen, Kategorien).Art);
}
