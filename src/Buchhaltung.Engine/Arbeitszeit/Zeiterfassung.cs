namespace Buchhaltung.Engine.Arbeitszeit;

/// <summary>Stand eines Zeiteintrags für die Anzeige.</summary>
public enum Zeitstand { Laeuft, Offen, Verrechnet, Intern }

/// <summary>Ein Zeiteintrag, wie der Rechenkern ihn braucht.</summary>
/// <param name="KundeId">null = intern, nicht verrechenbar.</param>
/// <param name="Minuten">Auf den Abrechnungstakt gerundete Dauer; null, solange die Stoppuhr läuft.</param>
/// <param name="Verrechnet">Eigene Rechnungsnummer oder DoubleOut-Rechnung, der die Stunden zugeordnet sind.</param>
public sealed record Zeitposten(int Id, int? KundeId, string Kunde, string Taetigkeit, DateOnly Datum, int? Minuten, string? Verrechnet)
{
    public Zeitstand Stand => Minuten is null ? Zeitstand.Laeuft
        : KundeId is null ? Zeitstand.Intern
        : Verrechnet is not null ? Zeitstand.Verrechnet
        : Zeitstand.Offen;
}

/// <summary>Rundung und Umrechnung von Arbeitszeit.</summary>
public static class Zeiterfassung
{
    /// <summary>
    /// Rundet eine Dauer auf den Abrechnungstakt: jede angefangene Einheit zählt ganz (z. B. 16 Min. bei 15er-Takt = 30 Min.).
    /// Unter einer Minute zählt nichts. Takt 1 = minutengenau.
    /// </summary>
    public static int Runden(TimeSpan dauer, int taktMinuten)
    {
        if (taktMinuten < 1) throw new ArgumentOutOfRangeException(nameof(taktMinuten), "Der Takt muss mindestens 1 Minute sein.");
        var minuten = (int)Math.Floor(dauer.TotalMinutes);
        if (minuten <= 0) return 0;
        return (minuten + taktMinuten - 1) / taktMinuten * taktMinuten;
    }

    /// <summary>Minuten als Stunden mit 2 Nachkommastellen (z. B. 45 → 0,75).</summary>
    public static decimal Stunden(int minuten) => Math.Round(minuten / 60m, 2, MidpointRounding.AwayFromZero);

    /// <summary>Montag der Woche (Österreich: Woche beginnt am Montag).</summary>
    public static DateOnly Wochenbeginn(DateOnly tag) => tag.AddDays(-(((int)tag.DayOfWeek + 6) % 7));
}

/// <summary>Summen je Kunde für die Seitenleiste „Je Kunde im Monat“.</summary>
public sealed record Kundenstunden(int? KundeId, string Kunde, int MinutenOffen, int MinutenVerrechnet, decimal? Stundensatz)
{
    public int MinutenGesamt => MinutenOffen + MinutenVerrechnet;
    public decimal? BetragOffen => Stundensatz is { } s ? Geld.Runden(Zeiterfassung.Stunden(MinutenOffen) * s) : null;
}

/// <summary>Kennzahlen der Arbeitszeit-Seite.</summary>
public sealed record Zeitkennzahlen(int MinutenWoche, int MinutenMonat, int MinutenMonatIntern, int MinutenOffen, decimal BetragOffen);

public static class Zeitauswertung
{
    /// <summary>Kennzahlen für <paramref name="heute"/>: diese Woche, dieser Monat, alles noch offen (unabhängig vom Monat).</summary>
    public static Zeitkennzahlen Kennzahlen(IEnumerable<Zeitposten> posten, DateOnly heute, IReadOnlyDictionary<int, decimal> stundensaetze)
    {
        var liste = posten.Where(p => p.Minuten is not null).ToList();
        var woche = Zeiterfassung.Wochenbeginn(heute);
        var offen = liste.Where(p => p.Stand == Zeitstand.Offen).ToList();
        var betrag = offen.GroupBy(p => p.KundeId!.Value)
            .Sum(g => stundensaetze.TryGetValue(g.Key, out var s) ? Geld.Runden(Zeiterfassung.Stunden(g.Sum(p => p.Minuten!.Value)) * s) : 0m);
        return new Zeitkennzahlen(
            liste.Where(p => p.Datum >= woche && p.Datum <= heute).Sum(p => p.Minuten!.Value),
            liste.Where(p => ImMonat(p.Datum, heute)).Sum(p => p.Minuten!.Value),
            liste.Where(p => ImMonat(p.Datum, heute) && p.Stand == Zeitstand.Intern).Sum(p => p.Minuten!.Value),
            offen.Sum(p => p.Minuten!.Value),
            betrag);
    }

    /// <summary>Stunden je Kunde im Monat von <paramref name="monat"/>; Kunden ohne Stunden fehlen, „Intern“ steht am Ende.</summary>
    public static IReadOnlyList<Kundenstunden> JeKunde(IEnumerable<Zeitposten> posten, DateOnly monat, IReadOnlyDictionary<int, decimal> stundensaetze) =>
        posten.Where(p => p.Minuten is not null && ImMonat(p.Datum, monat))
            .GroupBy(p => (p.KundeId, p.Kunde))
            .Select(g => new Kundenstunden(g.Key.KundeId, g.Key.Kunde,
                g.Where(p => p.Stand == Zeitstand.Offen).Sum(p => p.Minuten!.Value),
                g.Where(p => p.Stand == Zeitstand.Verrechnet).Sum(p => p.Minuten!.Value) + g.Where(p => p.Stand == Zeitstand.Intern).Sum(p => p.Minuten!.Value),
                g.Key.KundeId is { } id && stundensaetze.TryGetValue(id, out var s) ? s : null))
            .OrderBy(k => k.KundeId is null).ThenByDescending(k => k.MinutenGesamt).ThenBy(k => k.Kunde)
            .ToList();

    private static bool ImMonat(DateOnly d, DateOnly monat) => d.Year == monat.Year && d.Month == monat.Month;
}
