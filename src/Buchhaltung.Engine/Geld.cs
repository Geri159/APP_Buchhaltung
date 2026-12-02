namespace Buchhaltung.Engine;

/// <summary>Beträge sind immer <see cref="decimal"/> und werden kaufmännisch auf 2 Stellen gerundet (0,005 → 0,01).</summary>
public static class Geld
{
    public static decimal Runden(decimal betrag) => Math.Round(betrag, 2, MidpointRounding.AwayFromZero);

    /// <summary>Prozent von <paramref name="wert"/> an <paramref name="grenze"/>, auf 1 Stelle gerundet; Grenze 0 ergibt 0.</summary>
    public static decimal Prozent(decimal wert, decimal grenze) =>
        grenze <= 0 ? 0 : Math.Round(wert / grenze * 100m, 1, MidpointRounding.AwayFromZero);
}
