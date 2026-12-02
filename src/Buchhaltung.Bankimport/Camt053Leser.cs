using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Buchhaltung.Bankimport;

/// <summary>
/// Liest Kontoauszüge im Format CAMT.053 (ISO 20022, „Bank to Customer Statement“), wie sie österreichische Banken
/// (z. B. George der Sparkassen) zum Herunterladen anbieten. Versionsunabhängig (camt.053.001.02 bis .08): Elemente werden über
/// ihren Namen gesucht, nicht über den Namensraum. Eine Datei kann mehrere Auszüge (Konten oder Tage) enthalten.
/// </summary>
public static class Camt053Leser
{
    public static IReadOnlyList<Kontoauszug> Lesen(Stream datei)
    {
        // Keine DTD, keine externen Entitäten (Schutz vor XXE).
        var einstellungen = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        using var leser = XmlReader.Create(datei, einstellungen);
        XDocument doc;
        try
        {
            doc = XDocument.Load(leser);
        }
        catch (XmlException ex)
        {
            throw new FormatException($"Die Datei ist kein gültiges XML: {ex.Message}", ex);
        }

        var wurzel = Kind(doc.Root, "BkToCstmrStmt")
                     ?? throw new FormatException("Kein CAMT.053-Kontoauszug: Element „BkToCstmrStmt“ fehlt.");
        return Kinder(wurzel, "Stmt").Select(LeseAuszug).ToList();
    }

    public static IReadOnlyList<Kontoauszug> Lesen(string xml) => Lesen(new MemoryStream(Encoding.UTF8.GetBytes(xml)));

    private static Kontoauszug LeseAuszug(XElement stmt)
    {
        var konto = Kind(stmt, "Acct");
        var iban = Text(Pfad(konto, "Id", "IBAN")) ?? Text(Pfad(konto, "Id", "Othr", "Id")) ?? "";
        var waehrung = Text(Kind(konto, "Ccy")) ?? "EUR";
        var zeitraum = Kind(stmt, "FrToDt");

        decimal? Saldo(params string[] codes)
        {
            foreach (var bal in Kinder(stmt, "Bal"))
            {
                var code = Text(Pfad(bal, "Tp", "CdOrPrtry", "Cd"));
                if (code is not null && codes.Contains(code)) return Betrag(bal);
            }
            return null;
        }

        var buchungen = new List<Bankbuchung>();
        var laufend = new Dictionary<DateOnly, int>();
        foreach (var ntry in Kinder(stmt, "Ntry"))
            buchungen.AddRange(LeseEintrag(ntry, iban, waehrung, laufend));

        return new Kontoauszug(
            iban.Replace(" ", ""), waehrung,
            Datum(Kind(zeitraum, "FrDtTm")) ?? buchungen.Select(b => (DateOnly?)b.Buchungsdatum).Min(),
            Datum(Kind(zeitraum, "ToDtTm")) ?? buchungen.Select(b => (DateOnly?)b.Buchungsdatum).Max(),
            Saldo("OPBD", "PRCD"), Saldo("CLBD"), buchungen);
    }

