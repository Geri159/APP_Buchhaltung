using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Buchhaltung.Web.Dienste;

/// <summary>
/// Update aus der App (wie bei DoubleOut): Die neue Version liegt im Ordner „bereit“ (hochgeladen mit tools/update-server.ps1).
/// Die App legt nur einen Auftrag ab; das eigentliche Update (Sicherung, Tausch, Neustart) macht buchhaltung-update.sh als root,
/// gestartet von buchhaltung-update.path. Stand und Protokoll schreibt das Skript, die App liest sie nur.
/// Einrichten: docs/einrichtung-mini-pc.md, Abschnitt 12. Pfade änderbar über Update__Bereit, Update__Auftraege, Update__Stand.
/// </summary>
public sealed class ProgrammUpdate(IConfiguration konfig, TimeProvider zeit)
{
    public const string Versionsdatei = "buchhaltung-version.txt";
    private const int ProtokollHoechstens = 40_000;

    public string BereitOrdner { get; } = konfig["Update:Bereit"] ?? "/opt/buchhaltung/bereit";
    public string AuftragOrdner { get; } = konfig["Update:Auftraege"] ?? "/var/lib/buchhaltung/update-auftrag";
    public string StandOrdner { get; } = konfig["Update:Stand"] ?? "/var/lib/buchhaltung-update";

    /// <summary>Laufende Version samt Commit, z. B. „0.1.0+1a2b3c4…“.</summary>
    public static string Installiert { get; } =
        typeof(ProgrammUpdate).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unbekannt";

    /// <summary>Liest den aktuellen Stand (Dateien am Server); wirft nie.</summary>
    public UpdateLage Lesen()
    {
        var eingerichtet = Directory.Exists(AuftragOrdner);
        return new UpdateLage(
            eingerichtet,
            Installiert,
            BereitLesen(),
            eingerichtet && AuftragOffen(),
            Veraltet(StatusLesen()),
            ProtokollLesen());
    }

    /// <summary>„läuft“ seit über 70 Minuten (Zeitlimit des Dienstes 1 h): Skript wurde abgebrochen, Knopf wieder freigeben.</summary>
    private UpdateStatus? Veraltet(UpdateStatus? s) =>
        s is { Laeuft: true, BeginnUtc: { } beginn } && zeit.GetUtcNow().UtcDateTime - beginn.ToUniversalTime() > TimeSpan.FromMinutes(70)
            ? s with { Zustand = "fehler", Meldung = "Update ohne Abschluss abgebrochen. Protokoll und journalctl -u buchhaltung-update prüfen." }
            : s;

    /// <summary>Legt einen Auftrag ab. Den Inhalt liest das Skript nie, er dient nur der Nachvollziehbarkeit.</summary>
    public void Anstossen(string von)
    {
        if (!Directory.Exists(AuftragOrdner))
            throw new InvalidOperationException("Das Update aus der App ist am Server nicht eingerichtet (Anleitung Abschnitt 12).");
        if (BereitLesen() is null)
            throw new InvalidOperationException("Es liegt keine neue Version bereit. Zuerst mit tools/update-server.ps1 hochladen.");
        if (AuftragOffen())
            throw new InvalidOperationException("Ein Update ist schon beauftragt.");
        var jetzt = zeit.GetUtcNow();
        File.WriteAllText(Path.Combine(AuftragOrdner, $"{jetzt:yyyyMMdd-HHmmss}.auftrag"), $"{jetzt:O} {von}\n");
    }

    private bool AuftragOffen()
    {
        try { return Directory.EnumerateFiles(AuftragOrdner, "*.auftrag").Any(); }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    private BereitVersion? BereitLesen()
    {
        try
        {
            var dll = Path.Combine(BereitOrdner, "Buchhaltung.Web.dll");
            if (!File.Exists(dll)) return null;
            var datei = Path.Combine(BereitOrdner, Versionsdatei);
            var version = File.Exists(datei) ? File.ReadLines(datei).FirstOrDefault()?.Trim() : null;
            return new BereitVersion(string.IsNullOrWhiteSpace(version) ? "unbekannt" : version, File.GetLastWriteTimeUtc(dll));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private UpdateStatus? StatusLesen()
    {
        try
        {
            var datei = Path.Combine(StandOrdner, "status.json");
            return File.Exists(datei) ? JsonSerializer.Deserialize<UpdateStatus>(File.ReadAllText(datei)) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    private string? ProtokollLesen()
    {
        try
        {
            var datei = Path.Combine(StandOrdner, "protokoll.txt");
            if (!File.Exists(datei)) return null;
            var text = File.ReadAllText(datei);
            return text.Length > ProtokollHoechstens ? "…\n" + text[^ProtokollHoechstens..] : text;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Kurzform einer Version: „0.1.0 · 1a2b3c4“.</summary>
    public static string Kurz(string? version)
    {
        if (string.IsNullOrWhiteSpace(version)) return "?";
        var teile = version.Split('+', 2);
        return teile.Length == 2 && teile[1].Length >= 7 ? $"{teile[0]} · {teile[1][..7]}" : version;
    }

    /// <summary>Gleiche Version: gleicher Commit, ohne Commit gleicher Text.</summary>
    public static bool Gleich(string? a, string? b)
    {
        if (a is null || b is null) return false;
        var ca = a.Split('+', 2) is [_, var x] ? x : null;
        var cb = b.Split('+', 2) is [_, var y] ? y : null;
        return ca is not null && cb is not null ? string.Equals(ca, cb, StringComparison.OrdinalIgnoreCase) : a == b;
    }
}

public sealed record BereitVersion(string Version, DateTime DatumUtc);

/// <summary>Inhalt von status.json (geschrieben von buchhaltung-update.sh).</summary>
public sealed record UpdateStatus(
    [property: JsonPropertyName("zustand")] string Zustand,
    [property: JsonPropertyName("version")] string? Version,
    [property: JsonPropertyName("vorher")] string? Vorher,
    [property: JsonPropertyName("beginn")] DateTime? BeginnUtc,
    [property: JsonPropertyName("ende")] string? Ende,
    [property: JsonPropertyName("meldung")] string? Meldung)
{
    public bool Laeuft => Zustand == "laeuft";
    public bool Fehler => Zustand == "fehler";
    public DateTime? EndeUtc => DateTime.TryParse(Ende, null, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var t) ? t : null;
}

public sealed record UpdateLage(bool Eingerichtet, string Installiert, BereitVersion? Bereit, bool AuftragOffen, UpdateStatus? Letzter, string? Protokoll)
{
    /// <summary>Neue (andere) Version bereit und kein Update unterwegs.</summary>
    public bool NeuBereit => Bereit is not null && !ProgrammUpdate.Gleich(Bereit.Version, Installiert);
    public bool Unterwegs => AuftragOffen || Letzter?.Laeuft == true;
}
