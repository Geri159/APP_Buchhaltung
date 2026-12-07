using System.Text.Json;
using System.Text.Json.Nodes;
using SkiaSharp;

namespace Buchhaltung.Web.Dienste;

/// <summary>
/// Installierbare App (PWA): Web-App-Manifest und App-Symbole. Aufbau des Symbols: oben das Firmenzeichen, darunter eine Banderole
/// in der Akzentfarbe mit dem Namen der App (<see cref="Banderole"/>, z. B. „BUCHHALTUNG“). So bleiben spätere Firmen-Apps am
/// gleichen Zeichen erkennbar und doch unterscheidbar; je App ändert sich nur der Text (Einstellung App__Banderole).
/// Zeichen: das Logo für dunklen Hintergrund (Einstellungen) auf dunkler Fläche; sonst das normale Logo auf weißer Fläche;
/// ohne Logo ein „B“ in der Akzentfarbe. Alles liegt im sicheren Bereich, den Android rund oder eckig zuschneidet.
/// </summary>
public static class AppSymbol
{
    /// <summary>Erlaubte Kantenlängen in Pixel: 180 (iPhone/iPad), 192 und 512 (Android, Windows, Chrome/Edge).</summary>
    public static readonly IReadOnlyList<int> Groessen = [180, 192, 512];

    /// <summary>Farbe der Titelleiste und des Startbildschirms, gleich wie der Kopf der App (app.css, .kopf).</summary>
    public const string Hintergrund = "#0e0e0e";

    /// <summary>Text der Banderole, wenn App__Banderole nicht gesetzt ist.</summary>
    public const string Banderole = "Buchhaltung";

    // Maße als Anteil der Kante. Android schneidet „maskable“-Symbole bis auf einen Kreis mit 80 % Durchmesser zu
    // (Radius 0,40 um die Mitte). Zeichen: Quadrat 0,38 mit Mitte bei 0,39 (Ecken bis Abstand ≈ 0,39). Banderole: ganze Breite,
    // 0,62 bis 0,78; der Text bleibt 0,56 breit, damit er auch im Kreis ganz sichtbar ist.
    internal const float ZeichenKante = 0.38f, ZeichenMitte = 0.39f;
    internal const float BandOben = 0.62f, BandUnten = 0.78f, TextBreite = 0.56f, TextHoehe = 0.075f;

    public static bool GroesseErlaubt(int groesse) => Groessen.Contains(groesse);

    /// <summary>Quadratisches PNG ohne Transparenz (iOS füllt Transparentes sonst schwarz).</summary>
    public static byte[] Png(int groesse, byte[]? logo, string? schema, byte[]? logoDunkel = null, string? banderole = null)
    {
        if (!GroesseErlaubt(groesse)) throw new ArgumentOutOfRangeException(nameof(groesse));
        var akzent = SKColor.Parse(Farbschemata.Fuer(schema).Akzent);
        var s = (float)groesse;
        using var ziel = new SKBitmap(new SKImageInfo(groesse, groesse, SKColorType.Rgba8888, SKAlphaType.Premul));
        using (var leinwand = new SKCanvas(ziel))
        {
            var zeichen = SKRect.Create((s - s * ZeichenKante) / 2, s * ZeichenMitte - s * ZeichenKante / 2, s * ZeichenKante, s * ZeichenKante);
            if (Bild(logoDunkel) is { } dunkel)
            {
                using (dunkel)
                {
                    leinwand.Clear(SKColor.Parse(Hintergrund));
                    Einpassen(leinwand, dunkel, zeichen);
                }
            }
            else if (Bild(logo) is { } hell)
            {
                using (hell)
                {
                    leinwand.Clear(SKColors.White);
                    Einpassen(leinwand, hell, zeichen);
                }
            }
            else
            {
                leinwand.Clear(SKColor.Parse(Hintergrund));
                using var flaeche = new SKPaint { Color = akzent, IsAntialias = true };
                leinwand.DrawRoundRect(zeichen, s * 0.06f, s * 0.06f, flaeche);
                Text(leinwand, "B", zeichen.MidX, zeichen.MidY, s * 0.2f, float.MaxValue);
            }

            using var band = new SKPaint { Color = akzent, IsAntialias = true };
            leinwand.DrawRect(new SKRect(0, s * BandOben, s, s * BandUnten), band);
            var text = (string.IsNullOrWhiteSpace(banderole) ? Banderole : banderole.Trim()).ToUpperInvariant();
            Text(leinwand, text, s / 2, s * (BandOben + BandUnten) / 2, s * TextHoehe, s * TextBreite);
        }
        using var daten = ziel.Encode(SKEncodedImageFormat.Png, 100);
        return daten.ToArray();
    }

    private static SKImage? Bild(byte[]? daten) => daten is { Length: > 0 } ? SKImage.FromEncodedData(daten) : null;

    private static void Einpassen(SKCanvas leinwand, SKImage bild, SKRect feld)
    {
        var faktor = Math.Min(feld.Width / bild.Width, feld.Height / bild.Height);
        var (b, h) = (bild.Width * faktor, bild.Height * faktor);
        leinwand.DrawImage(bild, SKRect.Create(feld.MidX - b / 2, feld.MidY - h / 2, b, h), new SKSamplingOptions(SKCubicResampler.Mitchell));
    }

    /// <summary>Weiße, fette Schrift mittig; Höhe der Großbuchstaben <paramref name="hoehe"/>, bei zu langem Text kleiner.</summary>
    private static void Text(SKCanvas leinwand, string text, float x, float y, float hoehe, float hoechstBreite)
    {
        using var farbe = new SKPaint { Color = SKColors.White, IsAntialias = true };
        // Inter: Großbuchstaben sind etwa 0,73 der Schriftgröße hoch.
        using var schrift = PdfSatz.Schrift(hoehe / 0.73f, fett: true);
        var breite = schrift.MeasureText(text, out var masse, farbe);
        if (breite > hoechstBreite)
        {
            schrift.Size *= hoechstBreite / breite;
            schrift.MeasureText(text, out masse, farbe);
        }
        leinwand.DrawText(text, x - masse.MidX, y - masse.MidY, SKTextAlign.Left, schrift, farbe);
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
