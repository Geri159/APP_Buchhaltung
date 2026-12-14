namespace Buchhaltung.Engine.Fahrten;

/// <summary>Wie die Kilometer einer Fahrt zustande kommen, wenn der Kilometerstand (Tacho) bei Beginn und Ende eingetragen ist.</summary>
public enum Hinweisart { Info, Warnung }

public sealed record Standhinweis(Hinweisart Art, string Text);

/// <summary>
/// Kilometerstand bei Beginn und Ende einer Fahrt: Sind beide eingetragen, gelten die Kilometer aus der Differenz (maßgeblich, auch
/// gegenüber der Strecke des Routendienstes). Lücken zur vorigen Fahrt sind meist private Fahrten, Rückschritte ein Tippfehler.
/// </summary>
public static class Kilometerstand
{
    /// <summary>Ab dieser Abweichung zwischen Tacho und Routendienst (Anteil und mindestens <see cref="AbweichungAbKm"/>) gibt es einen Hinweis.</summary>
    public const decimal AbweichungAbAnteil = 0.15m;
    public const decimal AbweichungAbKm = 3m;

    /// <summary>Gefahrene Kilometer aus dem Stand (null, wenn nicht beide da sind).</summary>
    public static decimal? Km(int? beginn, int? ende) => beginn is int b && ende is int e ? e - b : null;

    public static IReadOnlyList<string> Fehler(int? beginn, int? ende)
    {
        var f = new List<string>();
        if (beginn is < 0 || ende is < 0) f.Add("Der Kilometerstand kann nicht negativ sein.");
        else if (beginn is int b && ende is int e && e <= b) f.Add("Der Kilometerstand am Ende muss größer sein als bei Beginn.");
        if (ende is not null && beginn is null) f.Add("Zum Kilometerstand am Ende fehlt der Stand bei Beginn.");
        return f;
    }

    /// <summary>
    /// Vergleich mit der vorigen Fahrt (nach Datum): Stand bei Beginn kleiner als der vorige Endstand ist ein Rückschritt (Warnung), ein
    /// größerer Stand eine Lücke, meist private Fahrten (Info).
    /// </summary>
    public static Standhinweis? ZurVorigen(int? vorigerEnde, int? beginn)
    {
        if (vorigerEnde is not int v || beginn is not int b) return null;
        if (b < v) return new(Hinweisart.Warnung, $"Der Stand bei Beginn ({Zahl(b)}) ist kleiner als der Endstand der vorigen Fahrt ({Zahl(v)}). Bitte prüfen.");
        if (b > v) return new(Hinweisart.Info, $"{Zahl(b - v)} km seit der vorigen Fahrt (Endstand {Zahl(v)}), wohl privat gefahren.");
        return null;
    }

    /// <summary>Hinweis, wenn Tacho und Routendienst deutlich voneinander abweichen (z. B. Umweg, Tippfehler, falscher Standort).</summary>
    public static Standhinweis? ZurRoute(decimal? kmTacho, decimal? kmRoute)
    {
        if (kmTacho is not decimal t || kmRoute is not decimal r || r <= 0) return null;
        var diff = Math.Abs(t - r);
        if (diff < AbweichungAbKm || diff < r * AbweichungAbAnteil) return null;
        return new(Hinweisart.Warnung, $"Laut Kilometerstand {t:0.#} km, laut Routendienst {r:0.0} km. Es zählt der Kilometerstand; bei Umwegen bitte im Zweck vermerken.");
    }

    /// <summary>Tausenderpunkt wie am Tacho (de-AT), z. B. 45.120.</summary>
    public static string Zahl(int stand) => stand.ToString("#,##0", System.Globalization.CultureInfo.InvariantCulture).Replace(',', '.');
}