    private static IEnumerable<Bankbuchung> LeseEintrag(XElement ntry, string iban, string waehrung, Dictionary<DateOnly, int> laufend)
    {
        var buchungsdatum = Datum(Kind(ntry, "BookgDt")) ?? Datum(Kind(ntry, "ValDt"))
                            ?? throw new FormatException("Eine Buchung hat kein Buchungsdatum.");
        var valuta = Datum(Kind(ntry, "ValDt"));
        var status = Text(Kind(ntry, "Sts")) ?? Text(Pfad(ntry, "Sts", "Cd")) ?? "BOOK";
        var storno = string.Equals(Text(Kind(ntry, "RvslInd")), "true", StringComparison.OrdinalIgnoreCase);
        var eintragRef = Text(Kind(ntry, "AcctSvcrRef"));
        var zusatz = Text(Kind(ntry, "AddtlNtryInf"));

        var details = Kinder(Kind(ntry, "NtryDtls"), "TxDtls").ToList();
        if (details.Count == 0) details = [new XElement("TxDtls")];
        var einzeln = details.Count == 1;

        for (var i = 0; i < details.Count; i++)
        {
            var tx = details[i];
            // Sammelbuchung: Betrag je Transaktion; Einzelbuchung: Betrag des Eintrags.
            var betrag = einzeln ? Betrag(ntry) : (Betrag(tx) ?? Betrag(Pfad(tx, "AmtDtls", "TxAmt")) ?? Betrag(ntry));
            var vorzeichenBetrag = betrag ?? throw new FormatException("Eine Buchung hat keinen Betrag.");

            var eingang = vorzeichenBetrag > 0;
            var parteien = Kind(tx, "RltdPties");
            // Bei einem Eingang ist der Zahler (Dbtr) die Gegenpartei, bei einem Ausgang der Empfänger (Cdtr).
            var rolle = eingang ? "Dbtr" : "Cdtr";
            var gegenpartei = Text(Pfad(parteien, rolle, "Nm")) ?? Text(Pfad(parteien, rolle, "Pty", "Nm"))
                              ?? Text(Pfad(parteien, "Ultmt" + rolle, "Nm"));
            var gegenIban = Text(Pfad(parteien, rolle + "Acct", "Id", "IBAN"));

            var rmt = Kind(tx, "RmtInf");
            var zweck = string.Join(" ", Kinder(rmt, "Ustrd").Select(Text).Where(t => !string.IsNullOrWhiteSpace(t)));
            if (string.IsNullOrWhiteSpace(zweck)) zweck = zusatz ?? "";
            var referenz = Text(Pfad(rmt, "Strd", "CdtrRefInf", "Ref"));
            var e2e = Text(Pfad(tx, "Refs", "EndToEndId"));
            if (referenz is null && e2e is not null && e2e != "NOTPROVIDED") referenz = e2e;

            var txRef = Text(Pfad(tx, "Refs", "AcctSvcrRef"));
            var bankRef = txRef ?? (eintragRef is null ? null : einzeln ? eintragRef : $"{eintragRef}/{i + 1}");
            var nr = laufend[buchungsdatum] = laufend.GetValueOrDefault(buchungsdatum) + 1;
            var schluessel = bankRef is not null
                ? $"{iban}:{bankRef}"
                : Pruefsumme($"{iban}|{buchungsdatum:yyyy-MM-dd}|{vorzeichenBetrag.ToString(CultureInfo.InvariantCulture)}|{gegenpartei}|{zweck}|{nr}");

            yield return new Bankbuchung(
                schluessel, buchungsdatum, valuta, vorzeichenBetrag, waehrung, gegenpartei, gegenIban?.Replace(" ", ""),
                Bereinigen(zweck), referenz, storno, status == "BOOK");
        }
    }

    /// <summary>Betrag mit Vorzeichen aus Amt + CdtDbtInd (CRDT = Eingang, DBIT = Ausgang).</summary>
    private static decimal? Betrag(XElement? e)
    {
        var amt = Kind(e, "Amt");
        if (amt is null) return null;
        var wert = decimal.Parse(amt.Value.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture);
        var richtung = Text(Kind(e, "CdtDbtInd"));
        return richtung == "DBIT" ? -wert : wert;
    }

    private static DateOnly? Datum(XElement? e)
    {
        var text = Text(Kind(e, "Dt")) ?? Text(Kind(e, "DtTm")) ?? (e is not null && !e.HasElements ? e.Value : null);
        if (string.IsNullOrWhiteSpace(text)) return null;
        return DateOnly.ParseExact(text.Trim()[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    private static string Bereinigen(string s) => string.Join(" ", s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static string Pruefsumme(string s) => "sha256:" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(s)));

    private static XElement? Kind(XElement? e, string name) => e?.Elements().FirstOrDefault(k => k.Name.LocalName == name);

    private static IEnumerable<XElement> Kinder(XElement? e, string name) =>
        e?.Elements().Where(k => k.Name.LocalName == name) ?? [];

    private static XElement? Pfad(XElement? e, params string[] namen)
    {
        foreach (var n in namen) e = Kind(e, n);
        return e;
    }

    private static string? Text(XElement? e) => e is null || e.HasElements || string.IsNullOrWhiteSpace(e.Value) ? null : e.Value.Trim();
}
