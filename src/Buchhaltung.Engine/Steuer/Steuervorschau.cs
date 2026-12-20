using Buchhaltung.Engine.Grenzwerte;

namespace Buchhaltung.Engine.Steuer;

/// <summary>Eine Stufe des Einkommensteuertarifs: bis <see cref="Bis"/> Euro gilt <see cref="Satz"/> Prozent (null = ohne Obergrenze).</summary>
public sealed record Tarifstufe(decimal? Bis, decimal Satz);

/// <summary>Sätze und Grenzen eines Jahres für die Vorschau, alle aus „Grenzwerte je Jahr“.</summary>
public sealed record Steuersaetze(
    IReadOnlyList<Tarifstufe> Tarif, decimal GewinnfreibetragGrenze, decimal GewinnfreibetragSatz, decimal Veranlagungsfreibetrag,
    decimal SvsVersicherungsgrenze, decimal SvsSatzKv, decimal SvsSatzPv, decimal SvsSatzVorsorge, decimal SvsUnfallMonat,
    decimal SvsHoechstbeitragsgrundlage, decimal SvsZuschlagProzent, decimal SvsAusnahmeUmsatzgrenze = 0)
{
    /// <summary>Liest die Sätze aus den Grenzwerten des Jahres.</summary>
    public static Steuersaetze Aus(Jahresgrenzwerte g)
    {
        var grenzen = new[] { GrenzwertArt.EstStufe1Bis, GrenzwertArt.EstStufe2Bis, GrenzwertArt.EstStufe3Bis, GrenzwertArt.EstStufe4Bis,
            GrenzwertArt.EstStufe5Bis, GrenzwertArt.EstStufe6Bis };
        var saetze = new[] { GrenzwertArt.EstSatz1, GrenzwertArt.EstSatz2, GrenzwertArt.EstSatz3, GrenzwertArt.EstSatz4, GrenzwertArt.EstSatz5,
            GrenzwertArt.EstSatz6, GrenzwertArt.EstSatz7 };
        var tarif = grenzen.Select((a, i) => new Tarifstufe(g[a], g[saetze[i]])).Append(new Tarifstufe(null, g[saetze[6]])).ToList();
        return new Steuersaetze(tarif, g[GrenzwertArt.GewinnfreibetragGrenze], g[GrenzwertArt.GewinnfreibetragSatz], g[GrenzwertArt.Veranlagungsfreibetrag],
            g[GrenzwertArt.SvsVersicherungsgrenze], g[GrenzwertArt.SvsSatzKv], g[GrenzwertArt.SvsSatzPv], g[GrenzwertArt.SvsSatzVorsorge],
            g[GrenzwertArt.SvsUnfallMonat], g[GrenzwertArt.SvsHoechstbeitragsgrundlage], g[GrenzwertArt.SvsZuschlagProzent],
            g[GrenzwertArt.SvsAusnahmeUmsatzgrenze]);
    }
}

/// <summary>Eigene Angaben je Jahr für die Vorschau.</summary>
/// <param name="Lohn">Steuerpflichtige Bezüge aus der Anstellung im Jahr (Lohnzettel, Kennzahl 245), 0 = keine Anstellung.</param>
/// <param name="EstVorauszahlungen">Für das Jahr vorgeschriebene ESt-Vorauszahlungen.</param>
/// <param name="SvsNachzahlungAbziehen">Die voraussichtliche SVS-Nachzahlung schon im Jahr als Ausgabe ansetzen [prüfen].</param>
/// <param name="Ueberschreitungserklaerung">Die Überschreitungserklärung an die SVS ist abgegeben.</param>
/// <param name="Dienstleistungsbetrieb">Der Betrieb zählt als Dienstleistungsbetrieb (Kleinunternehmerpauschale mit dem niedrigeren Satz) [prüfen].</param>
/// <param name="Methode">Für das Jahr gewählte Gewinnermittlung; die Vorschau rechnet damit.</param>
/// <param name="Zurueckgelegt">Für das Jahr schon zur Seite gelegt (z. B. auf ein Sparkonto); senkt den Betrag je Monat.</param>
public sealed record Steuereingaben(decimal Lohn = 0, decimal EstVorauszahlungen = 0, bool SvsNachzahlungAbziehen = false, bool Ueberschreitungserklaerung = false,
    bool Dienstleistungsbetrieb = true, Gewinnermittlung Methode = Gewinnermittlung.EchteAusgaben, decimal Zurueckgelegt = 0);

