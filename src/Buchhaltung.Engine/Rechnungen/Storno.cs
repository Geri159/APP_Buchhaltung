namespace Buchhaltung.Engine.Rechnungen;

/// <summary>
/// Korrekturen ausgestellter Rechnungen. Eine Rechnung wird nie geändert oder gelöscht: Eine Stornorechnung hebt sie ganz auf
/// (gleiche Positionen mit negativer Menge), eine Gutschrift mindert sie um einzelne Beträge. Beide verweisen auf die Ursprungsrechnung.
/// </summary>
public static class Storno
{
    public static Rechnungsinhalt Stornorechnung(Rechnungsinhalt ursprung, DateOnly datum)
    {
        if (ursprung.Art != Rechnungsart.Rechnung || ursprung.Nummer is null)
            throw new InvalidOperationException("Nur eine ausgestellte Rechnung kann storniert werden.");
        return ursprung with
        {
            Art = Rechnungsart.Storno,
            Nummer = null,
            Rechnungsdatum = datum,
            ZahlungszielTage = 0,
            Positionen = ursprung.Positionen.Select(p => p with { Menge = -p.Menge, ZeiteintragIds = null }).ToList(),
            Schlusstext = $"Storno der Rechnung {ursprung.Nummer} vom {ursprung.Rechnungsdatum:dd.MM.yyyy}.",
            BezugNummer = ursprung.Nummer,
        };
    }

    public static Rechnungsinhalt Gutschrift(Rechnungsinhalt ursprung, DateOnly datum, string text, decimal betrag)
    {
        if (ursprung.Art != Rechnungsart.Rechnung || ursprung.Nummer is null)
            throw new InvalidOperationException("Eine Gutschrift braucht eine ausgestellte Rechnung.");
        if (betrag <= 0 || betrag > ursprung.Summe)
            throw new ArgumentOutOfRangeException(nameof(betrag), "Die Gutschrift muss größer als 0 und höchstens so hoch wie die Rechnung sein.");
        return ursprung with
        {
            Art = Rechnungsart.Gutschrift,
            Nummer = null,
            Rechnungsdatum = datum,
            ZahlungszielTage = 0,
            Positionen = [new Rechnungsposition(text, -1, "Pauschale", Geld.Runden(betrag))],
            Schlusstext = $"Gutschrift zur Rechnung {ursprung.Nummer} vom {ursprung.Rechnungsdatum:dd.MM.yyyy}.",
            BezugNummer = ursprung.Nummer,
        };
    }
}
