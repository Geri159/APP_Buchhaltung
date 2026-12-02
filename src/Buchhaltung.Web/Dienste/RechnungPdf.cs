using Buchhaltung.Data.Dienste;
using Buchhaltung.Engine.Rechnungen;
using SkiaSharp;
using static Buchhaltung.Web.Dienste.PdfSatz;

namespace Buchhaltung.Web.Dienste;

/// <summary>
/// Rechnung, Stornorechnung und Gutschrift als PDF, Aufbau wie die Vorschau im Mockup „Rechnungen“: Kopf mit Logo-Feld und Firma,
/// Empfänger, Titel mit Nummer/Datum/Leistungszeitraum, Positionen, Summe, Steuerhinweis, Zahlungsangabe, Fußzeile mit Bankverbindung.
/// </summary>
public sealed class RechnungPdf : IRechnungsPdf
{
    public byte[] Erzeugen(Rechnungsinhalt r, Firmenangaben firma, string farbschema)
    {
        var akzent = SKColor.Parse(Farbschemata.Fuer(farbschema).Akzent);
        var titel = Rechnungstexte.Titel(r.Art);
        using var satz = new PdfSatz($"{titel} {r.Nummer ?? "Entwurf"}", firma.Name);

        void Kopf()
        {
            // Logo-Feld: Anfangsbuchstabe in der Akzentfarbe (eigenes Logo folgt mit der Einstellungsseite).
            satz.Flaeche(new SKRect(Rand, 18 * Mm, Rand + 15 * Mm, 33 * Mm), akzent, 3 * Mm);
            var zeichen = string.IsNullOrWhiteSpace(firma.Name) ? "B" : firma.Name.Trim()[..1].ToUpperInvariant();
            satz.Schreiben(zeichen, Rand + 7.5f * Mm, 28.6f * Mm, 20, SKColors.White, true, SKTextAlign.Center);
            var y = 21 * Mm;
            foreach (var z in new[] { Zusammen(" · ", firma.Name, firma.Beschreibung), firma.Anschrift, Zusammen(" · ", firma.Email, firma.Telefon) }
                         .Where(t => !string.IsNullOrWhiteSpace(t)))
            {
                satz.Schreiben(z!, Rechts, y, 9, Grau, ausrichtung: SKTextAlign.Right);
                y += 4.6f * Mm;
            }
        }

        Kopf();
        // Empfänger
        var ey = 50 * Mm;
        foreach (var z in new[] { r.Empfaenger.Name, r.Empfaenger.Strasse, Zusammen(" ", r.Empfaenger.Plz, r.Empfaenger.Ort),
                     r.Empfaenger.Land != "AT" ? r.Empfaenger.Land : null, r.Empfaenger.Uid is { } u ? $"UID {u}" : null }
                     .Where(t => !string.IsNullOrWhiteSpace(t)))
        {
            satz.Schreiben(z!, Rand, ey, 10, Text);
            ey += 4.8f * Mm;
        }

        // Titel und Eckdaten
        var ty = 88 * Mm;
        satz.Schreiben(titel, Rand, ty, 20, akzent, true);
        var meta = new[]
        {
            $"Nr. {r.Nummer ?? "(Entwurf)"}",
            $"Datum {r.Rechnungsdatum:dd.MM.yyyy}",
            r.LeistungVon == r.LeistungBis ? $"Leistung {r.LeistungVon:dd.MM.yyyy}" : $"Leistung {r.LeistungVon:dd.MM.} – {r.LeistungBis:dd.MM.yyyy}",
        };
        var my = ty - 10 * Mm;
        foreach (var m in meta) { satz.Schreiben(m, Rechts, my, 9.5f, Grau, ausrichtung: SKTextAlign.Right); my += 4.6f * Mm; }

        // Positionen
        float xMenge = Rechts - 62 * Mm, xPreis = Rechts - 28 * Mm, textBreite = xMenge - Rand - 20 * Mm;
        var y2 = ty + 12 * Mm;
        void Tabellenkopf()
        {
            satz.Schreiben("LEISTUNG", Rand, y2, 7.5f, Grau, true);
            satz.Schreiben("MENGE", xMenge, y2, 7.5f, Grau, true, SKTextAlign.Right);
            satz.Schreiben("PREIS", xPreis, y2, 7.5f, Grau, true, SKTextAlign.Right);
            satz.Schreiben("BETRAG", Rechts, y2, 7.5f, Grau, true, SKTextAlign.Right);
            y2 += 2.5f * Mm;
            satz.Strich(Rand, y2, Rechts, Linie);
            y2 += 5.5f * Mm;
        }
        Tabellenkopf();
        foreach (var p in r.Positionen)
        {
            var zeilen = Umbrechen(p.Text, textBreite, 10);
            var hoehe = zeilen.Count * 4.6f * Mm + 3 * Mm;
            if (y2 + hoehe > Unten - 40 * Mm)
            {
                satz.NeueSeite();
                y2 = 25 * Mm;
                Tabellenkopf();
            }
            for (var i = 0; i < zeilen.Count; i++) satz.Schreiben(zeilen[i], Rand, y2 + i * 4.6f * Mm, 10, Text);
            satz.Schreiben($"{Zahl(p.Menge)} {Kurz(p.Einheit)}".Trim(), xMenge, y2, 10, Text, ausrichtung: SKTextAlign.Right);
            satz.Schreiben(Euro(p.Einzelpreis), xPreis, y2, 10, Text, ausrichtung: SKTextAlign.Right);
            satz.Schreiben(Euro(p.Summe), Rechts, y2, 10, Text, ausrichtung: SKTextAlign.Right);
            y2 += hoehe - 3 * Mm;
            satz.Strich(Rand, y2, Rechts, SKColor.Parse("#eeeeee"));
            y2 += 5.5f * Mm;
        }
        satz.Strich(Rand, y2 - 3 * Mm, Rechts, Text, 1.2f);
        y2 += 2 * Mm;
        satz.Schreiben("Gesamt", Rand, y2, 11, Text, true);
        satz.Schreiben(Euro(r.Summe), Rechts, y2, 11, Text, true, SKTextAlign.Right);

        // Hinweise
        y2 += 12 * Mm;
        var hinweise = new List<string> { Rechnungstexte.Hinweis(r.Steuerfall) };
        if (r.Art == Rechnungsart.Rechnung)
            hinweise.Add($"Zahlbar bis {r.Faellig:dd.MM.yyyy}{(string.IsNullOrWhiteSpace(firma.Iban) ? "." : " auf das unten angeführte Konto.")}" +
                         (r.Nummer is { } n ? $" Bitte als Zahlungsreferenz {n} angeben." : ""));
        if (!string.IsNullOrWhiteSpace(r.Schlusstext)) hinweise.Add(r.Schlusstext!);
        foreach (var z in hinweise.SelectMany(h => Umbrechen(h, Rechts - Rand, 9.5f)))
        {
            satz.Schreiben(z, Rand, y2, 9.5f, Grau);
            y2 += 4.6f * Mm;
        }

        Fusszeile(satz, firma);
        return satz.Fertig();
    }

    internal static void Fusszeile(PdfSatz satz, Firmenangaben firma)
    {
        var y = Hoehe - 14 * Mm;
        satz.Strich(Rand, y - 5 * Mm, Rechts, Linie);
        var links = Zusammen(" · ", firma.Iban is { Length: > 0 } i ? $"IBAN {i}" : null, firma.Bic is { Length: > 0 } b ? $"BIC {b}" : null,
            firma.Uid is { Length: > 0 } u ? $"UID {u}" : null);
        satz.Schreiben(links ?? "", Rand, y, 8, Grau);
        satz.Schreiben($"Seite {satz.Seite}", Rechts, y, 8, Grau, ausrichtung: SKTextAlign.Right);
    }

    private static string Kurz(string einheit) => einheit switch
    {
        "Stunden" => "h",
        "Stück" => "Stk.",
        "Pauschale" => "",
        _ => einheit,
    };

    internal static string? Zusammen(string trenner, params string?[] teile)
    {
        var t = teile.Where(x => !string.IsNullOrWhiteSpace(x)).ToArray();
        return t.Length == 0 ? null : string.Join(trenner, t);
    }
}
