using Buchhaltung.Engine.Post;
using Buchhaltung.Engine.Rechnungen;

namespace Buchhaltung.Tests.Engine;

public sealed class RechnungsmailTests
{
    private static Rechnungsinhalt Inhalt(Rechnungsart art = Rechnungsart.Rechnung) => new(art, "RE-2027-0007", new DateOnly(2027, 9, 15),
        new DateOnly(2027, 9, 1), new DateOnly(2027, 9, 15), 14, new Rechnungsempfaenger("Huber Steuerberatung", null, null, null),
        [new Rechnungsposition("Wartung", 10, "Stunden", 125m)]);

    [Fact]
    public void Vorlage_wird_mit_den_Werten_der_Rechnung_gefuellt()
    {
        var m = Rechnungsmail.Fuellen(Rechnungsmail.Vorschlag, Inhalt(), "Gerold Mader IT");
        Assert.Equal("Rechnung RE-2027-0007 – Gerold Mader IT", m.Betreff);
        Assert.Contains("unsere Rechnung RE-2027-0007 vom 15.09.2027 über 1.250,00 €.", m.Text);
        Assert.Contains("bis 29.09.2027", m.Text);
        Assert.EndsWith("Gerold Mader IT", m.Text);
    }

    [Fact]
    public void Bei_Storno_faellt_die_Zeile_mit_dem_Zahlungsziel_weg()
    {
        var m = Rechnungsmail.Fuellen(Rechnungsmail.Vorschlag, Inhalt(Rechnungsart.Storno), "Firma");
        Assert.StartsWith("Stornorechnung RE-2027-0007", m.Betreff);
        Assert.DoesNotContain("überweisen", m.Text);
        Assert.Contains("unsere Stornorechnung", m.Text);
    }

    [Fact]
    public void Eigene_Vorlage_mit_Kunde_und_Zeilenumbruch_im_Betreff()
    {
        var m = Rechnungsmail.Fuellen(new Mailvorlage("Ihre {Art}\n{Nummer}", "Hallo {Kunde}!\r\nBetrag {Betrag}"), Inhalt(), "F");
        Assert.Equal("Ihre Rechnung RE-2027-0007", m.Betreff);
        Assert.Equal("Hallo Huber Steuerberatung!\nBetrag 1.250,00", m.Text);
    }

    [Theory]
    [InlineData("office@huber.at", true)]
    [InlineData(" buchhaltung@double-out.at ", true)]
    [InlineData("", false)]
    [InlineData("huber.at", false)]
    [InlineData("a@b", false)]
    [InlineData("a@huber.at, b@huber.at", false)]
    [InlineData("a@huber.at;b@huber.at", false)]
    [InlineData("Huber <a@huber.at>", false)]
    public void Adresse_wird_geprueft(string adresse, bool gueltig) => Assert.Equal(gueltig, Rechnungsmail.AdresseGueltig(adresse));
}
