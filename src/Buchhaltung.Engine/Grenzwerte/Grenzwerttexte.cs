namespace Buchhaltung.Engine.Grenzwerte;

/// <summary>Anzeige der Grenzwerte: Bezeichnung, Einheit und gesetzliche Grundlage (wie im Mockup „Grenzwerte je Jahr“).</summary>
public static class Grenzwerttexte
{
    public static string Name(GrenzwertArt art) => art switch
    {
        GrenzwertArt.Kleinunternehmergrenze => "Kleinunternehmergrenze (Umsatz netto)",
        GrenzwertArt.KleinunternehmerToleranz => "Toleranzgrenze Kleinunternehmer",
        GrenzwertArt.GwgGrenze => "GWG-Grenze",
        GrenzwertArt.SvsVersicherungsgrenze => "SVS-Versicherungsgrenze (Gewinn im Jahr)",
        GrenzwertArt.SvsAusnahmeUmsatzgrenze => "SVS-Ausnahme Kleinunternehmer bis Umsatz (brutto, Jahr)",
        GrenzwertArt.Basispauschalierung => "Basispauschalierung (Satz)",
        GrenzwertArt.KleinunternehmerpauschalierungDienstleistung => "Kleinunternehmerpauschalierung Dienstleistung",
        GrenzwertArt.KleinunternehmerpauschalierungSonst => "Kleinunternehmerpauschalierung andere Betriebe",
        GrenzwertArt.KleinunternehmerpauschalierungDienstleistungHoechst => "Kleinunternehmerpauschale Dienstleistung höchstens",
        GrenzwertArt.KleinunternehmerpauschalierungSonstHoechst => "Kleinunternehmerpauschale andere Betriebe höchstens",
        GrenzwertArt.BasispauschalierungHoechst => "Basispauschale höchstens",
        GrenzwertArt.BasispauschalierungUmsatzgrenze => "Basispauschalierung bis Vorjahresumsatz",
        GrenzwertArt.AmpelGelbProzent => "Ampel gelb ab",
        GrenzwertArt.AmpelRotProzent => "Ampel rot ab",
        >= GrenzwertArt.EstStufe1Bis and <= GrenzwertArt.EstStufe6Bis => $"ESt-Tarif: Stufe {art - GrenzwertArt.EstStufe1Bis + 1} bis",
        >= GrenzwertArt.EstSatz1 and <= GrenzwertArt.EstSatz7 => art == GrenzwertArt.EstSatz7
            ? "ESt-Tarif: Satz über Stufe 6" : $"ESt-Tarif: Satz in Stufe {art - GrenzwertArt.EstSatz1 + 1}",
        GrenzwertArt.GewinnfreibetragGrenze => "Gewinnfreibetrag (Grundfreibetrag) bis Gewinn",
        GrenzwertArt.GewinnfreibetragSatz => "Gewinnfreibetrag (Grundfreibetrag) Satz",
        GrenzwertArt.Veranlagungsfreibetrag => "Veranlagungsfreibetrag neben Anstellung",
        GrenzwertArt.SvsSatzKv => "SVS Krankenversicherung",
        GrenzwertArt.SvsSatzPv => "SVS Pensionsversicherung",
        GrenzwertArt.SvsSatzVorsorge => "Selbständigenvorsorge",
        GrenzwertArt.SvsUnfallMonat => "SVS Unfallversicherung je Monat",
        GrenzwertArt.SvsHoechstbeitragsgrundlage => "SVS Höchstbeitragsgrundlage (Jahr)",
        GrenzwertArt.SvsZuschlagProzent => "SVS-Zuschlag ohne Überschreitungserklärung",
        GrenzwertArt.Kilometergeld => "Kilometergeld PKW je km",
        GrenzwertArt.KilometergeldHoechstKm => "Kilometergeld höchstens (km im Jahr)",
        _ => art.ToString(),
    };

    /// <summary>Abschnitt auf der Seite „Grenzwerte je Jahr“.</summary>
    public static string Gruppe(GrenzwertArt art) => art switch
    {
        GrenzwertArt.Kleinunternehmergrenze or GrenzwertArt.KleinunternehmerToleranz or GrenzwertArt.GwgGrenze => "Grenzen",
        GrenzwertArt.Basispauschalierung or GrenzwertArt.KleinunternehmerpauschalierungDienstleistung or GrenzwertArt.KleinunternehmerpauschalierungSonst
            or GrenzwertArt.KleinunternehmerpauschalierungDienstleistungHoechst or GrenzwertArt.KleinunternehmerpauschalierungSonstHoechst
            or GrenzwertArt.BasispauschalierungHoechst or GrenzwertArt.BasispauschalierungUmsatzgrenze => "Pauschalierung",
        GrenzwertArt.SvsVersicherungsgrenze or GrenzwertArt.SvsAusnahmeUmsatzgrenze or GrenzwertArt.SvsSatzKv or GrenzwertArt.SvsSatzPv or GrenzwertArt.SvsSatzVorsorge or GrenzwertArt.SvsUnfallMonat
            or GrenzwertArt.SvsHoechstbeitragsgrundlage or GrenzwertArt.SvsZuschlagProzent => "Sozialversicherung (SVS)",
        >= GrenzwertArt.EstStufe1Bis and <= GrenzwertArt.Veranlagungsfreibetrag => "Einkommensteuer",
        GrenzwertArt.Kilometergeld or GrenzwertArt.KilometergeldHoechstKm => "Fahrten",
        GrenzwertArt.AmpelGelbProzent or GrenzwertArt.AmpelRotProzent => "Ampel",
        _ => "Sonstige",
    };

