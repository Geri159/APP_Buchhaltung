using Buchhaltung.Engine.Arbeitszeit;

namespace Buchhaltung.Tests.Engine;

public sealed class ArbeitszeitTests
{
    [Theory]
    [InlineData(0.5, 15, 0)]
    [InlineData(1, 15, 15)]
    [InlineData(15, 15, 15)]
    [InlineData(16, 15, 30)]
    [InlineData(72.67, 15, 75)]
    [InlineData(72.67, 1, 72)]
    [InlineData(61, 30, 90)]
    public void Angefangener_Takt_zaehlt_ganz(double minuten, int takt, int erwartet) =>
        Assert.Equal(erwartet, Zeiterfassung.Runden(TimeSpan.FromMinutes(minuten), takt));

    [Fact]
    public void Stunden_mit_zwei_Stellen_und_Wochenbeginn_am_Montag()
    {
        Assert.Equal(0.75m, Zeiterfassung.Stunden(45));
        Assert.Equal(0.33m, Zeiterfassung.Stunden(20));
        Assert.Equal(new DateOnly(2027, 9, 13), Zeiterfassung.Wochenbeginn(new DateOnly(2027, 9, 15)));
        Assert.Equal(new DateOnly(2027, 9, 13), Zeiterfassung.Wochenbeginn(new DateOnly(2027, 9, 19)));
        Assert.Equal(new DateOnly(2027, 9, 13), Zeiterfassung.Wochenbeginn(new DateOnly(2027, 9, 13)));
    }

    private static readonly Zeitposten[] Beispiel =
    [
        new(1, 1, "DC Oche Innsbruck", "Turnierbaum", new DateOnly(2027, 9, 15), null, null),
        new(2, 2, "Landesdartverband Muster", "Datenimport", new DateOnly(2027, 9, 15), 165, null),
        new(3, 3, "Huber Steuerberatung", "Drucker", new DateOnly(2027, 9, 14), 30, null),
        new(4, 1, "DC Oche Innsbruck", "Schulung", new DateOnly(2027, 9, 14), 180, null),
        new(5, null, "Intern", "Updates", new DateOnly(2027, 9, 13), 60, null),
        new(6, 2, "Landesdartverband Muster", "Ligaplan", new DateOnly(2027, 9, 10), 270, null),
        new(7, 1, "DC Oche Innsbruck", "Boards", new DateOnly(2027, 9, 3), 300, "RE-2027-0002"),
        new(8, 3, "Huber Steuerberatung", "Alt", new DateOnly(2027, 8, 30), 60, null),
    ];

    private static readonly Dictionary<int, decimal> Saetze = new() { [1] = 75m, [2] = 75m, [3] = 80m };

    [Fact]
    public void Kennzahlen_zaehlen_Woche_Monat_und_alles_Offene()
    {
        var k = Zeitauswertung.Kennzahlen(Beispiel, new DateOnly(2027, 9, 15), Saetze);
        Assert.Equal(165 + 30 + 180 + 60, k.MinutenWoche);
        Assert.Equal(165 + 30 + 180 + 60 + 270 + 300, k.MinutenMonat);
        Assert.Equal(60, k.MinutenMonatIntern);
        Assert.Equal(165 + 30 + 180 + 270 + 60, k.MinutenOffen);
        // DC Oche 3 h × 75 + Verband 7,25 h × 75 + Huber 1,5 h × 80
        Assert.Equal(225m + 543.75m + 120m, k.BetragOffen);
    }

    [Fact]
    public void Je_Kunde_im_Monat_mit_Intern_am_Ende()
    {
        var liste = Zeitauswertung.JeKunde(Beispiel, new DateOnly(2027, 9, 1), Saetze);
        Assert.Equal(["DC Oche Innsbruck", "Landesdartverband Muster", "Huber Steuerberatung", "Intern"], liste.Select(k => k.Kunde));
        Assert.Equal(180, liste[0].MinutenOffen);
        Assert.Equal(300, liste[0].MinutenVerrechnet);
        Assert.Equal(225m, liste[0].BetragOffen);
        Assert.Null(liste[3].Stundensatz);
    }

