using System.Globalization;
using SkiaSharp;

namespace Buchhaltung.Web.Dienste;

/// <summary>
/// Kleiner Satz für A4-PDFs mit SkiaSharp und eingebetteter Schrift Inter (wie DoubleOut, kein Browser am Server).
/// Maße in Punkt; <see cref="Mm"/> rechnet Millimeter um. Neue Seiten entstehen über <see cref="NeueSeite"/>.
/// </summary>
public sealed class PdfSatz : ISatzflaeche, IDisposable
{
    public const float Mm = 72f / 25.4f;
    public const float Breite = 210 * Mm, Hoehe = 297 * Mm, Rand = 20 * Mm;
    public const float Rechts = Breite - Rand, Unten = Hoehe - 22 * Mm;

    public static readonly SKColor Text = SKColor.Parse("#1d1d1f"), Grau = SKColor.Parse("#666666"), Linie = SKColor.Parse("#dddddd");

    /// <summary>Beträge mit Tausenderpunkt (1.234,56) unabhängig von den Systemeinstellungen.</summary>
    public static readonly CultureInfo De = MitPunkt();

    private static CultureInfo MitPunkt()
    {
        var k = (CultureInfo)CultureInfo.GetCultureInfo("de-AT").Clone();
        k.NumberFormat.NumberGroupSeparator = ".";
        k.NumberFormat.NumberDecimalSeparator = ",";
        return k;
    }

    public static string Euro(decimal b) => b.ToString("#,##0.00", De) + " €";
    public static string Zahl(decimal b) => b.ToString("#,##0.##", De);

    private static readonly Lazy<SKTypeface> Normal = new(() => Laden("Inter-Regular.ttf"));
    private static readonly Lazy<SKTypeface> Fett = new(() => Laden("Inter-Bold.ttf"));

    private static SKTypeface Laden(string name)
    {
        using var s = typeof(PdfSatz).Assembly.GetManifestResourceStream(name) ?? throw new InvalidOperationException($"Schrift {name} fehlt.");
        using var ms = new MemoryStream();
        s.CopyTo(ms);
        return SKTypeface.FromData(SKData.CreateCopy(ms.ToArray()));
    }

    private readonly MemoryStream _ziel = new();
    private readonly SKDocument _dokument;
    public SKCanvas Leinwand { get; private set; }
    public int Seite { get; private set; } = 1;

    public PdfSatz(string titel, string autor)
    {
        _dokument = SKDocument.CreatePdf(_ziel, new SKDocumentPdfMetadata { Title = titel, Author = autor, Creator = "Buchhaltung" });
        Leinwand = _dokument.BeginPage(Breite, Hoehe);
    }

    public void NeueSeite()
    {
        _dokument.EndPage();
        Leinwand = _dokument.BeginPage(Breite, Hoehe);
        Seite++;
    }

    public byte[] Fertig()
    {
        _dokument.EndPage();
        _dokument.Close();
        return _ziel.ToArray();
    }

    public static SKFont Schrift(float groesse, bool fett = false) => new(fett ? Fett.Value : Normal.Value, groesse) { Subpixel = true };

    public float Breite_(string text, float groesse, bool fett = false)
    {
        using var f = Schrift(groesse, fett);
        return f.MeasureText(text);
    }

    /// <summary>Schreibt eine Zeile; <paramref name="ausrichtung"/> links, mittig oder rechts an <paramref name="x"/>.</summary>
    public void Schreiben(string text, float x, float y, float groesse, SKColor farbe, bool fett = false, SKTextAlign ausrichtung = SKTextAlign.Left)
    {
        using var f = Schrift(groesse, fett);
        using var p = new SKPaint { Color = farbe, IsAntialias = true };
        Leinwand.DrawText(text, x, y, ausrichtung, f, p);
    }

    /// <summary>Bricht Text auf <paramref name="breite"/> um; liefert die Zeilen.</summary>
    public static List<string> Umbrechen(string text, float breite, float groesse, bool fett = false)
    {
        using var f = Schrift(groesse, fett);
        var zeilen = new List<string>();
        foreach (var absatz in text.Replace("\r", "").Split('\n'))
        {
            var zeile = "";
            foreach (var wort in absatz.Split(' '))
            {
                var probe = zeile.Length == 0 ? wort : zeile + " " + wort;
                if (f.MeasureText(probe) <= breite || zeile.Length == 0) zeile = probe;
                else { zeilen.Add(zeile); zeile = wort; }
            }
            zeilen.Add(zeile);
        }
        return zeilen;
    }

    public void Strich(float x1, float y, float x2, SKColor farbe, float staerke = 0.6f)
    {
        using var p = new SKPaint { Color = farbe, StrokeWidth = staerke, IsAntialias = true, Style = SKPaintStyle.Stroke };
        Leinwand.DrawLine(x1, y, x2, y, p);
    }

    /// <summary>
    /// Firmenlogo in das Feld <paramref name="feld"/> (Höhe fix, Breite bis zum 3-fachen, Seitenverhältnis bleibt).
    /// Ohne Logo: Anfangsbuchstabe der Firma auf der Akzentfarbe.
    /// </summary>
    public void Logo(Buchhaltung.Data.Dienste.Briefkopf kopf, SKColor akzent, SKRect feld)
    {
        if (kopf.Logo is { Length: > 0 } daten && SKImage.FromEncodedData(daten) is { } bild)
        {
            using (bild)
            {
                var hoehe = feld.Height;
                var breite = Math.Min(hoehe * bild.Width / bild.Height, hoehe * 3);
                hoehe = breite * bild.Height / bild.Width;
                var ziel = SKRect.Create(feld.Left, feld.Top + (feld.Height - hoehe) / 2, breite, hoehe);
                Leinwand.DrawImage(bild, ziel, new SKSamplingOptions(SKCubicResampler.Mitchell));
                return;
            }
        }
        Flaeche(feld, akzent, 3 * Mm);
        Schreiben(Anfangszeichen(kopf.Firma.Name), feld.MidX, feld.Top + feld.Height * 0.7f, feld.Height * 0.47f, SKColors.White, true, SKTextAlign.Center);
    }

    /// <summary>Anfangsbuchstabe der Firma für das Ersatz-Logo.</summary>
    public static string Anfangszeichen(string? firma) => string.IsNullOrWhiteSpace(firma) ? "B" : firma.Trim()[..1].ToUpperInvariant();

    public void Flaeche(SKRect r, SKColor farbe, float radius = 0)
    {
        using var p = new SKPaint { Color = farbe, IsAntialias = true };
        Leinwand.DrawRoundRect(r, radius, radius, p);
    }

    public void Dispose()
    {
        _dokument.Dispose();
        _ziel.Dispose();
    }
}