    /// <summary>Reihenfolge der Abschnitte.</summary>
    public static readonly IReadOnlyList<string> Gruppen = ["Grenzen", "Sozialversicherung (SVS)", "Einkommensteuer", "Pauschalierung", "Fahrten", "Ampel", "Sonstige"];

    public static bool IstProzent(GrenzwertArt art) => art is GrenzwertArt.Basispauschalierung
        or GrenzwertArt.KleinunternehmerpauschalierungDienstleistung or GrenzwertArt.KleinunternehmerpauschalierungSonst
        or GrenzwertArt.AmpelGelbProzent or GrenzwertArt.AmpelRotProzent
        or (>= GrenzwertArt.EstSatz1 and <= GrenzwertArt.EstSatz7) or GrenzwertArt.GewinnfreibetragSatz
        or GrenzwertArt.SvsSatzKv or GrenzwertArt.SvsSatzPv or GrenzwertArt.SvsSatzVorsorge or GrenzwertArt.SvsZuschlagProzent;

    /// <summary>Einheit des Werts für Anzeige und Eingabe: „%“, „km“ oder „€“.</summary>
    public static string Einheit(GrenzwertArt art) => IstProzent(art) ? "%" : art == GrenzwertArt.KilometergeldHoechstKm ? "km" : "€";

    /// <summary>Eigene Einstellung statt gesetzlicher Wert (kein „[prüfen]“, nicht in „Zu erledigen“).</summary>
    public static bool IstEinstellung(GrenzwertArt art) => art is GrenzwertArt.AmpelGelbProzent or GrenzwertArt.AmpelRotProzent;

    public static string Grundlage(GrenzwertArt art) => art switch
    {
        GrenzwertArt.Kleinunternehmergrenze or GrenzwertArt.KleinunternehmerToleranz => "UStG § 6 Abs. 1 Z 27",
        GrenzwertArt.GwgGrenze => "EStG § 13 · Kleinunternehmer: brutto [prüfen]",
        GrenzwertArt.SvsVersicherungsgrenze => "GSVG · bei der SVS bestätigen",
        GrenzwertArt.SvsAusnahmeUmsatzgrenze => "GSVG, Kleinunternehmer-Ausnahme · bei der SVS bestätigen",
        GrenzwertArt.Basispauschalierung or GrenzwertArt.BasispauschalierungHoechst or GrenzwertArt.BasispauschalierungUmsatzgrenze => "EStG § 17 Abs. 1",
        GrenzwertArt.KleinunternehmerpauschalierungDienstleistung or GrenzwertArt.KleinunternehmerpauschalierungSonst
            or GrenzwertArt.KleinunternehmerpauschalierungDienstleistungHoechst or GrenzwertArt.KleinunternehmerpauschalierungSonstHoechst
            => "EStG § 17 Abs. 3a · Dienstleistungsbetriebe-VO BGBl. II 615/2020",
        >= GrenzwertArt.EstStufe1Bis and <= GrenzwertArt.EstSatz7 => "EStG § 33 Abs. 1 · Werte je Jahr (Inflationsanpassung)",
        GrenzwertArt.GewinnfreibetragGrenze or GrenzwertArt.GewinnfreibetragSatz => "EStG § 10",
        GrenzwertArt.Veranlagungsfreibetrag => "EStG § 41 Abs. 3",
        GrenzwertArt.SvsSatzKv or GrenzwertArt.SvsSatzPv or GrenzwertArt.SvsSatzVorsorge or GrenzwertArt.SvsUnfallMonat or GrenzwertArt.SvsHoechstbeitragsgrundlage
            => "GSVG · bei der SVS bestätigen",
        GrenzwertArt.SvsZuschlagProzent => "GSVG § 35 Abs. 6 · bei der SVS bestätigen",
        GrenzwertArt.Kilometergeld or GrenzwertArt.KilometergeldHoechstKm => "EStG § 26 Z 4 · Kilometergeld-Verordnung",
        _ => "eigene Einstellung",
    };

    /// <summary>Prüft einen neuen Wert. Prozentsätze 0–100, Beträge größer 0 mit höchstens 2 Nachkommastellen.</summary>
    public static string? Fehler(GrenzwertArt art, decimal wert)
    {
        if (IstProzent(art)) return wert is < 0 or > 100 ? "Ein Prozentsatz muss zwischen 0 und 100 liegen." : null;
        if (wert <= 0) return "Der Betrag muss größer als 0 sein.";
        return wert != Geld.Runden(wert) ? "Der Betrag hat mehr als 2 Nachkommastellen." : null;
    }
}
