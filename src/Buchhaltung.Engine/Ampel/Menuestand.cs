using System.Globalization;

namespace Buchhaltung.Engine.Ampel;

/// <summary>Kreis an einer Menükachel: rot = dringend, gelb = offen, grün = läuft. <see cref="Zahl"/> null zeigt „!“ bzw. einen Punkt.</summary>
public sealed record Menuepunkt(int? Zahl, Ampelfarbe Farbe, string Hinweis);

/// <summary>Balken unter dem Kacheltitel: <see cref="Anteil"/> 0–1, Farbe wie die Ampeln, kurzer Text zum Stand.</summary>
public sealed record Menuebalken(decimal Anteil, Ampelfarbe Farbe, string Text);

/// <summary>Stand einer Menükachel. Beides darf fehlen (dann nur der Titel).</summary>
public sealed record Menuekachel(Menuepunkt? Punkt = null, Menuebalken? Balken = null);

/// <summary>
/// Rechnet aus Zählern den Stand der Menükacheln (Geri 02.12.2026): Kreise, wenn etwas offen ist, Balken mit Standinfo. Nur Zahlen rein,
/// keine Datenbank, damit die Regeln testbar sind.
/// </summary>
public static class Menuestand
{
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-AT");

    /// <summary>Grün ab 100 %, gelb ab 80 %, sonst rot.</summary>
    public static Ampelfarbe NachAnteil(decimal anteil) => anteil >= 1m ? Ampelfarbe.Gruen : anteil >= 0.8m ? Ampelfarbe.Gelb : Ampelfarbe.Rot;

    public static Menuekachel Uebersicht(Ampelstand kleinunternehmer, Ampelstand svs, int aufgaben, bool dringend)
    {
        var schlimmer = (Ampelfarbe)Math.Max((int)kleinunternehmer.Farbe, (int)svs.Farbe);
        var anteil = Math.Max(kleinunternehmer.Prozent, svs.Prozent) / 100m;
        var punkt = aufgaben > 0 ? new Menuepunkt(aufgaben, dringend ? Ampelfarbe.Rot : Ampelfarbe.Gelb, $"{aufgaben} zu erledigen") : null;
        return new(punkt, new Menuebalken(Kappen(anteil), schlimmer, $"KU {Prozent(kleinunternehmer.Prozent)} · SVS {Prozent(svs.Prozent)}"));
    }

    /// <param name="offen">Offener Betrag der eigenen Rechnungen (ohne Storno).</param>
    /// <param name="bezahltAnteil">Bezahlter Anteil der im Jahr gestellten Rechnungen, null = keine gestellt.</param>
    /// <param name="mahnungFaellig">Überfällige Rechnungen, bei denen heute eine Mahnstufe fällig ist.</param>
    public static Menuekachel Rechnungen(decimal offen, int ueberfaellig, int entwuerfe, decimal? bezahltAnteil, int mahnungFaellig = 0)
    {
        Menuepunkt? punkt = ueberfaellig > 0
            ? new(ueberfaellig, Ampelfarbe.Rot, $"{ueberfaellig} überfällig" + (mahnungFaellig > 0 ? $" · {(mahnungFaellig == 1 ? "1 Mahnung" : $"{mahnungFaellig} Mahnungen")} fällig" : ""))
            : entwuerfe > 0 ? new(entwuerfe, Ampelfarbe.Gelb, entwuerfe == 1 ? "1 Entwurf" : $"{entwuerfe} Entwürfe") : null;
        if (bezahltAnteil is null && offen == 0) return new(punkt);
        var farbe = ueberfaellig > 0 ? Ampelfarbe.Rot : offen > 0 ? Ampelfarbe.Gelb : Ampelfarbe.Gruen;
        var text = offen == 0 ? "alles bezahlt" : $"{Betrag(offen)} offen" + (ueberfaellig > 0 ? $" · {ueberfaellig} überfällig" : "");
        return new(punkt, new Menuebalken(Kappen(bezahltAnteil ?? 0m), farbe, text));
    }

    public static Menuekachel Einnahmen(int ueberfaellig) =>
        new(ueberfaellig > 0 ? new Menuepunkt(ueberfaellig, Ampelfarbe.Rot, $"{ueberfaellig} überfällig") : null);

