using System.Text.RegularExpressions;

namespace Buchhaltung.Engine.Lager;

/// <summary>Art einer Lagerbewegung. Bewegungen werden nie geändert oder gelöscht.</summary>
public enum Lagerart
{
    /// <summary>Wareneinkauf (Ausgabe der Kategorie Wareneinkauf).</summary>
    Zugang,
    /// <summary>Abgang beim Ausstellen einer Rechnung.</summary>
    Verkauf,
    /// <summary>Rückbuchung durch eine Stornorechnung, zum Einkaufswert des ursprünglichen Verkaufs.</summary>
    Storno,
    /// <summary>Bestand von Hand korrigiert (Bruch, Eigenbedarf, Inventur), immer mit Grund.</summary>
    Korrektur,
    /// <summary>Ein Wareneinkauf wurde mit einer Gegenbuchung aufgehoben.</summary>
    Gegenbuchung,
}

/// <summary>Eine Lagerbewegung, wie sie für die Rechnung gebraucht wird. <see cref="Einkaufswert"/> hat dasselbe Vorzeichen wie die Menge.</summary>
public sealed record Bewegung(Lagerart Art, DateOnly Datum, decimal Menge, decimal Einkaufswert, decimal? Verkaufswert = null);

/// <summary>
/// Bestand eines Artikels mit gleitendem Durchschnittspreis: Ein Zugang mischt seinen Preis in den Durchschnitt, ein Abgang geht zum
/// aktuellen Durchschnitt ab. Der Bestand darf negativ werden (Rechnung trotz zu wenig Ware); dann gilt der letzte Durchschnitt weiter.
/// </summary>
public sealed record Lagerstand(decimal Bestand, decimal Wert, decimal Schnitt)
{
    public static Lagerstand Leer { get; } = new(0, 0, 0);

    /// <summary>Bewegungen in Buchungsreihenfolge aufrechnen.</summary>
    public static Lagerstand Aus(IEnumerable<Bewegung> bewegungen) => bewegungen.Aggregate(Leer, (s, b) => s.Mit(b.Menge, b.Einkaufswert));

    /// <summary>Stand nach einer Bewegung mit festem Einkaufswert.</summary>
    public Lagerstand Mit(decimal menge, decimal einkaufswert)
    {
        var bestand = Bestand + menge;
        var wert = Geld.Runden(Wert + einkaufswert);
        var schnitt = Schnitt;
        if (menge > 0 && bestand > 0) schnitt = Math.Round(wert / bestand, 4);
        else if (menge > 0 && einkaufswert > 0) schnitt = Math.Round(einkaufswert / menge, 4);
        // Ohne Bestand ist der Wert 0 (Rundungsreste fallen weg), der Durchschnitt bleibt für den nächsten Abgang.
        if (bestand == 0) wert = 0;
        return new(bestand, wert, schnitt);
    }

    /// <summary>Einkaufswert eines Abgangs von <paramref name="menge"/> Stück zum aktuellen Durchschnitt (positiv). Der letzte Abgang leert den Wert genau.</summary>
    public decimal Einsatz(decimal menge) =>
        menge == Bestand && Bestand > 0 ? Wert : Geld.Runden(menge * Schnitt);

    /// <summary>Durchschnitt nach einem Zugang (für die Vorschau beim Wareneinkauf).</summary>
    public decimal SchnittNach(decimal menge, decimal einkaufswert) => Mit(menge, einkaufswert).Schnitt;
}

/// <summary>Wie der Bestand im Vergleich zum Mindestbestand steht.</summary>
public enum Bestandsstufe { Genug, Knapp, Nachbestellen }

public static class Bestandsstand
{
    /// <summary>Unter dem Mindestbestand: nachbestellen; unter dem Eineinhalbfachen: knapp. Ohne Mindestbestand nur bei 0 oder weniger nachbestellen.</summary>
    public static Bestandsstufe Stufe(decimal bestand, decimal mindest) =>
        mindest <= 0 ? (bestand <= 0 ? Bestandsstufe.Nachbestellen : Bestandsstufe.Genug)
        : bestand < mindest ? Bestandsstufe.Nachbestellen
        : bestand < mindest * 1.5m ? Bestandsstufe.Knapp
        : Bestandsstufe.Genug;

    /// <summary>Füllstand des Balkens: das Doppelte des Mindestbestands ist voll.</summary>
    public static decimal Balken(decimal bestand, decimal mindest) =>
        bestand <= 0 ? 0 : mindest <= 0 ? 1 : Math.Min(1, bestand / (mindest * 2));

