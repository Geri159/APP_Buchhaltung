using System.Text.Json;
using System.Text.Json.Serialization;

namespace Buchhaltung.Engine.Import;

// Format der DoubleOut-Schnittstelle /api/buchhaltung (docs/schnittstelle-doubleout.md). Feldnamen camelCase, Datum ISO, Beträge als Zahl.

public sealed record SsKunde(string? Id, string Name, string? Land, string? Uid, string? Strasse, string? Plz, string? Ort, string? Email);

public sealed record SsZahlung(string Id, DateOnly Datum, decimal Betrag, string? Notiz);

public sealed record SsRechnung(
    string Nummer, string Art, DateOnly Datum, DateOnly? Faellig, SsKunde Kunde, string? Leistung, DateOnly LeistungVon, DateOnly LeistungBis,
    decimal Netto, decimal Umsatzsteuer, decimal Brutto, string? Steuerfall, string? Stand, decimal Bezahlt, string? Bezug, string? StorniertDurch,
    IReadOnlyList<SsZahlung>? Zahlungen, string? Pruefsumme, DateTime? GeaendertAm)
{
    /// <summary>Als Zeile wie im CSV-Export, damit Übernahme und Abweichungsprüfung gleich laufen.</summary>
    public DoubleOutRechnung AlsZeile() => new(
        Nummer, Art, Datum, Kunde.Name, string.IsNullOrWhiteSpace(Kunde.Land) ? "AT" : Kunde.Land!, Kunde.Uid, Leistung ?? "", LeistungVon, LeistungBis,
        Netto, Umsatzsteuer, Brutto, Steuerfall ?? "", Bezahlt, Zahlungen is { Count: > 0 } z ? z.Max(x => x.Datum) : null, Stand ?? "");
}

public sealed record SsListe(DateTime Stand, IReadOnlyList<SsRechnung> Rechnungen, bool Weitere = false);

public sealed record SsEinzeln(SsRechnung Rechnung, string? InhaltRoh);

/// <summary>Kunde aus <c>GET /api/buchhaltung/kunden</c>: alle Vertragskunden, auch ohne Rechnung.</summary>
public sealed record SsVertragskunde(
    string? Id, string Name, string? Land, string? Uid, string? Strasse, string? Plz, string? Ort, string? Email, DateOnly? Abschluss, DateOnly? GekuendigtZum)
{
    public SsKunde AlsKunde() => new(Id, Name, Land, Uid, Strasse, Plz, Ort, Email);
}

public sealed record SsKundenliste(DateTime Stand, IReadOnlyList<SsVertragskunde> Kunden);

public sealed record SsPing(string? Instanz, string? Version, DateTime? Zeit);

public sealed record SsZahlungMelden(DateOnly Datum, decimal Betrag, string Referenz, string? Notiz);

public static class DoubleOutSchnittstelle
{
    public const string Header = "X-Buchhaltung-Schluessel";

    /// <summary>Notiz, mit der DoubleOut eine von der Buchhaltung gemeldete Zahlung ablegt: „Buchhaltung &lt;Referenz&gt;“ bzw. „… · &lt;Notiz&gt;“.</summary>
    public const string Notizvorsilbe = "Buchhaltung ";
    public const string Notiztrenner = " · ";

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>Stammt die DoubleOut-Zahlung aus einer Rückmeldung mit dieser Referenz?</summary>
    public static bool VonReferenz(SsZahlung z, string referenz) =>
        z.Notiz is { } n && (n == Notizvorsilbe + referenz || n.StartsWith(Notizvorsilbe + referenz + Notiztrenner, StringComparison.Ordinal));
}

/// <summary>Eine Zahlung, wie sie in der Buchhaltung zu einer DoubleOut-Rechnung steht.</summary>
/// <param name="DoubleOutId">Verknüpfte Zahlung in DoubleOut; <see cref="Zahlungsabgleich.CsvErsetzt"/> bei ersetzten CSV-Zahlungen.</param>
public sealed record LokaleZahlung(int Id, DateOnly Datum, decimal Betrag, string Quelle, string? DoubleOutId)
{
    public bool AusBank => Quelle.StartsWith("Bank:", StringComparison.Ordinal);
    public bool AusCsv => Quelle.StartsWith("Import ", StringComparison.Ordinal);
}

/// <summary>Was mit den Zahlungen einer Rechnung zu tun ist.</summary>
/// <param name="Verknuepfen">Lokale Zahlung (Bank) ist dieselbe wie die DoubleOut-Zahlung: nur verknüpfen, nichts neu buchen.</param>
/// <param name="Neu">DoubleOut-Zahlungen, die neu gebucht werden.</param>
/// <param name="CsvErsetzen">Aus dem CSV übernommene Zahlungen, die per Gegenbuchung ersetzt werden (die Schnittstelle liefert jede Zahlung einzeln).</param>
/// <param name="Meldungen">Hinweise für den Abholbericht.</param>
public sealed record Zahlungsplan(
    IReadOnlyList<(int LokalId, string DoubleOutId)> Verknuepfen, IReadOnlyList<SsZahlung> Neu, IReadOnlyList<LokaleZahlung> CsvErsetzen,
    IReadOnlyList<string> Meldungen);

/// <summary>
/// Gleicht die Zahlungen einer DoubleOut-Rechnung mit denen in der Buchhaltung ab. DoubleOut ist die Quelle für seine Zahlungen; Zahlungen
/// aus dem Bankabgleich werden erkannt (über die Referenz der Rückmeldung oder gleicher Betrag ±10 Tage) und nicht doppelt gebucht.
/// </summary>
public static class Zahlungsabgleich
{
    public const string CsvErsetzt = "csv";
    public const int TageToleranz = 10;

    public static Zahlungsplan Planen(string nummer, IReadOnlyList<SsZahlung> doubleOut, IReadOnlyList<LokaleZahlung> lokal)
    {
        var bekannt = lokal.Where(l => l.DoubleOutId is not null).Select(l => l.DoubleOutId!).ToHashSet(StringComparer.Ordinal);
        var freieBank = lokal.Where(l => l.AusBank && l.DoubleOutId is null).ToList();
        var verknuepfen = new List<(int, string)>();
        var neu = new List<SsZahlung>();
        var meldungen = new List<string>();

        foreach (var z in doubleOut.OrderBy(z => z.Datum).ThenBy(z => z.Id, StringComparer.Ordinal))
        {
            if (bekannt.Contains(z.Id)) continue;
            var passend = freieBank.FirstOrDefault(l => DoubleOutSchnittstelle.VonReferenz(z, l.Quelle) && l.Betrag == z.Betrag)
                ?? freieBank.Where(l => l.Betrag == z.Betrag && Math.Abs(l.Datum.DayNumber - z.Datum.DayNumber) <= TageToleranz)
                    .OrderBy(l => Math.Abs(l.Datum.DayNumber - z.Datum.DayNumber)).FirstOrDefault();
            if (passend is not null)
            {
                freieBank.Remove(passend);
                verknuepfen.Add((passend.Id, z.Id));
            }
            else
            {
                neu.Add(z);
            }
        }

        var csv = lokal.Where(l => l.AusCsv && l.DoubleOutId is null).ToList();
        if (freieBank.Count > 0)
            meldungen.Add($"{nummer}: {freieBank.Sum(l => l.Betrag):0.00} € aus dem Bankabgleich stehen in DoubleOut noch nicht als Zahlung.");
        return new Zahlungsplan(verknuepfen, neu, csv, meldungen);
    }
}
