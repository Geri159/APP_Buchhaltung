namespace Buchhaltung.Engine.Grenzwerte;

/// <summary>
/// Die Arten von Grenzwerten und Sätzen, die je Jahr in der Datenbank stehen. Die Zahlen selbst stehen nie im Code,
/// sondern in der Tabelle je Jahr; ein neues Jahr bekommt Vorschlagswerte aus dem Vorjahr bzw. aus der Vorlage.
/// </summary>
public enum GrenzwertArt
{
    /// <summary>Umsatzgrenze für die Kleinunternehmerbefreiung (Euro).</summary>
    Kleinunternehmergrenze,
    /// <summary>Toleranzgrenze, ab der die Befreiung sofort endet (Euro) [prüfen].</summary>
    KleinunternehmerToleranz,
    /// <summary>Grenze für geringwertige Wirtschaftsgüter (Euro, Anschaffungskosten).</summary>
    GwgGrenze,
    /// <summary>SVS-Versicherungsgrenze: Gewinn im Jahr, ab dem die Pflichtversicherung greift (Euro) [prüfen].</summary>
    SvsVersicherungsgrenze,
    /// <summary>Satz der Basispauschalierung (Prozent) [prüfen].</summary>
    Basispauschalierung,
    /// <summary>Satz der Kleinunternehmerpauschalierung für Dienstleistungsbetriebe (Prozent) [prüfen].</summary>
    KleinunternehmerpauschalierungDienstleistung,
    /// <summary>Satz der Kleinunternehmerpauschalierung für andere Betriebe (Prozent) [prüfen].</summary>
    KleinunternehmerpauschalierungSonst,
    /// <summary>Ampel wird gelb ab diesem Prozentsatz der Grenze (Einstellung).</summary>
    AmpelGelbProzent,
    /// <summary>Ampel wird rot ab diesem Prozentsatz der Grenze (Einstellung).</summary>
    AmpelRotProzent,
}

/// <summary>Ein Grenzwert eines Jahres. Nur bestätigte Werte gelten als geprüft; Vorschläge zeigt die App mit „[prüfen]“.</summary>
public sealed record Grenzwert(int Jahr, GrenzwertArt Art, decimal Wert, bool Bestaetigt);

/// <summary>Ein Eintrag der Vorlage (Vorschlagswert für Jahre ohne Vorjahreswert).</summary>
public sealed record GrenzwertVorlage(GrenzwertArt Art, decimal Wert);

/// <summary>Alle Grenzwerte eines Jahres.</summary>
public sealed class Jahresgrenzwerte
{
    private readonly Dictionary<GrenzwertArt, Grenzwert> _werte;

    public Jahresgrenzwerte(int jahr, IEnumerable<Grenzwert> werte)
    {
        Jahr = jahr;
        _werte = new();
        foreach (var w in werte)
        {
            if (w.Jahr != jahr)
                throw new ArgumentException($"Grenzwert {w.Art} gehört zu {w.Jahr}, nicht zu {jahr}.", nameof(werte));
            if (!_werte.TryAdd(w.Art, w))
                throw new ArgumentException($"Grenzwert {w.Art} ist für {jahr} doppelt angegeben.", nameof(werte));
        }
    }

    public int Jahr { get; }

    public IReadOnlyCollection<Grenzwert> Alle => _werte.Values;

    /// <summary>Wert der Art; fehlt er, ist das ein Fehler der Daten (das Jahr wurde nicht angelegt).</summary>
    public decimal this[GrenzwertArt art] => _werte.TryGetValue(art, out var w)
        ? w.Wert
        : throw new KeyNotFoundException($"Für {Jahr} fehlt der Grenzwert {art}. Jahr in „Grenzwerte je Jahr“ anlegen.");

    public bool IstBestaetigt(GrenzwertArt art) => _werte.TryGetValue(art, out var w) && w.Bestaetigt;

    /// <summary>Arten, die noch nicht bestätigt sind (für „Zu erledigen“ in der Übersicht).</summary>
    public IReadOnlyList<GrenzwertArt> Unbestaetigt => _werte.Values.Where(w => !w.Bestaetigt).Select(w => w.Art).Order().ToList();
}

/// <summary>Legt die Grenzwerte eines neuen Jahres als Vorschläge an.</summary>
public static class GrenzwertVorschlag
{
    /// <summary>
    /// Vorschläge für <paramref name="jahr"/>: je Art der Wert des Vorjahres, sonst der Wert der Vorlage. Alle Vorschläge sind
    /// unbestätigt, auch wenn der Vorjahreswert bestätigt war (Grenzen ändern sich jährlich, z. B. die SVS-Grenze).
    /// Arten ohne Vorjahreswert und ohne Vorlage fehlen; das meldet <see cref="Fehlend"/>.
    /// </summary>
    public static IReadOnlyList<Grenzwert> Fuer(int jahr, Jahresgrenzwerte? vorjahr, IEnumerable<GrenzwertVorlage> vorlage)
    {
        if (vorjahr is not null && vorjahr.Jahr != jahr - 1)
            throw new ArgumentException($"Vorjahr muss {jahr - 1} sein, nicht {vorjahr.Jahr}.", nameof(vorjahr));

        var ausVorlage = vorlage.ToDictionary(v => v.Art, v => v.Wert);
        var ergebnis = new List<Grenzwert>();
        foreach (var art in Enum.GetValues<GrenzwertArt>())
        {
            var vorjahresWert = vorjahr?.Alle.FirstOrDefault(w => w.Art == art);
            if (vorjahresWert is not null)
                ergebnis.Add(new Grenzwert(jahr, art, vorjahresWert.Wert, Bestaetigt: false));
            else if (ausVorlage.TryGetValue(art, out var wert))
                ergebnis.Add(new Grenzwert(jahr, art, wert, Bestaetigt: false));
        }
        return ergebnis;
    }

    /// <summary>Arten, für die weder Vorjahr noch Vorlage einen Wert haben.</summary>
    public static IReadOnlyList<GrenzwertArt> Fehlend(IEnumerable<Grenzwert> werte) =>
        Enum.GetValues<GrenzwertArt>().Except(werte.Select(w => w.Art)).ToList();
}