    public static string Text(Bestandsstufe s) => s switch
    {
        Bestandsstufe.Nachbestellen => "nachbestellen",
        Bestandsstufe.Knapp => "knapp",
        _ => "genug",
    };
}

/// <summary>Versandkosten eines Wareneinkaufs nach Betrag auf die Zeilen aufteilen, damit der Einkaufspreis und die Marge stimmen.</summary>
public static class Versandaufteilung
{
    /// <summary>Anteile je Zeile in Cent genau; der Rundungsrest geht an die größte Zeile. Ohne Beträge zu gleichen Teilen.</summary>
    public static IReadOnlyList<decimal> Aufteilen(IReadOnlyList<decimal> betraege, decimal versand)
    {
        if (betraege.Count == 0 || versand == 0) return betraege.Select(_ => 0m).ToList();
        var summe = betraege.Sum();
        var anteile = betraege.Select(b => summe > 0 ? Geld.Runden(versand * b / summe) : Geld.Runden(versand / betraege.Count)).ToList();
        var rest = versand - anteile.Sum();
        if (rest != 0)
        {
            var groesste = betraege.Select((b, i) => (b, i)).MaxBy(x => x.b).i;
            anteile[groesste] += rest;
        }
        return anteile;
    }
}

/// <summary>Marge eines Artikels in einem Zeitraum: verkaufte Stück, Umsatz, Wareneinsatz zum Durchschnitt beim Verkauf, Rohertrag.</summary>
public sealed record Marge(decimal Verkauft, decimal Umsatz, decimal Wareneinsatz)
{
    public decimal Rohertrag => Umsatz - Wareneinsatz;

    /// <summary>Rohertrag in Prozent vom Umsatz, null ohne Umsatz.</summary>
    public decimal? Prozent => Umsatz > 0 ? Math.Round(Rohertrag / Umsatz * 100, 0) : null;

    /// <summary>Aus Verkäufen und Stornos (Stornos ziehen ab, weil sie das umgekehrte Vorzeichen haben).</summary>
    public static Marge Aus(IEnumerable<Bewegung> bewegungen)
    {
        var v = bewegungen.Where(b => b.Art is Lagerart.Verkauf or Lagerart.Storno).ToList();
        return new(-v.Sum(b => b.Menge), Geld.Runden(v.Sum(b => b.Verkaufswert ?? 0)), Geld.Runden(-v.Sum(b => b.Einkaufswert)));
    }

    public static Marge operator +(Marge a, Marge b) => new(a.Verkauft + b.Verkauft, a.Umsatz + b.Umsatz, a.Wareneinsatz + b.Wareneinsatz);
}

/// <summary>Laufende Artikelnummer „ZB-001“ (Zubehör).</summary>
public static partial class Artikelnummer
{
    public const string Vorsilbe = "ZB";

    public static string Naechste(IEnumerable<string> vorhanden)
    {
        var hoechste = vorhanden.Select(n => Muster().Match(n)).Where(m => m.Success).Select(m => int.Parse(m.Groups[1].Value)).DefaultIfEmpty(0).Max();
        return $"{Vorsilbe}-{hoechste + 1:000}";
    }

    [GeneratedRegex(@"^ZB-(\d+)$")]
    private static partial Regex Muster();
}

/// <summary>Prüfung eines Artikels vor dem Speichern.</summary>
public static class Artikelpruefung
{
    public static IReadOnlyList<string> Fehler(string name, string text, string einheit, decimal verkaufspreis, decimal mindestbestand)
    {
        var f = new List<string>();
        if (string.IsNullOrWhiteSpace(name)) f.Add("Der Name fehlt.");
        if (string.IsNullOrWhiteSpace(text)) f.Add("Der Text auf der Rechnung fehlt.");
        if (string.IsNullOrWhiteSpace(einheit)) f.Add("Die Einheit fehlt (z. B. Stück).");
        if (verkaufspreis < 0) f.Add("Der Verkaufspreis darf nicht negativ sein.");
        if (verkaufspreis != Geld.Runden(verkaufspreis)) f.Add("Der Verkaufspreis hat mehr als 2 Nachkommastellen.");
        if (mindestbestand < 0) f.Add("Der Mindestbestand darf nicht negativ sein.");
        return f;
    }
}
