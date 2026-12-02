using Buchhaltung.Engine.Rechnungen;

namespace Buchhaltung.Engine.Arbeitszeit;

/// <summary>Offene Stunden eines Kunden als Rechnungspositionen (eine Position je Eintrag, damit der Nachweis auf der Rechnung steht).</summary>
public static class Stundenuebernahme
{
    public static IReadOnlyList<Rechnungsposition> AlsPositionen(IEnumerable<Zeitposten> posten, int kundeId, decimal stundensatz) =>
        posten.Where(p => p.KundeId == kundeId && p.Stand == Zeitstand.Offen && p.Minuten > 0)
            .OrderBy(p => p.Datum).ThenBy(p => p.Id)
            .Select(p => new Rechnungsposition($"{p.Taetigkeit} ({p.Datum:dd.MM.})", Zeiterfassung.Stunden(p.Minuten!.Value), "Stunden", stundensatz, [p.Id]))
            .ToList();

    /// <summary>Leistungszeitraum aus den übernommenen Einträgen (frühester bis spätester Tag); null ohne Einträge.</summary>
    public static (DateOnly Von, DateOnly Bis)? Leistungszeitraum(IEnumerable<Zeitposten> posten) =>
        posten.Any() ? (posten.Min(p => p.Datum), posten.Max(p => p.Datum)) : null;
}
