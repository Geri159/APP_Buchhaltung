using System.Text.Json;
using Buchhaltung.Web.Dienste;
using SkiaSharp;

namespace Buchhaltung.Tests.Web;

public sealed class AppSymbolTests
{
    private static SKBitmap Lesen(byte[] png)
    {
        using var codec = SKCodec.Create(new MemoryStream(png));
        Assert.Equal(SKEncodedImageFormat.Png, codec.EncodedFormat);
        return SKBitmap.Decode(png);
    }

    [Theory]
    [InlineData(180)]
    [InlineData(192)]
    [InlineData(512)]
    public void Symbol_ohne_Logo_ist_quadratisch_in_der_Akzentfarbe(int groesse)
    {
        using var bild = Lesen(AppSymbol.Png(groesse, null, "petrol"));
        Assert.Equal(groesse, bild.Width);
        Assert.Equal(groesse, bild.Height);
        Assert.Equal(SKColor.Parse("#0e8587"), bild.GetPixel(2, 2));
        // Das „B“ in der Mitte ist weiß.
        Assert.Contains(Enumerable.Range(0, groesse).Select(x => bild.GetPixel(x, groesse / 2)), p => p == SKColors.White);
    }

    [Fact]
    public void Symbol_mit_Logo_hat_weisse_Flaeche_und_Logo_im_sicheren_Bereich()
    {
        using var quelle = new SKBitmap(400, 200);
        quelle.Erase(SKColors.OrangeRed);
        using var kodiert = quelle.Encode(SKEncodedImageFormat.Png, 100);
        using var bild = Lesen(AppSymbol.Png(512, Logobild.Aufbereiten(kodiert.ToArray()), "rot"));
        Assert.Equal(SKColors.White, bild.GetPixel(5, 5));
        Assert.Equal(SKColors.OrangeRed, bild.GetPixel(256, 256));
        // Breite 56 % von 512 ≈ 287 px: knapp außerhalb davon wieder weiß.
        Assert.Equal(SKColors.White, bild.GetPixel(256 - 150, 256));
        Assert.Equal(SKColors.OrangeRed, bild.GetPixel(256 - 140, 256));
        // Kein Pixel durchsichtig (iOS würde Transparentes schwarz zeigen).
        Assert.Equal(255, bild.GetPixel(0, 511).Alpha);
    }

    [Fact]
    public void Andere_Groessen_sind_nicht_erlaubt()
    {
        Assert.False(AppSymbol.GroesseErlaubt(4096));
        Assert.Throws<ArgumentOutOfRangeException>(() => AppSymbol.Png(64, null, null));
    }

    [Fact]
    public void Manifest_ist_installierbar_und_traegt_die_Version_an_den_Symbolen()
    {
        using var json = JsonDocument.Parse(AppSymbol.Manifest("Muster IT", "abc123"));
        var m = json.RootElement;
        Assert.Equal("Buchhaltung Muster IT", m.GetProperty("name").GetString());
        Assert.Equal("Buchhaltung", m.GetProperty("short_name").GetString());
        Assert.Equal("standalone", m.GetProperty("display").GetString());
        Assert.Equal("/", m.GetProperty("start_url").GetString());
        Assert.Equal("de-AT", m.GetProperty("lang").GetString());
        var symbole = m.GetProperty("icons").EnumerateArray().ToList();
        Assert.Equal(["192x192", "512x512"], symbole.Select(s => s.GetProperty("sizes").GetString()));
        Assert.All(symbole, s => Assert.EndsWith("?v=abc123", s.GetProperty("src").GetString()));
    }

    [Fact]
    public void Manifest_ohne_Firmenname_heisst_Buchhaltung()
    {
        using var json = JsonDocument.Parse(AppSymbol.Manifest("  ", "ohne"));
        Assert.Equal("Buchhaltung", json.RootElement.GetProperty("name").GetString());
    }
}
