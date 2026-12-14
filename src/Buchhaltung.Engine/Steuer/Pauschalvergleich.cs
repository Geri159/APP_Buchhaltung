using Buchhaltung.Engine.Grenzwerte;

namespace Buchhaltung.Engine.Steuer;

/// <summary>Art der Gewinnermittlung im Vergleich.</summary>
public enum Gewinnermittlung
{
    /// <summary>Einnahmen-Ausgaben-Rechnung mit den gebuchten Ausgaben (samt AfA und Kilometergeld).</summary>
    EchteAusgaben,
    /// <summary>Kleinunternehmerpauschalierung, EStG § 17 Abs. 3a.</summary>
    Kleinunternehmerpauschalierung,
    /// <summary>Basispauschalierung, EStG § 17 Abs. 1.</summary>
    Basispauschalierung,
}

/// <summary>Sätze, Höchstbeträge und Grenzen der Pauschalierungen eines Jahres, alle aus „Grenzwerte je Jahr“.</summary>
public sealed record Pauschalsaetze(
    decimal KuSatzDienstleistung, decimal KuHoechstDienstleistung, decimal KuSatzSonst, decimal KuHoechstSonst,
    decimal KuUmsatzgrenze, decimal KuToleranz, decimal BasisSatz, decimal BasisHoechst, decimal BasisUmsatzgrenze)
{
    public static Pauschalsaetze Aus(Jahresgrenzwerte g) => new(
        g[GrenzwertArt.KleinunternehmerpauschalierungDienstleistung], g[GrenzwertArt.KleinunternehmerpauschalierungDienstleistungHoechst],
        g[GrenzwertArt.KleinunternehmerpauschalierungSonst], g[GrenzwertArt.KleinunternehmerpauschalierungSonstHoechst],
        g[GrenzwertArt.Kleinunternehmergrenze], g[GrenzwertArt.KleinunternehmerToleranz],
        g[GrenzwertArt.Basispauschalierung], g[GrenzwertArt.BasispauschalierungHoechst], g[GrenzwertArt.BasispauschalierungUmsatzgrenze]);

    /// <summary>Grenzwerte, die der Vergleich verwendet.</summary>
    public static readonly IReadOnlyList<GrenzwertArt> Arten =
    [
        GrenzwertArt.KleinunternehmerpauschalierungDienstleistung, GrenzwertArt.KleinunternehmerpauschalierungDienstleistungHoechst,
        GrenzwertArt.KleinunternehmerpauschalierungSonst, GrenzwertArt.KleinunternehmerpauschalierungSonstHoechst,
        GrenzwertArt.Kleinunternehmergrenze, GrenzwertArt.KleinunternehmerToleranz,
        GrenzwertArt.Basispauschalierung, GrenzwertArt.BasispauschalierungHoechst, GrenzwertArt.BasispauschalierungUmsatzgrenze,
    ];
}

/// <summary>Zahlen des Jahres, auf denen der Vergleich aufbaut (im laufenden Jahr hochgerechnet).</summary>
/// <param name="Umsatz">Betriebseinnahmen des Jahres (Kleinunternehmer: ohne Umsatzsteuer).</param>
/// <param name="Gewinn">Gewinn mit den echten Ausgaben (Einnahmen − Ausgaben − AfA).</param>
/// <param name="SvsBezahlt">Im Jahr bezahlte SVS-Beiträge; sind in den echten Ausgaben enthalten und bei jeder Pauschalierung zusätzlich abziehbar.</param>
/// <param name="Wareneinkauf">Ausgaben der Kategorie „Wareneinkauf“; bei der Basispauschalierung zusätzlich abziehbar.</param>
/// <param name="Kilometergeld">Ausgaben der Kategorie „Fahrt“ (nur zur Anzeige; mit jeder Pauschale abgegolten).</param>
/// <param name="Vorjahresumsatz">Umsatz des Vorjahres (für die Grenze der Basispauschalierung); null = unbekannt, dann zählt der Umsatz.</param>
public sealed record Vergleichsbasis(decimal Umsatz, decimal Gewinn, decimal SvsBezahlt, decimal Wareneinkauf, decimal Kilometergeld, decimal? Vorjahresumsatz = null)
{
    /// <summary>Alle echten Ausgaben samt AfA.</summary>
    public decimal Ausgaben => Geld.Runden(Umsatz - Gewinn);