    [Fact]
    public void Offene_Stunden_werden_zu_Positionen_mit_Verweis_auf_den_Eintrag()
    {
        var pos = Stundenuebernahme.AlsPositionen(Beispiel, 3, 80m);
        Assert.Equal(2, pos.Count);
        Assert.Equal("Alt (30.08.)", pos[0].Text);
        Assert.Equal(1m, pos[0].Menge);
        Assert.Equal(40m, pos[1].Summe);
        Assert.Equal([3], pos[1].ZeiteintragIds!);
        Assert.Empty(Stundenuebernahme.AlsPositionen(Beispiel, 99, 80m));
    }

    private static readonly Zeitposten[] MitPauschal =
    [
        new(1, 1, "DC Oche Innsbruck", "Turnierseite", new DateOnly(2027, 9, 14), 120, null, true, 50, "RE-2027-0005"),
        new(2, 1, "DC Oche Innsbruck", "Einschulung", new DateOnly(2027, 8, 20), 240, null, true, 50, "RE-2027-0005"),
        new(3, 1, "DC Oche Innsbruck", "Drucker", new DateOnly(2027, 9, 15), 60, null),
        new(4, 2, "Landesdartverband Muster", "Ligaplan", new DateOnly(2027, 9, 10), 90, null, true),
        new(5, 2, "Landesdartverband Muster", "Alt", new DateOnly(2027, 9, 9), 30, "RE-2027-0001", true),
    ];

    [Fact]
    public void Pauschale_Stunden_zaehlen_nicht_als_offen_aber_beim_Kunden()
    {
        Assert.Equal(Zeitstand.Pauschal, MitPauschal[0].Stand);
        Assert.Equal(Zeitstand.Verrechnet, MitPauschal[4].Stand);
        var k = Zeitauswertung.Kennzahlen(MitPauschal, new DateOnly(2027, 9, 15), Saetze);
        Assert.Equal(60, k.MinutenOffen);
        Assert.Equal(75m, k.BetragOffen);
        Assert.Equal(120 + 90, k.MinutenMonatPauschal);
        Assert.Equal(120 + 60 + 90 + 30, k.MinutenMonat);

        var liste = Zeitauswertung.JeKunde(MitPauschal, new DateOnly(2027, 9, 1), Saetze);
        var oche = liste.Single(x => x.KundeId == 1);
        Assert.Equal(60, oche.MinutenOffen);
        Assert.Equal(120, oche.MinutenPauschal);
        Assert.Equal(180, oche.MinutenGesamt);
        Assert.Equal(75m, oche.BetragOffen);
    }

    [Fact]
    public void Pauschale_Stunden_werden_nicht_in_Rechnungen_uebernommen()
    {
        var pos = Stundenuebernahme.AlsPositionen(MitPauschal, 1, 75m);
        Assert.Equal([3], pos.Single().ZeiteintragIds!);
        Assert.Empty(Stundenuebernahme.AlsPositionen(MitPauschal, 2, 75m));
    }

    [Fact]
    public void Festpreis_Auftrag_zeigt_Stunden_aller_Monate_und_effektiven_Stundensatz()
    {
        var rechnungen = new Dictionary<int, (string, decimal)> { [50] = ("RE-2027-0005", 450m) };
        var a = Zeitauswertung.Pauschalauftraege(MitPauschal, rechnungen).Single();
        Assert.Equal("RE-2027-0005", a.Nummer);
        Assert.Equal(360, a.Minuten);
        Assert.Equal(75m, a.EffektiverStundensatz);
        Assert.Equal(33.33m, new Pauschalauftrag(1, "x", "y", 100m, 180).EffektiverStundensatz);
        Assert.Null(new Pauschalauftrag(1, "x", "y", 100m, 0).EffektiverStundensatz);
    }
}
