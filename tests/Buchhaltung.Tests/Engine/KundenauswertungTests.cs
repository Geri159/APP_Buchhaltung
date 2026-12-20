using Buchhaltung.Engine.Arbeitszeit;
using Buchhaltung.Engine.Auswertung;

namespace Buchhaltung.Tests.Engine;

public sealed class KundenauswertungTests
{
    private static readonly Dictionary<int, decimal> Saetze = new() { [1] = 75m, [2] = 60m };

    private static Zeitposten Zeit(int? kunde, string name, string datum, int minuten, string? verrechnet = null, bool pauschal = false) =>
        new(0, kunde, name, "Arbeit", DateOnly.Parse(datum), minuten, verrechnet, pauschal);

    [Fact]
    public void Summiert_Rechnungen_Zahlungen_und_Stunden_je_Kunde()
    {
        var r = Kundenauswertung.Rechnen(2026,
        [
            new(1, "Bäckerei Huber", new DateOnly(2026, 3, 10), 4500m, false, 4500m, 0m),
            new(1, "Bäckerei Huber", new DateOnly(2026, 9, 30), 5250m, false, 5250m, 0m),
            new(2, "Musikverein", new DateOnly(2026, 7, 1), 1500m, false, 1500m, 0m),
        ],
        [
            Zeit(1, "Bäckerei Huber", "2026-02-20", 3600, "RE-2026-0001"),
            Zeit(1, "Bäckerei Huber", "2026-09-15", 4200, "RE-2026-0004"),
            Zeit(1, "Bäckerei Huber", "2026-12-15", 120),
            Zeit(2, "Musikverein", "2026-06-10", 2400, pauschal: true),
            Zeit(null, "Intern", "2026-12-01", 120),
        ], Saetze);

        Assert.Equal(2, r.Zeilen.Count);
        var huber = r.Zeilen[0];
        Assert.Equal(("Bäckerei Huber", 9750m, 2, 9750m), (huber.Kunde, huber.Gestellt, huber.Rechnungen, huber.Zugeflossen));
        Assert.Equal((7800, 0, 120), (huber.MinutenVerrechnet, huber.MinutenPauschal, huber.MinutenOffen));
        Assert.Equal(75m, huber.EffektiverStundensatz); // 9.750 € für 130 h, offene 2 h zählen nicht
        Assert.Equal(150m, huber.WertOffen);
        Assert.False(huber.UnterStundensatz);
        Assert.Equal(86.7m, huber.Anteil);

        var verein = r.Zeilen[1];
        Assert.Equal(37.5m, verein.EffektiverStundensatz); // Festpreis 1.500 € für 40 h
        Assert.True(verein.UnterStundensatz);
        Assert.Equal(120, r.MinutenIntern);
        Assert.Equal(11250m, r.Gestellt);
    }

    [Fact]
    public void Storno_hebt_sich_auf_Gutschrift_wird_abgezogen()
    {
        var r = Kundenauswertung.Rechnen(2026,
        [
            new(1, "Huber", new DateOnly(2026, 3, 1), 1000m, true, 0m, 0m),
            new(1, "Huber", new DateOnly(2026, 3, 5), -1000m, true, 0m, 0m),
            new(1, "Huber", new DateOnly(2026, 4, 1), 2000m, false, 2000m, 0m),
            new(1, "Huber", new DateOnly(2026, 5, 1), -200m, false, -200m, 0m),
        ], [], Saetze);
        var z = Assert.Single(r.Zeilen);
        Assert.Equal((1800m, 1, 1800m), (z.Gestellt, z.Rechnungen, z.Zugeflossen));
        Assert.Null(z.EffektiverStundensatz);
    }

    [Fact]
    public void Ordnet_ohne_Kundennummer_ueber_den_Namen_zu()
    {
        var r = Kundenauswertung.Rechnen(2026,
        [
            new(null, "Dartclub Gmunden", new DateOnly(2026, 6, 1), 7200m, false, 7200m, 0m),
            new(null, "dartclub gmunden ", new DateOnly(2026, 11, 20), 2400m, false, 0m, 2400m),
        ], [], Saetze);
        var z = Assert.Single(r.Zeilen);
        Assert.Equal((9600m, 2, 7200m, 2400m), (z.Gestellt, z.Rechnungen, z.Zugeflossen, z.Offen));
    }

    [Fact]
    public void Zahlung_einer_Vorjahresrechnung_zaehlt_als_bezahlt_aber_nicht_als_gestellt()
    {
        var r = Kundenauswertung.Rechnen(2027,
            [new(1, "Huber", new DateOnly(2026, 12, 20), 900m, false, 900m, 0m)],
            [Zeit(1, "Huber", "2026-12-05", 900, "RE-2026-0006")], Saetze);
        var z = Assert.Single(r.Zeilen);
        Assert.Equal((0m, 0, 900m, 0), (z.Gestellt, z.Rechnungen, z.Zugeflossen, z.MinutenGesamt));
        Assert.Equal(0m, z.Anteil);
    }

    [Fact]
    public void Pauschale_Stunden_ohne_Rechnung_senken_den_Satz_von_Abo_Kunden()
    {
        var r = Kundenauswertung.Rechnen(2026,
            [new(3, "Dartclub", new DateOnly(2026, 6, 1), 7200m, false, 7200m, 0m)],
            [Zeit(3, "Dartclub", "2026-11-10", 600, pauschal: true), Zeit(3, "Dartclub", "2026-11-11", 600, "DO-2026-0102")], Saetze);
        var z = Assert.Single(r.Zeilen);
        Assert.Equal(360m, z.EffektiverStundensatz); // 7.200 € für 20 h
        Assert.Null(z.Stundensatz);
        Assert.False(z.UnterStundensatz);
    }

    [Fact]
    public void Kunden_ohne_Bewegung_im_Jahr_fehlen() =>
        Assert.Empty(Kundenauswertung.Rechnen(2026, [new(1, "Huber", new DateOnly(2025, 3, 1), 500m, false, 0m, 0m)],
            [Zeit(1, "Huber", "2025-03-01", 60, "RE-2025-0001")], Saetze).Zeilen);
}