    /// <summary>Echte Ausgaben ohne SVS-Beiträge (die zählen bei allen Varianten gleich).</summary>
    public decimal AusgabenOhneSvs => Geld.Runden(Ausgaben - SvsBezahlt);
}

/// <summary>Eine Variante mit Gewinn, SVS und ESt.</summary>
/// <param name="Moeglich">Die Voraussetzungen (Umsatzgrenzen) sind erfüllt.</param>
/// <param name="Hinweis">Warum nicht möglich, oder was zu beachten ist.</param>
/// <param name="Satz">Pauschalsatz in Prozent (0 bei echten Ausgaben).</param>
/// <param name="Pauschale">Pauschale Betriebsausgaben (0 bei echten Ausgaben).</param>
/// <param name="Gedeckelt">Die Pauschale ist auf den Höchstbetrag begrenzt.</param>
/// <param name="Zusaetzlich">Neben der Pauschale abziehbar (SVS, bei der Basispauschalierung auch Wareneinkauf).</param>
/// <param name="AusgabenGrenze">Echte Ausgaben ohne SVS, bis zu denen die Pauschalierung günstiger ist (null bei echten Ausgaben).</param>
public sealed record Variante(Gewinnermittlung Art, bool Moeglich, string? Hinweis, decimal Satz, decimal Pauschale, bool Gedeckelt,
    decimal Zusaetzlich, decimal Gewinn, Vorschau Vorschau, decimal? AusgabenGrenze)
{
    /// <summary>SVS-Beiträge des Jahres samt Zuschlag plus ESt, soweit sie durch den Betrieb entsteht.</summary>
    public decimal Belastung => Geld.Runden(Vorschau.Svs.Summe + Vorschau.Svs.Zuschlag + Vorschau.Est.Zusatz);

    /// <summary>Was nach SVS und ESt vom Umsatz übrig bleibt, abzüglich der echten Ausgaben (die zahlt man in jeder Variante).</summary>
    public decimal Netto(Vergleichsbasis b) => Geld.Runden(b.Umsatz - (b.Ausgaben - b.SvsBezahlt) - Belastung);
}

/// <summary>Ergebnis: alle Varianten, die günstigste mögliche und was sie gegenüber den echten Ausgaben spart.</summary>
public sealed record Pauschalergebnis(Vergleichsbasis Basis, bool Dienstleistung, IReadOnlyList<Variante> Varianten, Gewinnermittlung Guenstigste, decimal Ersparnis)
{
    public Variante this[Gewinnermittlung art] => Varianten.Single(v => v.Art == art);
}

/// <summary>
/// Vergleich der Gewinnermittlung mit echten Ausgaben gegen Kleinunternehmer- und Basispauschalierung. Nur eine Vorschau, ändert keine
/// Buchung. Annahmen [prüfen]: Mit der Pauschale sind alle Ausgaben samt AfA und Kilometergeld abgegolten; zusätzlich abziehbar sind die
/// SVS-Beiträge, bei der Basispauschalierung auch der Wareneinkauf (Löhne, Fremdleistungen, Reisekosten sind nicht gerechnet). Der
/// Grundfreibetrag steht in jeder Variante zu. Arbeitsplatzpauschale, Öffi-Ticket und Kostenersätze sind nicht gerechnet. Die
/// Belastung vergleicht SVS-Beiträge und ESt; da beide nur vom Gewinn abhängen, ist eine Pauschalierung genau dann günstiger, wenn
/// ihr Gewinn niedriger ist. Keine Steuerberatung.
/// </summary>
public static class Pauschalvergleich
{
    public static decimal Pauschale(decimal umsatz, decimal satz, decimal hoechst) =>
        umsatz <= 0 ? 0m : Geld.Runden(Math.Min(umsatz * satz / 100m, hoechst));

