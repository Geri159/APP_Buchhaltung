using SkiaSharp;

namespace Buchhaltung.Web.Dienste;

/// <summary>
/// Bereitet ein hochgeladenes Logo auf: nur PNG oder JPG, höchstens 2 MB, wird am Server neu gezeichnet (höchstens 600 px, PNG,
/// ohne Metadaten). So landet nie eine fremde Datei unverändert in PDFs oder im Browser.
/// </summary>
public static class Logobild
{
    public const long HoechstGroesse = 2 * 1024 * 1024;
    public const int HoechstKante = 600;

    public static byte[] Aufbereiten(byte[] roh)
    {
        if (roh.Length == 0) throw new InvalidOperationException("Die Datei ist leer.");
        if (roh.Length > HoechstGroesse) throw new InvalidOperationException("Das Logo darf höchstens 2 MB groß sein.");
        using var codec = SKCodec.Create(new MemoryStream(roh));
        if (codec is null || codec.EncodedFormat is not (SKEncodedImageFormat.Png or SKEncodedImageFormat.Jpeg))
            throw new InvalidOperationException("Bitte ein Bild als PNG oder JPG wählen. Ein SVG-Logo vorher als PNG speichern.");
        using var bild = SKBitmap.Decode(codec) ?? throw new InvalidOperationException("Das Bild lässt sich nicht lesen.");
        var faktor = Math.Min(1f, (float)HoechstKante / Math.Max(bild.Width, bild.Height));
        var breite = Math.Max(1, (int)Math.Round(bild.Width * faktor));
        var hoehe = Math.Max(1, (int)Math.Round(bild.Height * faktor));
        using var ziel = new SKBitmap(new SKImageInfo(breite, hoehe, SKColorType.Rgba8888, SKAlphaType.Premul));
        using (var leinwand = new SKCanvas(ziel))
        {
            leinwand.Clear(SKColors.Transparent);
            using var quelle = SKImage.FromBitmap(bild);
            leinwand.DrawImage(quelle, new SKRect(0, 0, breite, hoehe), new SKSamplingOptions(SKCubicResampler.Mitchell));
        }
        using var daten = ziel.Encode(SKEncodedImageFormat.Png, 100);
        return daten.ToArray();
    }
}
