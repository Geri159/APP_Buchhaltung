using System.Text.Json;
using System.Text.Json.Nodes;
using SkiaSharp;

namespace Buchhaltung.Web.Dienste;

/// <summary>
/// Installierbare App (PWA): Web-App-Manifest und App-Symbole. Die Symbole entstehen aus dem Firmenlogo der Einstellungen
/// (weiße Fläche, Logo mittig im sicheren Bereich, damit Android es rund oder eckig zuschneiden darf), ohne Logo ein „B“ auf der
/// Akzentfarbe des Farbschemas wie im Kopf der App.
/// </summary>
public static class AppSymbol
{
    /// <summary>Erlaubte Kantenlängen in Pixel: 180 (iPhone/iPad), 192 und 512 (Android, Windows, Chrome/Edge).</summary>
    public static readonly IReadOnlyList<int> Groessen = [180, 192, 512];

    /// <summary>Farbe der Titelleiste und des Startbildschirms, gleich wie der Kopf der App (app.css, .kopf).</summary>
    public const string Hintergrund = "#0e0e0e";

    /// <summary>
    /// Anteil der Kante, den das Logo höchstens einnimmt. Android schneidet „maskable“-Symbole bis auf einen Kreis mit 80 %
    /// Durchmesser zu; ein Rechteck bis 56 % Kante passt sicher hinein (Diagonale ≈ 79 %).
    /// </summary>
    public const float LogoAnteil = 0.56f;

    public static bool GroesseErlaubt(int groesse) => Groessen.Contains(groesse);

    /// <summary>Quadratisches PNG ohne Transparenz (iOS füllt Transparentes sonst schwarz).</summary>
    public static byte[] Png(int groesse, byte[]? logo, string? schema)
    {
        if (!GroesseErlaubt(groesse)) throw new ArgumentOutOfRangeException(nameof(groesse));
        using var ziel = new SKBitmap(new SKImageInfo(groesse, groesse, SKColorType.Rgba8888, SKAlphaType.Premul));
        using (var leinwand = new SKCanvas(ziel))
        {
            if (logo is { Length: > 0 } && SKImage.FromEncodedData(logo) is { } bild)
            {
                using (bild)
                {
                    leinwand.Clear(SKColors.White);
                    var feld = groesse * LogoAnteil;
                    var faktor = Math.Min(feld / bild.Width, feld / bild.Height);
                    var (b, h) = (bild.Width * faktor, bild.Height * faktor);
                    leinwand.DrawImage(bild, SKRect.Create((groesse - b) / 2, (groesse - h) / 2, b, h),
                        new SKSamplingOptions(SKCubicResampler.Mitchell));
                }
            }
            else
            {
                leinwand.Clear(SKColor.Parse(Farbschemata.Fuer(schema).Akzent));
                using var schrift = PdfSatz.Schrift(groesse * 0.5f, fett: true);
                using var farbe = new SKPaint { Color = SKColors.White, IsAntialias = true };
                schrift.MeasureText("B", out var masse, farbe);
                leinwand.DrawText("B", groesse / 2f - masse.MidX, groesse / 2f - masse.MidY, SKTextAlign.Left, schrift, farbe);
            }
        }
        using var daten = ziel.Encode(SKEncodedImageFormat.Png, 100);
        return daten.ToArray();
    }

    /// <summary>
    /// Web-App-Manifest. <paramref name="version"/> hängt an den Symbol-Adressen, damit ein neues Logo oder Farbschema
    /// beim nächsten Abgleich des Browsers ankommt.
    /// </summary>
    public static string Manifest(string? firma, string version)
    {
        var name = string.IsNullOrWhiteSpace(firma) ? "Buchhaltung" : $"Buchhaltung {firma.Trim()}";
        var symbole = new JsonArray();
        foreach (var g in Groessen.Where(g => g != 180))
            symbole.Add(new JsonObject
            {
                ["src"] = $"/app/symbol-{g}.png?v={version}",
                ["sizes"] = $"{g}x{g}",
                ["type"] = "image/png",
                ["purpose"] = "any maskable",
            });
        var manifest = new JsonObject
        {
            ["id"] = "/",
            ["name"] = name,
            ["short_name"] = "Buchhaltung",
            ["description"] = "Einnahmen-Ausgaben-Rechnung",
            ["lang"] = "de-AT",
            ["dir"] = "ltr",
            ["start_url"] = "/",
            ["scope"] = "/",
            ["display"] = "standalone",
            ["background_color"] = Hintergrund,
            ["theme_color"] = Hintergrund,
            ["icons"] = symbole,
        };
        return manifest.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
    }
}
