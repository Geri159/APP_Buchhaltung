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

    private static byte[] Logo(SKColor farbe, int b = 400, int h = 200)
    {
        using var quelle = new SKBitmap(b, h);
        quelle.Erase(farbe);
        using var kodiert = quelle.Encode(SKEncodedImageFormat.Png, 100);
        return Logobild.Aufbereiten(kodiert.ToArray());
    }

    private static bool HatWeiss(SKBitmap bild, int y, int von, int bis) =>
        Enumerable.Range(von, bis - von).Any(x => bild.GetPixel(x, y) == SKColors.White);

    [Theory]
    [InlineData(180)]
    [InlineData(192)]
    [InlineData(512)]
    public void Symbol_ohne_Logo_hat_B_und_Banderole_in_der_Akzentfarbe(int groesse)
    {
        using var bild = Lesen(AppSymbol.Png(groesse, null, "petrol"));
        Assert.Equal(groesse, bild.Width);
        Assert.Equal(groesse, bild.Height);
        var petrol = SKColor.Parse("#0e8587");
        Assert.Equal(SKColor.Parse(AppSymbol.Hintergrund), bild.GetPixel(2, 2));
        // Fläche mit dem „B“ in der oberen Hälfte, Banderole quer über die ganze Breite.
        Assert.Equal(petrol, bild.GetPixel(groesse / 2 - (int)(groesse * 0.17f), (int)(groesse * 0.39f)));
        var bandY = (int)(groesse * 0.64f);
        Assert.Equal(petrol, bild.GetPixel(0, bandY));
        Assert.Equal(petrol, bild.GetPixel(groesse - 1, bandY));
        // Schrift der Banderole weiß, in der Mitte der Zeile.
        Assert.True(HatWeiss(bild, (int)(groesse * 0.70f), 0, groesse));
    }

    [Fact]
    public void Symbol_mit_dunklem_Logo_hat_dunkle_Flaeche_und_Logo_oben()
    {
        using var bild = Lesen(AppSymbol.Png(512, Logo(SKColors.White), "rot", Logo(SKColors.Turquoise, 300, 300)));
        Assert.Equal(SKColor.Parse(AppSymbol.Hintergrund), bild.GetPixel(5, 5));
        Assert.Equal(SKColors.Turquoise, bild.GetPixel(256, 200));
        Assert.Equal(SKColor.Parse("#c8102e"), bild.GetPixel(3, 360));
        Assert.Equal(255, bild.GetPixel(0, 511).Alpha);
    }

    [Fact]
    public void Symbol_mit_normalem_Logo_hat_weisse_Flaeche_und_Logo_im_sicheren_Bereich()
    {
        using var bild = Lesen(AppSymbol.Png(512, Logo(SKColors.OrangeRed), "rot"));
        Assert.Equal(SKColors.White, bild.GetPixel(5, 5));
        Assert.Equal(SKColors.OrangeRed, bild.GetPixel(256, 200));
        // Logo 0,38 der Kante breit (≈ 195 px), mittig: knapp außerhalb wieder weiß.
        Assert.Equal(SKColors.White, bild.GetPixel(256 - 105, 200));
        Assert.Equal(SKColors.OrangeRed, bild.GetPixel(256 - 90, 200));
        Assert.Equal(255, bild.GetPixel(0, 511).Alpha);
    }

    [Fact]
    public void Langer_Text_der_Banderole_bleibt_im_runden_Zuschnitt()
    {
        using var bild = Lesen(AppSymbol.Png(512, null, "blau", banderole: "Zeiterfassung und Kundenverwaltung"));
        var y = (int)(512 * 0.70f);
        // Android schneidet bis auf einen Kreis mit 80 % Durchmesser zu; dort ist die Banderole etwa 0,57 der Kante breit.
        var rand = (int)(512 * (1 - 0.57f) / 2);
        Assert.False(HatWeiss(bild, y, 0, rand));
        Assert.False(HatWeiss(bild, y, 512 - rand, 512));
        Assert.True(HatWeiss(bild, y, rand, 512 - rand));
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
