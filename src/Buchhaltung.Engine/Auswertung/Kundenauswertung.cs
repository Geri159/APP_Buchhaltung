using Buchhaltung.Engine.Arbeitszeit;

namespace Buchhaltung.Engine.Auswertung;

/// <summary>Eine Rechnung (eigene oder aus DoubleOut) für die Auswertung je Kunde.</summary>
/// <param name="KundeId">Kunde im Kundenstamm; null, wenn er sich nicht zuordnen lässt (dann zählt der Name).</param>
/// <param name="Betrag">Rechnungsbetrag; Gutschriften negativ.</param>
/// <param name="Storniert">Storniert oder selbst ein Storno: zählt nicht als gestellt (Rechnung und Storno heben sich auf).</param>
/// <param name="BezahltImJahr">Im ausgewerteten Jahr zugeflossen (auch für Rechnungen aus anderen Jahren).</param>
/// <param name="Offen">Heute noch offen.</param>
public sealed record Kundenrechnung(int? KundeId, string Kunde, DateOnly Rechnungsdatum, decimal Betrag, bool Storniert, decimal BezahltImJahr, decimal Offen);

/// <summary>Ein Kunde in der Auswertung.</summary>
/// <param name="Gestellt">Summe der im Jahr gestellten Rechnungen (Rechnungsdatum im Jahr, ohne Stornos, Gutschriften abgezogen).</param>
/// <param name="Zugeflossen">Im Jahr bezahlt (Zuflussprinzip, das zählt für die Steuer).</param>
/// <param name="MinutenVerrechnet">Nach Stunden verrechnete Arbeitszeit im Jahr (eigene oder DoubleOut-Rechnung).</param>
/// <param name="MinutenPauschal">Arbeitszeit in Festpreis-Paketen („pauschal / nicht verrechnen“) im Jahr.</param>
/// <param name="MinutenOffen">Erfasste, noch nicht verrechnete Arbeitszeit im Jahr.</param>
/// <param name="Stundensatz">Hinterlegter Stundensatz des Kunden.</param>
/// <param name="Anteil">Anteil an den gestellten Rechnungen aller Kunden in Prozent (1 Nachkommastelle).</param>
public sealed record Kundenzeile(int? KundeId, string Kunde, decimal Gestellt, int Rechnungen, decimal Zugeflossen, decimal Offen,
    int MinutenVerrechnet, int MinutenPauschal, int MinutenOffen, decimal? Stundensatz, decimal Anteil)
{
    /// <summary>Stunden, die durch gestellte Rechnungen abgegolten sind (verrechnet und pauschal).</summary>
    public int MinutenAbgegolten => MinutenVerrechnet + MinutenPauschal;

    public int MinutenGesamt => MinutenAbgegolten + MinutenOffen;

    /// <summary>
    /// Gestellte Rechnungen je abgegoltener Stunde (kaufmännisch auf 2 Stellen). Offene Stunden zählen nicht, sie sind noch nicht verrechnet.
    /// null ohne Stunden oder ohne Umsatz. Bei Abo-Kunden enthält der Umsatz auch Leistungen ohne Stunden (z. B. DoubleOut-Abo).
    /// </summary>
    public decimal? EffektiverStundensatz => MinutenAbgegolten > 0 && Gestellt > 0 ? Geld.Runden(Gestellt * 60m / MinutenAbgegolten) : null;

    /// <summary>Wert der offenen Stunden nach hinterlegtem Stundensatz.</summary>
    public decimal? WertOffen => Stundensatz is { } s && MinutenOffen > 0 ? Geld.Runden(Zeiterfassung.Stunden(MinutenOffen) * s) : null;

    /// <summary>Effektiver Stundensatz liegt unter dem hinterlegten: Der Kunde bekommt mehr Stunden, als er zahlt.</summary>
    public bool UnterStundensatz => EffektiverStundensatz is { } e && Stundensatz is { } s && e < s;
}

/// <summary>Ergebnis der Auswertung je Kunde für ein Jahr.</summary>
/// <param name="MinutenIntern">Interne, nicht verrechenbare Arbeitszeit im Jahr (keinem Kunden zugeordnet).</param>
public sealed record Kundenauswertungsergebnis(int Jahr, IReadOnlyList<Kundenzeile> Zeilen, int MinutenIntern)
{
    public decimal Gestellt => Geld.Runden(Zeilen.Sum(z => z.Gestellt));
    public decimal Zugeflossen => Geld.Runden(Zeilen.Sum(z => z.Zugeflossen));
    public decimal Offen => Geld.Runden(Zeilen.Sum(z => z.Offen));
    public int MinutenAbgegolten => Zeilen.Sum(z => z.MinutenAbgegolten);
    public int MinutenPauschal => Zeilen.Sum(z => z.MinutenPauschal);
    public int MinutenOffen => Zeilen.Sum(z => z.MinutenOffen);

