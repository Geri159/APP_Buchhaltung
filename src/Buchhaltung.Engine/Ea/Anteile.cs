using System.Globalization;

namespace Buchhaltung.Engine.Ea;

/// <summary>Wie der betriebliche Anteil entsteht: ein Prozentsatz der privaten Gesamtkosten oder ein fixer Betrag.</summary>
public enum Anteilsart { Prozent, Fixbetrag }

/// <summary>
/// Eine Vorlage für einen wiederkehrenden Anteil privater Kosten (z. B. 30 % Strom, 50 % Internet, Serveranteil). Daraus wird bei jeder
/// Fälligkeit eine Ausgabe vorgeschlagen; gebucht wird erst, wenn Geri bestätigt. Die Höhe der Anteile ist steuerlich zu prüfen [prüfen].
/// </summary>
/// <param name="IntervallMonate">1 = monatlich, 3 = vierteljährlich, 12 = jährlich, frei bis 24.</param>
/// <param name="ErsteFaelligkeit">Erster Stichtag; die weiteren liegen <paramref name="IntervallMonate"/> Monate danach (gleicher Tag, am Monatsende gekappt).</param>
/// <param name="Ende">Letzter möglicher Stichtag (null = läuft weiter).</param>
public sealed record Anteilsregel(Anteilsart Art, decimal Prozent, decimal Gesamtkosten, decimal Fixbetrag, int IntervallMonate,
    DateOnly ErsteFaelligkeit, DateOnly? Ende = null);

/// <summary>Rechnet wiederkehrende Anteile: Betrag, Stichtage, fällige Stichtage und die Berechnungsnotiz für den Eigenbeleg.</summary>
public static class Anteile
{
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-AT");

    /// <summary>Höchstens so viele offene Stichtage je Vorlage werden vorgeschlagen (sonst wird die Liste nach langer Pause endlos).</summary>
    public const int HoechstensOffen = 24;

    public static readonly IReadOnlyList<(int Monate, string Name)> Intervalle =
        [(1, "monatlich"), (2, "alle 2 Monate"), (3, "vierteljährlich"), (6, "halbjährlich"), (12, "jährlich")];

    public static string IntervallName(int monate) =>
        Intervalle.FirstOrDefault(i => i.Monate == monate).Name ?? $"alle {monate} Monate";

    /// <summary>Betrieblicher Anteil, kaufmännisch auf 2 Stellen. Bei Prozent darf <paramref name="gesamtkosten"/> den Vorlagenwert ersetzen (z. B. andere Stromrechnung).</summary>
    public static decimal Betrag(Anteilsregel r, decimal? gesamtkosten = null) => r.Art switch
    {
        Anteilsart.Prozent => Geld.Runden((gesamtkosten ?? r.Gesamtkosten) * r.Prozent / 100m),
        _ => Geld.Runden(r.Fixbetrag),
    };

    /// <summary>Text für die Notiz der Ausgabe, damit die Berechnung am Eigenbeleg nachvollziehbar ist.</summary>
    public static string Berechnung(Anteilsregel r, decimal? gesamtkosten = null) => r.Art switch
    {
        Anteilsart.Prozent => $"{r.Prozent.ToString("0.##", De)} % von {Euro(gesamtkosten ?? r.Gesamtkosten)} = {Euro(Betrag(r, gesamtkosten))}",
        _ => $"fixer Anteil {Euro(Betrag(r))}",
    };

    /// <summary>Der <paramref name="n"/>-te Stichtag (0 = erster), immer vom ersten aus gerechnet, damit der 31. nicht zum 28. „abrutscht“.</summary>
    public static DateOnly Stichtag(Anteilsregel r, int n) => r.ErsteFaelligkeit.AddMonths(n * r.IntervallMonate);

    /// <summary>Alle Stichtage bis einschließlich <paramref name="bis"/> (und bis zum Ende der Vorlage).</summary>
    public static IEnumerable<DateOnly> Stichtage(Anteilsregel r, DateOnly bis)
    {
        if (r.IntervallMonate < 1) yield break;
        for (var n = 0; ; n++)
        {
            var t = Stichtag(r, n);
            if (t > bis || (r.Ende is { } e && t > e)) yield break;
            yield return t;
        }
    }

    /// <summary>
    /// Stichtage bis <paramref name="heute"/>, die weder gebucht noch übersprungen sind (<paramref name="erledigt"/>), älteste zuerst, höchstens
    /// <see cref="HoechstensOffen"/> (die jüngsten).
    /// </summary>
    public static IReadOnlyList<DateOnly> Faellig(Anteilsregel r, IEnumerable<DateOnly> erledigt, DateOnly heute)
    {
        var fertig = erledigt.ToHashSet();
        var offen = Stichtage(r, heute).Where(t => !fertig.Contains(t)).ToList();
        return offen.Skip(Math.Max(0, offen.Count - HoechstensOffen)).ToList();
    }

    /// <summary>Nächster Stichtag nach <paramref name="heute"/>, null wenn die Vorlage vorher endet.</summary>
    public static DateOnly? Naechster(Anteilsregel r, DateOnly heute)
    {
        if (r.IntervallMonate < 1) return null;
        for (var n = 0; n < 10_000; n++)
        {
            var t = Stichtag(r, n);
            if (r.Ende is { } e && t > e) return null;
            if (t > heute) return t;
        }
        return null;
    }

    /// <summary>Betrieblicher Anteil hochgerechnet auf ein Jahr (für die Liste der Vorlagen).</summary>
    public static decimal ProJahr(Anteilsregel r) => r.IntervallMonate < 1 ? 0 : Geld.Runden(Betrag(r) * 12m / r.IntervallMonate);

    /// <summary>Kurzer Zeitraum für den Text der Ausgabe: jährlich das Jahr („2026“), sonst Monat/Jahr des Stichtags („11/2026“).</summary>
    public static string Zeitraum(int intervallMonate, DateOnly stichtag) =>
        intervallMonate == 12 ? stichtag.Year.ToString(De) : $"{stichtag.Month:00}/{stichtag.Year}";

    public static IReadOnlyList<string> Fehler(string bezeichnung, string kategorie, Anteilsregel r)
    {
        var f = new List<string>();
        if (string.IsNullOrWhiteSpace(bezeichnung)) f.Add("Bezeichnung fehlt.");
        if (string.IsNullOrWhiteSpace(kategorie)) f.Add("Kategorie fehlt.");
        if (r.IntervallMonate is < 1 or > 24) f.Add("Das Intervall muss zwischen 1 und 24 Monaten liegen.");
        if (r.Art == Anteilsart.Prozent)
        {
            if (r.Prozent is <= 0 or > 100) f.Add("Der Prozentsatz muss über 0 und höchstens 100 sein.");
            if (r.Gesamtkosten <= 0) f.Add("Die Gesamtkosten müssen größer als 0 sein.");
            if (r.Gesamtkosten != Geld.Runden(r.Gesamtkosten)) f.Add("Die Gesamtkosten haben mehr als 2 Nachkommastellen.");
        }
        else
        {
            if (r.Fixbetrag <= 0) f.Add("Der fixe Betrag muss größer als 0 sein.");
            if (r.Fixbetrag != Geld.Runden(r.Fixbetrag)) f.Add("Der fixe Betrag hat mehr als 2 Nachkommastellen.");
        }
        if (r.Ende is { } e && e < r.ErsteFaelligkeit) f.Add("Das Ende liegt vor der ersten Fälligkeit.");
        return f;
    }

    private static string Euro(decimal b) => b.ToString("#,##0.00", De) + " €";
}