    /// <param name="mitBeleg">Ausgaben des Jahres mit Beleg (ohne Privat und Gegenbuchungen).</param>
    /// <param name="anteileFaellig">Fällige wiederkehrende Anteile (Strom, Internet …), die auf Bestätigung warten.</param>
    public static Menuekachel Ausgaben(int mitBeleg, int gesamt, int anteileFaellig = 0)
    {
        var ohne = gesamt - mitBeleg;
        var teile = new List<string>();
        if (anteileFaellig > 0) teile.Add(anteileFaellig == 1 ? "1 Anteil fällig" : $"{anteileFaellig} Anteile fällig");
        if (ohne > 0) teile.Add(ohne == 1 ? "1 ohne Beleg" : $"{ohne} ohne Beleg");
        var punkt = teile.Count > 0 ? new Menuepunkt(anteileFaellig + ohne, Ampelfarbe.Gelb, string.Join(" · ", teile)) : null;
        if (gesamt == 0) return new(punkt);
        var anteil = (decimal)mitBeleg / gesamt;
        return new(punkt, new Menuebalken(anteil, NachAnteil(anteil), ohne == 0 ? "alle mit Beleg" : $"{mitBeleg} von {gesamt} mit Beleg"));
    }

    public static Menuekachel Bank(int offen, int gesamt)
    {
        if (gesamt == 0) return new();
        var anteil = (decimal)(gesamt - offen) / gesamt;
        return new(offen > 0 ? new Menuepunkt(offen, Ampelfarbe.Rot, offen == 1 ? "1 ohne Zuordnung" : $"{offen} ohne Zuordnung") : null,
            new Menuebalken(anteil, NachAnteil(anteil), offen == 0 ? "alles zugeordnet" : $"{gesamt - offen} von {gesamt} zugeordnet"));
    }

    /// <param name="offenMinuten">Verrechenbare, noch nicht verrechnete Minuten.</param>
    /// <param name="offenWert">Deren Wert nach Stundensatz.</param>
    public static Menuekachel Arbeitszeit(int offenMinuten, decimal offenWert, int verrechnetMinuten, bool laeuft)
    {
        var punkt = laeuft ? new Menuepunkt(null, Ampelfarbe.Gruen, "Stoppuhr läuft") : null;
        var summe = offenMinuten + verrechnetMinuten;
        if (summe == 0) return new(punkt);
        var anteil = (decimal)verrechnetMinuten / summe;
        var text = offenMinuten == 0 ? "alles verrechnet"
            : $"{(offenMinuten / 60m).ToString("0.#", De)} h offen" + (offenWert > 0 ? $" · {Betrag(offenWert)}" : "");
        return new(punkt, new Menuebalken(anteil, offenMinuten == 0 ? Ampelfarbe.Gruen : Ampelfarbe.Gelb, text));
    }

    /// <summary>Gelber Kreis mit der Zahl der aktiven Artikel unter dem Mindestbestand, Balken = Anteil der Artikel mit genug Bestand.</summary>
    public static Menuekachel Lager(int nachbestellen, int aktiv)
    {
        if (aktiv == 0) return new();
        var anteil = (decimal)(aktiv - nachbestellen) / aktiv;
        return new(nachbestellen > 0 ? new Menuepunkt(nachbestellen, Ampelfarbe.Gelb, $"{nachbestellen} unter Mindestbestand") : null,
            new Menuebalken(anteil, nachbestellen == 0 ? Ampelfarbe.Gruen : Ampelfarbe.Gelb,
                nachbestellen == 0 ? $"{aktiv} Artikel, alle vorrätig" : $"{nachbestellen} nachbestellen"));
    }

    /// <summary>
    /// Postfach (Geri 07.12.2026): Kreis mit der Zahl neuer Mails (gelb), rot bei fehlgeschlagenem Abruf. Balken = erledigter Anteil der Mails
    /// des Jahres; grün ohne neue, gelb mit neuen, rot bei Fehler oder nicht eingerichtet.
    /// </summary>
    public static Menuekachel Postfach(int neu, int gesamt, bool eingerichtet, string? fehler)
    {
        Menuepunkt? punkt = fehler is not null ? new(neu > 0 ? neu : null, Ampelfarbe.Rot, "Abruf fehlgeschlagen: " + fehler)
            : neu > 0 ? new(neu, Ampelfarbe.Gelb, neu == 1 ? "1 neue Mail" : $"{neu} neue Mails") : null;
        if (!eingerichtet) return new(punkt, new Menuebalken(0m, Ampelfarbe.Rot, "Abruf nicht eingerichtet"));
        var anteil = gesamt == 0 ? 1m : Kappen((decimal)(gesamt - neu) / gesamt);
        var farbe = fehler is not null ? Ampelfarbe.Rot : neu > 0 ? Ampelfarbe.Gelb : Ampelfarbe.Gruen;
        var text = fehler is not null ? "Abruf fehlgeschlagen" : neu > 0 ? $"{neu} neu · {gesamt - neu} erledigt" : gesamt == 0 ? "keine Mails" : "alles erledigt";
        return new(punkt, new Menuebalken(anteil, farbe, text));
    }