/// <summary>SVS-Beiträge des Jahres nach GSVG.</summary>
/// <param name="Pflicht">Beitragsgrundlage über der Versicherungsgrenze: Kranken- und Pensionsversicherung und Vorsorge sind zu zahlen.</param>
/// <param name="Zuschlag">Zuschlag auf die Nachzahlung, wenn keine Überschreitungserklärung abgegeben wurde.</param>
/// <param name="UeberUmsatzgrenze">Pflicht, weil der Umsatz über der Umsatzgrenze der Kleinunternehmer-Ausnahme liegt.</param>
public sealed record SvsVorschau(bool Pflicht, decimal Beitragsgrundlage, decimal Kv, decimal Pv, decimal Vorsorge, decimal Unfall, int UnfallMonate,
    decimal Bezahlt, decimal Zuschlag, bool UeberUmsatzgrenze = false)
{
    public decimal Summe => Kv + Pv + Vorsorge + Unfall;
    public decimal Nachzahlung => Math.Max(0m, Geld.Runden(Summe - Bezahlt));
}

/// <summary>Einkommensteuer des Jahres, soweit sie durch den Betrieb entsteht.</summary>
/// <param name="Zusatz">ESt auf Lohn + Gewinn minus ESt auf den Lohn allein (negativ: Verlust senkt die Lohnsteuer).</param>
public sealed record EstVorschau(decimal Gewinn, decimal SvsAbzug, decimal Gewinnfreibetrag, decimal SteuerpflichtigerGewinn, decimal Veranlagungsfreibetrag,
    decimal Lohn, decimal EstGesamt, decimal EstLohn, decimal Zusatz, decimal Vorauszahlungen, decimal Grenzsteuersatz)
{
    public decimal Nachzahlung => Geld.Runden(Zusatz - Vorauszahlungen);
}

/// <summary>Ergebnis der Vorschau.</summary>
/// <param name="Ruecklage">Was bis zum Bescheid voraussichtlich nachzuzahlen ist (SVS + ESt, nur positive Teile).</param>
/// <param name="RuecklageJeMonat">
/// Was nach dem schon Zurückgelegten noch fehlt, aufgeteilt auf die restlichen Monate des Jahres (null, wenn das Jahr vorbei ist).
/// </param>
/// <param name="Zurueckgelegt">Für das Jahr schon zur Seite gelegt (eigene Angabe).</param>
public sealed record Vorschau(SvsVorschau Svs, EstVorschau Est, decimal Ruecklage, decimal? RuecklageJeMonat, decimal Zurueckgelegt = 0)
{
    /// <summary>Anteil der SVS an der Rücklage: Nachzahlung und, ohne Überschreitungserklärung, der Zuschlag.</summary>
    public decimal RuecklageSvs => Geld.Runden(Svs.Nachzahlung + Svs.Zuschlag);

    /// <summary>Anteil der Einkommensteuer an der Rücklage (eine Gutschrift zählt als 0).</summary>
    public decimal RuecklageEst => Math.Max(0m, Est.Nachzahlung);

    /// <summary>Was nach dem schon Zurückgelegten noch fehlt (nie unter 0).</summary>
    public decimal RuecklageOffen => Math.Max(0m, Geld.Runden(Ruecklage - Zurueckgelegt));

    /// <summary>Zurückgelegter Anteil der Rücklage, 0–1 (1, wenn keine Rücklage nötig ist).</summary>
    public decimal RuecklageAnteil => Ruecklage <= 0 ? 1m : Math.Min(1m, Math.Max(0m, Zurueckgelegt) / Ruecklage);
}

