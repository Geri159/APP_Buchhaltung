namespace Buchhaltung.Engine.Fahrten;

/// <summary>Ein Standort aus dem Browser (WGS84): Breite/Länge in Grad, Genauigkeit in Metern, wenn bekannt.</summary>
public sealed record Punkt(double Breite, double Laenge, double? Genauigkeit = null);

/// <summary>Welche Route der Routendienst rechnen soll. Fürs Kilometergeld zählt die tatsächlich gefahrene, übliche Strecke [prüfen].</summary>
public enum Routenwahl { Schnellste, Kuerzeste }

/// <summary>Teile einer Anschrift aus dem Reverse-Geocoding (Pelias/OpenRouteService).</summary>
public sealed record Anschriftteile(string? Name, string? Strasse, string? Hausnummer, string? Plz, string? Ort, string? Bezeichnung);

/// <summary>
/// Hilfen für Fahrten per Standort (GPS): Prüfen der Koordinaten, Luftlinie zur Plausibilität und eine kurze Anschrift als Vorschlag für
/// „Von“/„Nach“. Kein Netz, kein Dienst: das macht die Web-Schicht.
/// </summary>
public static class Standort
{
    /// <summary>Ab dieser Ungenauigkeit (Meter) weist die Seite darauf hin, dass der Standort grob ist (z. B. nur über WLAN/Mobilfunk).</summary>
    public const double GrobAbMeter = 250;

    /// <summary>Mittlerer Erdradius in km.</summary>
    private const double Erdradius = 6371.0088;

    public static bool Gueltig(Punkt p) =>
        double.IsFinite(p.Breite) && double.IsFinite(p.Laenge) && p.Breite is >= -90 and <= 90 && p.Laenge is >= -180 and <= 180
        && !(p.Breite == 0 && p.Laenge == 0);

    public static bool Grob(Punkt p) => p.Genauigkeit is double g && g > GrobAbMeter;

    /// <summary>Luftlinie in km (Haversine), auf 1 Stelle gerundet.</summary>
    public static decimal LuftlinieKm(Punkt a, Punkt b)
    {
        static double Rad(double g) => g * Math.PI / 180;
        var dB = Rad(b.Breite - a.Breite);
        var dL = Rad(b.Laenge - a.Laenge);
        var h = Math.Sin(dB / 2) * Math.Sin(dB / 2) + Math.Cos(Rad(a.Breite)) * Math.Cos(Rad(b.Breite)) * Math.Sin(dL / 2) * Math.Sin(dL / 2);
        var km = 2 * Erdradius * Math.Asin(Math.Min(1, Math.Sqrt(h)));
        return Math.Round((decimal)km, 1, MidpointRounding.AwayFromZero);
    }

    /// <summary>Strecke des Routendienstes in km auf 1 Stelle (wie das Fahrtenbuch), kaufmännisch gerundet.</summary>
    public static decimal Km(double km) => Math.Round((decimal)km, 1, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Kurze Anschrift wie „Bahnhofstraße 5, 9020 Klagenfurt“. Ohne Straße der Name des Ortes (z. B. Gasthaus) mit Ort, sonst die
    /// Bezeichnung des Dienstes. Länderangaben („Österreich“) fallen weg, weil das Fahrtenbuch kurz bleiben soll.
    /// </summary>
    public static string? Anschrift(Anschriftteile t)
    {
        static string? L(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
        var ort = string.Join(" ", new[] { L(t.Plz), L(t.Ort) }.Where(x => x is not null));
        var strasse = L(t.Strasse) is { } s ? (L(t.Hausnummer) is { } h ? $"{s} {h}" : s) : null;
        var vorne = strasse ?? (L(t.Name) is { } n && n != L(t.Ort) ? n : null);
        if (vorne is not null) return ort.Length > 0 ? $"{vorne}, {ort}" : vorne;
        if (ort.Length > 0) return ort;
        if (L(t.Bezeichnung) is not { } b) return null;
        var teile = b.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Where(x => x is not ("Österreich" or "Austria" or "AT")).ToArray();
        return teile.Length == 0 ? null : string.Join(", ", teile);
    }

    /// <summary>Was die Seite zeigt, wenn kein Name gefunden wird: die Koordinaten (5 Stellen ≈ 1 m).</summary>
    public static string Koordinaten(Punkt p) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{p.Breite:0.00000}, {p.Laenge:0.00000}");

    /// <summary>
    /// Hinweise zur berechneten Strecke: viel kürzer als die Luftlinie geht nicht (Standort falsch), sehr kurze Fahrten sind oft nur ein
    /// Standortsprung.
    /// </summary>
    public static IReadOnlyList<string> Hinweise(Punkt start, Punkt ziel, decimal? kmRoute)
    {
        var h = new List<string>();
        var luft = LuftlinieKm(start, ziel);
        if (Grob(start) || Grob(ziel)) h.Add("Der Standort war ungenau (über " + GrobAbMeter.ToString("0") + " m). Bitte Adressen und Kilometer prüfen.");
        if (luft < 0.3m) h.Add("Start und Ziel liegen fast am selben Ort. Bitte prüfen, ob der Standort stimmt.");
        if (kmRoute is decimal r && r + 0.5m < luft) h.Add("Die Route ist kürzer als die Luftlinie, das kann nicht stimmen. Bitte die Kilometer prüfen.");
        return h;
    }
}