    /// <summary>
    /// Steuer-Vorschau: Balken-Text mit der Rücklage je Monat (bzw. gesamt), gelber Kreis „!“, wenn die SVS-Überschreitungserklärung fällig
    /// ist, roter bei einem Fehler in den Sätzen. Der Balken zeigt, wie viel der Rücklage schon zurückgelegt ist.
    /// </summary>
    /// <param name="zurueckgelegt">Für das Jahr schon zur Seite gelegt.</param>
    public static Menuekachel Steuer(decimal ruecklage, decimal? jeMonat, bool ueberschreitungMelden, string? fehler = null, decimal zurueckgelegt = 0)
    {
        if (fehler is not null) return new(new Menuepunkt(null, Ampelfarbe.Rot, fehler));
        var punkt = ueberschreitungMelden ? new Menuepunkt(null, Ampelfarbe.Gelb, "SVS: Überschreitungserklärung abgeben") : null;
        if (ruecklage <= 0) return new(punkt, new Menuebalken(1m, Ampelfarbe.Gruen, "keine Nachzahlung erwartet"));
        var anteil = Kappen(Math.Max(0m, zurueckgelegt) / ruecklage);
        var farbe = ueberschreitungMelden ? Ampelfarbe.Gelb : Ampelfarbe.Gruen;
        if (zurueckgelegt >= ruecklage) return new(punkt, new Menuebalken(1m, farbe, "Rücklage vollständig"));
        return new(punkt, new Menuebalken(zurueckgelegt > 0 ? anteil : 1m, farbe,
            jeMonat is { } m ? $"{Betrag(m)} je Monat zurücklegen" : $"{Betrag(ruecklage - Math.Max(0m, zurueckgelegt))} Nachzahlung"));
    }

    /// <summary>
    /// Fahrtenbuch: gelber Kreis mit der Zahl abgelaufener Monate, deren Kilometergeld noch nicht gebucht ist; Balken mit den Kilometern des
    /// Jahres (Anteil an der Höchstgrenze).
    /// </summary>
    public static Menuekachel Fahrten(int monateBuchbar, decimal kmJahr, decimal hoechstKm)
    {
        var punkt = monateBuchbar > 0
            ? new Menuepunkt(monateBuchbar, Ampelfarbe.Gelb, monateBuchbar == 1 ? "Kilometergeld für 1 Monat buchen" : $"Kilometergeld für {monateBuchbar} Monate buchen")
            : null;
        if (kmJahr <= 0) return new(punkt);
        var anteil = hoechstKm > 0 ? Kappen(kmJahr / hoechstKm) : 0m;
        return new(punkt, new Menuebalken(anteil, monateBuchbar > 0 ? Ampelfarbe.Gelb : Ampelfarbe.Gruen, $"{kmJahr.ToString("#,##0", De)} km im Jahr"));
    }

    /// <summary>Fristen: roter Kreis bei überfälligen, gelber bei Fristen im Vorlauf; Text mit der nächsten Frist.</summary>
    public static Menuekachel Fristen(int bald, int ueberfaellig, string? naechste)
    {
        Menuepunkt? punkt = ueberfaellig > 0 ? new(ueberfaellig + bald, Ampelfarbe.Rot, ueberfaellig == 1 ? "1 Frist überfällig" : $"{ueberfaellig} Fristen überfällig")
            : bald > 0 ? new(bald, Ampelfarbe.Gelb, bald == 1 ? "1 Frist steht an" : $"{bald} Fristen stehen an") : null;
        return naechste is null ? new(punkt)
            : new(punkt, new Menuebalken(1m, ueberfaellig > 0 ? Ampelfarbe.Rot : bald > 0 ? Ampelfarbe.Gelb : Ampelfarbe.Gruen, naechste));
    }

    public static Menuekachel Grenzwerte(int unbestaetigt) =>
        new(unbestaetigt > 0 ? new Menuepunkt(unbestaetigt, Ampelfarbe.Gelb, $"{unbestaetigt} nicht bestätigt") : null);

    public static Menuekachel Einstellungen(string? doubleOutFehler) =>
        new(doubleOutFehler is null ? null : new Menuepunkt(null, Ampelfarbe.Rot, "DoubleOut: " + doubleOutFehler));

    private static decimal Kappen(decimal a) => Math.Clamp(a, 0m, 1m);

    private static string Prozent(decimal p) => p.ToString("0", De) + " %";

    private static string Betrag(decimal b) => b.ToString("#,##0", De) + " €";
}
