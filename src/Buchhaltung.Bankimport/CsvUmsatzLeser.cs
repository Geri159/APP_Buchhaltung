using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Buchhaltung.Bankimport;

/// <summary>
/// Ausweichlösung, wenn eine Bank kein CAMT.053 anbietet: liest einen CSV-Umsatzexport. Trennzeichen (; , Tab) und Spalten werden aus der
/// Überschrift erkannt (deutsche und englische Namen der gängigen Banken), Beträge in „1.234,56“ oder „1234.56“, Datum „dd.MM.yyyy“ oder ISO.
/// Ein CSV hat keine Salden und meist keine Bankreferenz: Der Schlüssel ist eine Prüfsumme wie beim CAMT ohne Referenz.
/// </summary>
public static class CsvUmsatzLeser
{
    private static readonly string[] DatumSpalten = ["buchungsdatum", "buchungstag", "datum", "bookingdate", "date", "buchung"];
    private static readonly string[] ValutaSpalten = ["valutadatum", "valuta", "wertstellung", "valuedate"];
    private static readonly string[] BetragSpalten = ["betrag", "amount", "umsatz", "betrageur", "betragineur"];
    private static readonly string[] SollSpalten = ["soll", "belastung", "ausgang", "debit"];
    private static readonly string[] HabenSpalten = ["haben", "gutschrift", "eingang", "credit"];
    private static readonly string[] WaehrungSpalten = ["währung", "waehrung", "currency", "whrg"];
    private static readonly string[] PartnerSpalten = ["partnername", "partner", "name", "empfänger", "auftraggeberempfänger", "zahlungsempfänger", "auftraggeber",
        "gegenpartei", "empfängerauftraggeber", "begünstigterzahlungspflichtiger", "counterparty"];
    private static readonly string[] PartnerIbanSpalten = ["partneriban", "ibanpartner", "partnerkontonummer", "gegenkonto", "ibanauftraggeber", "empfängeriban",
        "ibandesempfängers", "kontonummeriban", "counterpartyiban"];
    private static readonly string[] EigeneIbanSpalten = ["eigeneiban", "kontoiban", "auftraggeberkonto", "eigeneskonto", "account"];
    private static readonly string[] ZweckSpalten = ["verwendungszweck", "buchungstext", "buchungsdetails", "beschreibung", "text", "bookingdetails", "description",
        "zahlungsgrund", "umsatztext"];
    private static readonly string[] ReferenzSpalten = ["zahlungsreferenz", "referenz", "endtoendreferenz", "endtoendid", "reference"];

    /// <param name="eigeneIban">Konto, falls die Datei keine Spalte dafür hat (aus den Einstellungen).</param>
    public static Kontoauszug Lesen(byte[] inhalt, string? eigeneIban) => Lesen(Text(inhalt), eigeneIban);