/// <summary>
/// Schätzung von SVS-Beiträgen und Einkommensteuer aus dem hochgerechneten Gewinn. Alle Sätze und Grenzen kommen aus der Tabelle
/// „Grenzwerte je Jahr“. Vereinfachungen [prüfen]: Beitragsgrundlage = Gewinn + im Jahr bezahlte SVS-Beiträge (Hinzurechnung), keine
/// Mehrfachversicherung mit der Anstellung (gemeinsame Höchstbeitragsgrundlage), Absetzbeträge der Anstellung bleiben gleich und fallen
/// heraus, kein investitionsbedingter Gewinnfreibetrag. Keine Steuerberatung.
/// </summary>
public static class Steuervorschau
{
    /// <summary>Einkommensteuer nach Tarif, auf 2 Stellen gerundet. Einkommen unter 0 zählt als 0.</summary>
    public static decimal Tarif(decimal einkommen, IReadOnlyList<Tarifstufe> tarif)
    {
        Pruefen(tarif);
        var steuer = 0m;
        var unten = 0m;
        foreach (var s in tarif)
        {
            if (einkommen <= unten) break;
            var oben = s.Bis is { } b ? Math.Min(einkommen, b) : einkommen;
            steuer += (oben - unten) * s.Satz / 100m;
            unten = s.Bis ?? einkommen;
        }
        return Geld.Runden(steuer);
    }

    /// <summary>Satz der Stufe, in die der letzte Euro fällt.</summary>
    public static decimal Grenzsteuersatz(decimal einkommen, IReadOnlyList<Tarifstufe> tarif)
    {
        Pruefen(tarif);
        foreach (var s in tarif)
            if (s.Bis is not { } b || einkommen <= b) return s.Satz;
        return tarif[^1].Satz;
    }

    /// <summary>
    /// Veranlagungsfreibetrag neben einer Anstellung: Andere Einkünfte bis zum Freibetrag bleiben steuerfrei, darüber wird er bis zum
    /// doppelten Betrag eingeschliffen [prüfen].
    /// </summary>
    public static decimal VeranlagungsfreibetragAbzug(decimal andereEinkuenfte, decimal freibetrag, bool angestellt)
    {
        if (!angestellt || andereEinkuenfte <= 0 || freibetrag <= 0) return 0m;
        if (andereEinkuenfte <= freibetrag) return andereEinkuenfte;
        return Math.Max(0m, 2 * freibetrag - andereEinkuenfte);
    }

    /// <summary>Grundfreibetrag des Gewinnfreibetrags (ohne investitionsbedingten Teil).</summary>
    public static decimal Gewinnfreibetrag(decimal gewinn, decimal grenze, decimal satz) =>
        gewinn <= 0 ? 0m : Geld.Runden(Math.Min(gewinn, grenze) * satz / 100m);

    /// <param name="svsBezahlt">Im Jahr bezahlte SVS-Beiträge (Ausgaben der Kategorie SVS); sind im Gewinn schon abgezogen.</param>
    /// <param name="unfallMonate">Monate mit Gewerbeberechtigung im Jahr (Unfallversicherung).</param>
    /// <param name="umsatz">Umsatz im Jahr; über der Umsatzgrenze der Kleinunternehmer-Ausnahme (wenn gesetzt) gilt die Pflicht auch bei kleinem Gewinn.</param>
    public static SvsVorschau Svs(decimal gewinn, decimal svsBezahlt, int unfallMonate, Steuersaetze s, bool ueberschreitungserklaerung, decimal umsatz = 0)
    {
        var grundlage = Geld.Runden(Math.Min(Math.Max(0m, gewinn + svsBezahlt), s.SvsHoechstbeitragsgrundlage));
        var umsatzZuHoch = s.SvsAusnahmeUmsatzgrenze > 0 && umsatz > s.SvsAusnahmeUmsatzgrenze;
        var pflicht = grundlage > s.SvsVersicherungsgrenze || umsatzZuHoch;
        decimal Teil(decimal satz) => pflicht ? Geld.Runden(grundlage * satz / 100m) : 0m;
        var monate = Math.Clamp(unfallMonate, 0, 12);
        var v = new SvsVorschau(pflicht, grundlage, Teil(s.SvsSatzKv), Teil(s.SvsSatzPv), Teil(s.SvsSatzVorsorge), Geld.Runden(monate * s.SvsUnfallMonat), monate,
            Geld.Runden(svsBezahlt), 0m, umsatzZuHoch && grundlage <= s.SvsVersicherungsgrenze);
        return pflicht && !ueberschreitungserklaerung ? v with { Zuschlag = Geld.Runden(v.Nachzahlung * s.SvsZuschlagProzent / 100m) } : v;
    }