    /// <summary>Über alle Kunden mit Stunden: deren gestellte Rechnungen je abgegoltener Stunde.</summary>
    public decimal? EffektiverStundensatz
    {
        get
        {
            var mit = Zeilen.Where(z => z.MinutenAbgegolten > 0).ToList();
            var minuten = mit.Sum(z => z.MinutenAbgegolten);
            var betrag = mit.Sum(z => z.Gestellt);
            return minuten > 0 && betrag > 0 ? Geld.Runden(betrag * 60m / minuten) : null;
        }
    }
}

/// <summary>
/// Umsatz, Stunden und effektiver Stundensatz je Kunde und Jahr. Zugeordnet wird über den Kunden im Kundenstamm, sonst über den Namen
/// (Groß-/Kleinschreibung egal). Kunden ohne Rechnung und ohne Stunden im Jahr fehlen. Nur eine Kennzahl, ändert keine Buchung.
/// </summary>
public static class Kundenauswertung
{
    /// <param name="stundensaetze">Hinterlegte Stundensätze je Kunde.</param>
    public static Kundenauswertungsergebnis Rechnen(int jahr, IEnumerable<Kundenrechnung> rechnungen, IEnumerable<Zeitposten> zeiten,
        IReadOnlyDictionary<int, decimal> stundensaetze)
    {
        var gruppen = new Dictionary<string, Sammler>();
        Sammler Gruppe(int? id, string name)
        {
            var schluessel = id is { } i ? $"#{i}" : "n:" + name.Trim().ToLowerInvariant();
            if (!gruppen.TryGetValue(schluessel, out var g)) gruppen[schluessel] = g = new Sammler(id, name.Trim());
            return g;
        }

        foreach (var r in rechnungen)
        {
            var imJahr = r.Rechnungsdatum.Year == jahr;
            if (!imJahr && r.BezahltImJahr == 0 && r.Offen == 0) continue;
            var g = Gruppe(r.KundeId, r.Kunde);
            if (imJahr && !r.Storniert)
            {
                g.Gestellt += r.Betrag;
                if (r.Betrag > 0) g.Rechnungen++;
            }
            g.Zugeflossen += r.BezahltImJahr;
            g.Offen += Math.Max(0m, r.Offen);
        }

        var intern = 0;
        foreach (var z in zeiten.Where(z => z.Minuten is > 0 && z.Datum.Year == jahr))
        {
            if (z.KundeId is null) { intern += z.Minuten!.Value; continue; }
            var g = Gruppe(z.KundeId, z.Kunde);
            switch (z.Stand)
            {
                case Zeitstand.Verrechnet: g.Verrechnet += z.Minuten!.Value; break;
                case Zeitstand.Pauschal: g.Pauschal += z.Minuten!.Value; break;
                case Zeitstand.Offen: g.OffenMinuten += z.Minuten!.Value; break;
            }
        }

        var gesamt = gruppen.Values.Sum(g => Math.Max(0m, g.Gestellt));
        var zeilen = gruppen.Values
            .Where(g => g.Gestellt != 0 || g.Zugeflossen != 0 || g.Offen != 0 || g.Verrechnet + g.Pauschal + g.OffenMinuten > 0)
            .Select(g => new Kundenzeile(g.Id, g.Name, Geld.Runden(g.Gestellt), g.Rechnungen, Geld.Runden(g.Zugeflossen), Geld.Runden(g.Offen),
                g.Verrechnet, g.Pauschal, g.OffenMinuten, g.Id is { } id && stundensaetze.TryGetValue(id, out var s) ? s : null,
                gesamt > 0 ? Math.Round(Math.Max(0m, g.Gestellt) / gesamt * 100m, 1, MidpointRounding.AwayFromZero) : 0m))
            .OrderByDescending(z => z.Gestellt).ThenByDescending(z => z.MinutenGesamt).ThenBy(z => z.Kunde, StringComparer.CurrentCulture)
            .ToList();
        return new Kundenauswertungsergebnis(jahr, zeilen, intern);
    }

    private sealed class Sammler(int? id, string name)
    {
        public int? Id { get; } = id;
        public string Name { get; } = name;
        public decimal Gestellt, Zugeflossen, Offen;
        public int Rechnungen, Verrechnet, Pauschal, OffenMinuten;
    }
}