    public static Kontoauszug Lesen(string text, string? eigeneIban)
    {
        var zeilen = text.Split('\n').Select(z => z.TrimEnd('\r')).ToList();
        var kopfIndex = zeilen.FindIndex(z => z.Trim().Length > 0);
        if (kopfIndex < 0) throw new FormatException("Die Datei ist leer.");
        var trenner = new[] { ';', '\t', ',' }.OrderByDescending(t => Felder(zeilen[kopfIndex], t).Count).First();
        var kopf = Felder(zeilen[kopfIndex], trenner).Select(Name).ToList();

        int Spalte(string[] namen) => namen.Select(n => kopf.IndexOf(n)).FirstOrDefault(i => i >= 0, -1);
        int Enthaelt(string teil, params int[] ausser) => kopf.FindIndex(k => k.Contains(teil, StringComparison.Ordinal) && !ausser.Contains(kopf.IndexOf(k)));
        var datum = Spalte(DatumSpalten);
        var betrag = Spalte(BetragSpalten);
        var soll = Spalte(SollSpalten);
        var haben = Spalte(HabenSpalten);
        if (datum < 0 || (betrag < 0 && (soll < 0 || haben < 0)))
            throw new FormatException("Spalten für Datum und Betrag nicht gefunden. Gefunden: " + string.Join(", ", Felder(zeilen[kopfIndex], trenner)) + ".");
        var valuta = Spalte(ValutaSpalten);
        var waehrung = Spalte(WaehrungSpalten);
        var partner = Spalte(PartnerSpalten);
        var eigene = Spalte(EigeneIbanSpalten);
        var partnerIban = Spalte(PartnerIbanSpalten);
        if (partnerIban < 0) partnerIban = Enthaelt("iban", eigene);
        var zweck = ZweckSpalten.Select(n => kopf.IndexOf(n)).Where(i => i >= 0).Distinct().ToList();
        var referenz = Spalte(ReferenzSpalten);
        zweck.Remove(referenz);

        var buchungen = new List<Bankbuchung>();
        var laufend = new Dictionary<DateOnly, int>();
        string? iban = null;
        for (var z = kopfIndex + 1; z < zeilen.Count; z++)
        {
            if (zeilen[z].Trim().Length == 0) continue;
            var f = Felder(zeilen[z], trenner);
            string? W(int i) => i >= 0 && i < f.Count && f[i].Trim().Length > 0 ? f[i].Trim() : null;
            var tag = Tag(W(datum)) ?? throw new FormatException($"Zeile {z + 1}: Datum „{W(datum)}“ nicht lesbar.");
            decimal wert;
            if (betrag >= 0) wert = Zahl(W(betrag)) ?? throw new FormatException($"Zeile {z + 1}: Betrag „{W(betrag)}“ nicht lesbar.");
            else wert = (Zahl(W(haben)) ?? 0m) - Math.Abs(Zahl(W(soll)) ?? 0m);
            var kontoIban = (W(eigene) ?? eigeneIban ?? "").Replace(" ", "").ToUpperInvariant();
            if (kontoIban.Length == 0) throw new FormatException("Die Datei nennt das Konto nicht. Bitte die IBAN in den Einstellungen eintragen.");
            iban ??= kontoIban;
            var gegenpartei = W(partner);
            var verwendung = Bereinigen(string.Join(" ", zweck.Select(W).Where(s => s is not null)));
            var nr = laufend[tag] = laufend.GetValueOrDefault(tag) + 1;
            var schluessel = "sha256:" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(
                $"{kontoIban}|{tag:yyyy-MM-dd}|{wert.ToString(CultureInfo.InvariantCulture)}|{gegenpartei}|{verwendung}|{nr}")));
            buchungen.Add(new Bankbuchung(schluessel, tag, Tag(W(valuta)), wert, W(waehrung)?.ToUpperInvariant() ?? "EUR", gegenpartei,
                W(partnerIban)?.Replace(" ", "").ToUpperInvariant(), verwendung, W(referenz), false, true));
        }
        if (buchungen.Count == 0) throw new FormatException("Die Datei enthält keine Umsätze.");
        return new Kontoauszug(iban!, buchungen[0].Waehrung, buchungen.Min(b => b.Buchungsdatum), buchungen.Max(b => b.Buchungsdatum), null, null, buchungen);
    }

    /// <summary>UTF-8 (mit oder ohne BOM), UTF-16 mit BOM, sonst Windows-Zeichensatz (Latin-1).</summary>
    private static string Text(byte[] b)
    {
        if (b.Length >= 2 && (b[0], b[1]) is (0xFF, 0xFE) or (0xFE, 0xFF))
            return new StreamReader(new MemoryStream(b), Encoding.Unicode, detectEncodingFromByteOrderMarks: true).ReadToEnd();
        try
        {
            return new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(b).TrimStart('﻿');
        }
        catch (DecoderFallbackException)
        {
            return Encoding.Latin1.GetString(b);
        }
    }

    /// <summary>Überschrift vergleichbar machen: klein, ohne Leerzeichen, Punkte, Bindestriche, Klammern und Schrägstriche.</summary>
    private static string Name(string s) =>
        new(s.Trim().ToLowerInvariant().Where(c => !char.IsWhiteSpace(c) && c is not ('.' or '-' or '_' or '(' or ')' or '/' or ':' or '"')).ToArray());

    /// <summary>Eine CSV-Zeile mit Anführungszeichen (doppeltes "" = ein ").</summary>
    internal static List<string> Felder(string zeile, char trenner)
    {
        var felder = new List<string>();
        var sb = new StringBuilder();
        var zitat = false;
        for (var i = 0; i < zeile.Length; i++)
        {
            var c = zeile[i];
            if (zitat)
            {
                if (c == '"' && i + 1 < zeile.Length && zeile[i + 1] == '"') { sb.Append('"'); i++; }
                else if (c == '"') zitat = false;
                else sb.Append(c);
            }
            else if (c == '"') zitat = true;
            else if (c == trenner) { felder.Add(sb.ToString()); sb.Clear(); }
            else sb.Append(c);
        }
        felder.Add(sb.ToString());
        return felder;
    }

    internal static decimal? Zahl(string? s)
    {
        if (s is null) return null;
        var t = s.Replace("€", "").Replace("EUR", "").Replace(" ", "").Replace(" ", "").Replace(" ", "").Replace("'", "").Trim();
        var minus = t.EndsWith('-') || (t.StartsWith('(') && t.EndsWith(')'));
        t = t.Trim('-', '+', '(', ')');
        if (s.Trim().StartsWith('-')) minus = true;
        var komma = t.LastIndexOf(',');
        var punkt = t.LastIndexOf('.');
        // Beide Zeichen: das letzte ist das Dezimalzeichen. Nur eines, mehrfach: Tausendertrennung. Nur eines, einmal: Dezimalzeichen.
        if (komma >= 0 && punkt >= 0) t = komma > punkt ? t.Replace(".", "").Replace(',', '.') : t.Replace(",", "");
        else if (komma >= 0) t = t.Count(c => c == ',') > 1 ? t.Replace(",", "") : t.Replace(',', '.');
        else if (t.Count(c => c == '.') > 1) t = t.Replace(".", "");
        if (!decimal.TryParse(t, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var d)) return null;
        return minus ? -d : d;
    }

    internal static DateOnly? Tag(string? s)
    {
        if (s is null) return null;
        var t = s.Trim();
        if (t.Length > 10 && t[10] is ' ' or 'T') t = t[..10];
        string[] formate = ["dd.MM.yyyy", "d.M.yyyy", "yyyy-MM-dd", "dd.MM.yy", "dd/MM/yyyy", "yyyyMMdd"];
        return DateOnly.TryParseExact(t, formate, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
    }

    private static string Bereinigen(string s) => string.Join(" ", s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