    public static EstVorschau Est(decimal gewinn, decimal svsAbzug, Steuereingaben e, Steuersaetze s)
    {
        var g = Geld.Runden(gewinn - svsAbzug);
        var gfb = Gewinnfreibetrag(g, s.GewinnfreibetragGrenze, s.GewinnfreibetragSatz);
        var stpfl = g - gfb;
        var vfb = VeranlagungsfreibetragAbzug(stpfl, s.Veranlagungsfreibetrag, e.Lohn > 0);
        var lohn = Math.Max(0m, e.Lohn);
        var gesamt = Tarif(lohn + stpfl - vfb, s.Tarif);
        var nurLohn = Tarif(lohn, s.Tarif);
        return new EstVorschau(Geld.Runden(gewinn), Geld.Runden(svsAbzug), gfb, stpfl, vfb, lohn, gesamt, nurLohn, gesamt - nurLohn,
            Geld.Runden(e.EstVorauszahlungen), Grenzsteuersatz(lohn + stpfl - vfb, s.Tarif));
    }

    /// <param name="restMonate">Monate bis Jahresende einschließlich des laufenden; 0 = Jahr vorbei.</param>
    /// <param name="umsatz">Umsatz im Jahr (für die Umsatzgrenze der SVS-Ausnahme).</param>
    public static Vorschau Rechnen(decimal gewinn, decimal svsBezahlt, int unfallMonate, Steuereingaben e, Steuersaetze s, int restMonate, decimal umsatz = 0)
    {
        var svs = Svs(gewinn, svsBezahlt, unfallMonate, s, e.Ueberschreitungserklaerung, umsatz);
        var est = Est(gewinn, e.SvsNachzahlungAbziehen ? svs.Nachzahlung : 0m, e, s);
        var ruecklage = Geld.Runden(svs.Nachzahlung + svs.Zuschlag + Math.Max(0m, est.Nachzahlung));
        var offen = Math.Max(0m, Geld.Runden(ruecklage - Math.Max(0m, e.Zurueckgelegt)));
        return new Vorschau(svs, est, ruecklage, restMonate > 0 ? Geld.Runden(offen / restMonate) : null, Geld.Runden(Math.Max(0m, e.Zurueckgelegt)));
    }

    /// <summary>Monate mit Gewerbeberechtigung im Jahr: ab dem Monat des Beginns, sonst alle 12 (vor dem Beginn 0).</summary>
    public static int Monate(int jahr, DateOnly? beginn)
    {
        if (beginn is not { } b) return 12;
        if (b.Year > jahr) return 0;
        return b.Year < jahr ? 12 : 13 - b.Month;
    }

    private static void Pruefen(IReadOnlyList<Tarifstufe> tarif)
    {
        if (tarif.Count == 0 || tarif[^1].Bis is not null) throw new ArgumentException("Der Tarif braucht eine letzte Stufe ohne Obergrenze.", nameof(tarif));
        for (var i = 1; i < tarif.Count - 1; i++)
            if (tarif[i].Bis <= tarif[i - 1].Bis)
                throw new InvalidOperationException("Die Grenzen des ESt-Tarifs müssen aufsteigen. Bitte unter „Grenzwerte je Jahr“ prüfen.");
    }
}
