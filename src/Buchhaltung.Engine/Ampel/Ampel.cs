namespace Buchhaltung.Engine.Ampel;

public enum Ampelfarbe { Gruen, Gelb, Rot }

/// <summary>Stand eines Werts gegenüber einer Grenze.</summary>
/// <param name="Prozent">Wert in Prozent der Grenze (1 Nachkommastelle).</param>
/// <param name="Abstand">Grenze − Wert; negativ, wenn die Grenze überschritten ist.</param>
public sealed record Ampelstand(Ampelfarbe Farbe, decimal Wert, decimal Grenze, decimal Prozent, decimal Abstand)
{
    public bool Ueberschritten => Wert > Grenze;
}

public static class Ampel
{
    /// <summary>
    /// Grün unter <paramref name="gelbAbProzent"/>, gelb ab da, rot ab <paramref name="rotAbProzent"/> der Grenze.
    /// Über der Grenze ist die Ampel immer rot, auch wenn die Schwelle für Rot höher eingestellt ist.
    /// </summary>
    public static Ampelstand Bewerte(decimal wert, decimal grenze, decimal gelbAbProzent, decimal rotAbProzent)
    {
        if (grenze <= 0) throw new ArgumentOutOfRangeException(nameof(grenze), "Die Grenze muss größer als 0 sein.");
        if (gelbAbProzent > rotAbProzent)
            throw new ArgumentException("Die Schwelle für Gelb muss kleiner oder gleich der für Rot sein.", nameof(gelbAbProzent));

        var anteil = wert / grenze * 100m; // ungerundet entscheiden, gerundet anzeigen
        var farbe = wert > grenze || anteil >= rotAbProzent ? Ampelfarbe.Rot
            : anteil >= gelbAbProzent ? Ampelfarbe.Gelb
            : Ampelfarbe.Gruen;
        return new Ampelstand(farbe, wert, grenze, Geld.Prozent(wert, grenze), Geld.Runden(grenze - wert));
    }
}
