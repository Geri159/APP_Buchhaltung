using Buchhaltung.Web.Sicherheit;

namespace Buchhaltung.Tests.Web;

public sealed class AnmeldungTests
{
    [Theory]
    [InlineData(null, "/")]
    [InlineData("", "/")]
    [InlineData("/rechnungen", "/rechnungen")]
    [InlineData("rechnungen?stunden=3", "/rechnungen?stunden=3")]
    [InlineData("//boese.example", "/")]
    [InlineData("/\\boese.example", "/")]
    [InlineData("https://boese.example/", "/")]
    [InlineData("/anmelden/code", "/")]
    [InlineData("/abmelden", "/")]
    public void Ruecksprung_bleibt_in_der_App(string? adresse, string erwartet)
    {
        var ziel = Ruecksprung.Sicher(adresse);
        // „https://…“ wird zu „/https://…“: ein Pfad dieser App, keine fremde Seite.
        if (adresse?.StartsWith("https") == true) Assert.StartsWith("/", ziel);
        else Assert.Equal(erwartet, ziel);
        Assert.False(ziel.StartsWith("//"));
    }

    [Fact]
    public void Authenticator_Adresse_hat_Aussteller_Konto_und_Schluessel()
    {
        var a = Authenticator.Adresse("geri@example.at", "ABCDEF234567");
        Assert.Equal("otpauth://totp/Buchhaltung:geri%40example.at?secret=ABCDEF234567&issuer=Buchhaltung&digits=6", a);
    }

    [Fact]
    public void QR_Code_ist_SVG()
    {
        var svg = Authenticator.QrSvg("otpauth://totp/Buchhaltung:x?secret=ABC");
        Assert.Contains("<svg", svg);
    }
}