    /// <param name="dienstleistung">Der Betrieb ist ein Dienstleistungsbetrieb nach der Verordnung (niedrigerer Satz) [prüfen].</param>
    public static Pauschalergebnis Rechnen(Vergleichsbasis b, bool dienstleistung, Pauschalsaetze p, Steuereingaben e, Steuersaetze s, int unfallMonate, int restMonate)
    {
        Vorschau Rechne(decimal gewinn) => Steuervorschau.Rechnen(gewinn, b.SvsBezahlt, unfallMonate, e, s, restMonate, b.Umsatz);

        var echt = new Variante(Gewinnermittlung.EchteAusgaben, true, null, 0m, 0m, false, 0m, Geld.Runden(b.Gewinn), Rechne(b.Gewinn), null);

        // Kleinunternehmerpauschalierung: Umsatzsteuerbefreiung muss anwendbar sein; bis zur Toleranzgrenze noch im Jahr [prüfen].
        var kuSatz = dienstleistung ? p.KuSatzDienstleistung : p.KuSatzSonst;
        var kuHoechst = dienstleistung ? p.KuHoechstDienstleistung : p.KuHoechstSonst;
        var kuPauschale = Pauschale(b.Umsatz, kuSatz, kuHoechst);
        var kuGewinn = Geld.Runden(b.Umsatz - kuPauschale - b.SvsBezahlt);
        var kuMoeglich = b.Umsatz <= p.KuToleranz;
        var kuHinweis = !kuMoeglich ? $"Nicht möglich: Umsatz über {Geld.Runden(p.KuToleranz):N2} €."
            : b.Umsatz > p.KuUmsatzgrenze ? "Umsatz über der Kleinunternehmergrenze, aber in der Toleranz: im Folgejahr nicht mehr möglich [prüfen]."
            : null;
        var ku = new Variante(Gewinnermittlung.Kleinunternehmerpauschalierung, kuMoeglich, kuHinweis, kuSatz, kuPauschale,
            b.Umsatz * kuSatz / 100m > kuHoechst, b.SvsBezahlt, kuGewinn, Rechne(kuGewinn), kuPauschale);

        // Basispauschalierung: maßgeblich ist der Vorjahresumsatz [prüfen].
        var basisPauschale = Pauschale(b.Umsatz, p.BasisSatz, p.BasisHoechst);
        var basisZusatz = Geld.Runden(b.SvsBezahlt + b.Wareneinkauf);
        var basisGewinn = Geld.Runden(b.Umsatz - basisPauschale - basisZusatz);
        var massgeblich = b.Vorjahresumsatz ?? b.Umsatz;
        var basisMoeglich = massgeblich <= p.BasisUmsatzgrenze;
        var basis = new Variante(Gewinnermittlung.Basispauschalierung, basisMoeglich,
            basisMoeglich ? null : $"Nicht möglich: {(b.Vorjahresumsatz is null ? "Umsatz" : "Vorjahresumsatz")} über {Geld.Runden(p.BasisUmsatzgrenze):N2} €.",
            p.BasisSatz, basisPauschale, b.Umsatz * p.BasisSatz / 100m > p.BasisHoechst, basisZusatz, basisGewinn, Rechne(basisGewinn),
            Geld.Runden(basisPauschale + b.Wareneinkauf));

        var alle = new List<Variante> { echt, ku, basis };
        // Bei gleicher Belastung bleibt es bei den echten Ausgaben (kein Wechsel ohne Vorteil).
        var beste = alle.Where(v => v.Moeglich).OrderBy(v => v.Belastung).ThenBy(v => v.Art).First();
        return new Pauschalergebnis(b, dienstleistung, alle, beste.Art, Geld.Runden(echt.Belastung - beste.Belastung));
    }
}
