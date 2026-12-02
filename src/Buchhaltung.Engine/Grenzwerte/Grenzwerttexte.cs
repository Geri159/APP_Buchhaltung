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
        GrenzwertArt.Basispauschalierung => "Basispauschalierung (Satz)",
        GrenzwertArt.KleinunternehmerpauschalierungDienstleistung => "Kleinunternehmerpauschalierung Dienstleistung",
        GrenzwertArt.KleinunternehmerpauschalierungSonst => "Kleinunternehmerpauschalierung andere Betriebe",
        GrenzwertArt.AmpelGelbProzent => "Ampel gelb ab",
        GrenzwertArt.AmpelRotProzent => "Ampel rot ab",
        _ => art.ToString(),
    };

    public static bool IstProzent(GrenzwertArt art) => art is GrenzwertArt.Basispauschalierung
        or GrenzwertArt.KleinunternehmerpauschalierungDienstleistung or GrenzwertArt.KleinunternehmerpauschalierungSonst
        or GrenzwertArt.AmpelGelbProzent or GrenzwertArt.AmpelRotProzent;

    /// <summary>Eigene Einstellung statt gesetzlicher Wert (kein „[prüfen]“, nicht in „Zu erledigen“).</summary>
    public static bool IstEinstellung(GrenzwertArt art) => art is GrenzwertArt.AmpelGelbProzent or GrenzwertArt.AmpelRotProzent;

    public static string Grundlage(GrenzwertArt art) => art switch
    {
        GrenzwertArt.Kleinunternehmergrenze or GrenzwertArt.KleinunternehmerToleranz => "UStG § 6 Abs. 1 Z 27",
        GrenzwertArt.GwgGrenze => "EStG § 13 · Kleinunternehmer: brutto [prüfen]",
        GrenzwertArt.SvsVersicherungsgrenze => "GSVG · bei der SVS bestätigen",
        GrenzwertArt.Basispauschalierung => "EStG § 17 Abs. 1",
        GrenzwertArt.KleinunternehmerpauschalierungDienstleistung or GrenzwertArt.KleinunternehmerpauschalierungSonst => "EStG § 17 Abs. 3a",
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
