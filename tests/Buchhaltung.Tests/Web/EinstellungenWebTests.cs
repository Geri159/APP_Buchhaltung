using Buchhaltung.Data.Dienste;
using Buchhaltung.Web.Dienste;
using SkiaSharp;

namespace Buchhaltung.Tests.Web;

public sealed class EinstellungenWebTests
{
    private static byte[] Bild(int b, int h, SKEncodedImageFormat format)
    {
        using var bmp = new SKBitmap(b, h);
        bmp.Erase(SKColors.OrangeRed);
        using var d = bmp.Encode(format, 90);
        return d.ToArray();
    }

    [Fact]
    public void Logo_wird_verkleinert_und_als_PNG_neu_gezeichnet()
    {
        var png = Logobild.Aufbereiten(Bild(1600, 800, SKEncodedImageFormat.Jpeg));
        using var codec = SKCodec.Create(new MemoryStream(png));
        Assert.Equal(SKEncodedImageFormat.Png, codec.EncodedFormat);
        Assert.Equal(600, codec.Info.Width);
        Assert.Equal(300, codec.Info.Height);
    }

    [Fact]
    public void Rechnung_PDF_mit_und_ohne_Logo()
    {
        var inhalt = new Buchhaltung.Engine.Rechnungen.Rechnungsinhalt(Buchhaltung.Engine.Rechnungen.Rechnungsart.Rechnung, "RE-2027-0001",
            new DateOnly(2027, 9, 15), new DateOnly(2027, 9, 1), new DateOnly(2027, 9, 15), 14,
            new Buchhaltung.Engine.Rechnungen.Rechnungsempfaenger("Huber", "Hauptplatz 5", "6060", "Hall"),
            [new Buchhaltung.Engine.Rechnungen.Rechnungsposition("Betreuung", 2, "Std.", 80m)]);
        var firma = new Buchhaltung.Engine.Rechnungen.Firmenangaben("Muster IT");
        var logo = Logobild.Aufbereiten(Bild(400, 200, SKEncodedImageFormat.Png));
        var mit = new RechnungPdf().Erzeugen(inhalt, new Briefkopf(firma, "petrol", logo));
        var ohne = new RechnungPdf().Erzeugen(inhalt, new Briefkopf(firma, "petrol", null));
        Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString(mit, 0, 4));
        Assert.True(mit.Length > ohne.Length);
    }

    [Fact]
    public void Kein_Bild_wird_abgelehnt() =>
        Assert.Throws<InvalidOperationException>(() => Logobild.Aufbereiten("<svg xmlns='http://www.w3.org/2000/svg'/>"u8.ToArray()));

    [Theory]
    [InlineData(DoubleOutArt.Https, "https://service.double-out.at", true)]
    [InlineData(DoubleOutArt.Https, "http://service.double-out.at", false)]
    [InlineData(DoubleOutArt.GleicherServer, "http://127.0.0.1:5100", true)]
    [InlineData(DoubleOutArt.GleicherServer, "http://10.0.0.5:5100", false)]
    [InlineData(DoubleOutArt.Https, "https://geri:pw@service.double-out.at", false)]
    [InlineData(DoubleOutArt.InternesNetz, "http://192.168.100.10:5100", true)]
    [InlineData(DoubleOutArt.InternesNetz, "http://10.0.0.5:5100", true)]
    [InlineData(DoubleOutArt.InternesNetz, "http://172.32.0.1", false)]
    [InlineData(DoubleOutArt.InternesNetz, "http://service.double-out.at", false)]
    [InlineData(DoubleOutArt.Keine, null, true)]
    public void DoubleOut_Adresse_passt_zur_Art(DoubleOutArt art, string? adresse, bool ok) =>
        Assert.Equal(ok, DoubleOutAnbindung.AdresseFehler(art, adresse) is null);
}
