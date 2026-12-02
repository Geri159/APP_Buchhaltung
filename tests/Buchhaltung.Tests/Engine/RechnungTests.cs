using Buchhaltung.Engine.Rechnungen;

namespace Buchhaltung.Tests.Engine;

public sealed class RechnungTests
{
    private static readonly Rechnungsempfaenger Huber = new("Huber Steuerberatung", "Hauptplatz 5", "6060", "Hall in Tirol");

    private static Rechnungsinhalt Entwurf(params Rechnungsposition[] positionen) =>
        new(Rechnungsart.Rechnung, null, new DateOnly(2027, 9, 15), new DateOnly(2027, 9, 1), new DateOnly(2027, 9, 15), 14, Huber, positionen);

    [Fact]
    public void Summe_rundet_je_Position_kaufmaennisch()
    {
        var r = Entwurf(new Rechnungsposition("Pauschale", 1, "Pauschale", 120m), new Rechnungsposition("Lizenz", 1, "Stück", 89.90m), new Rechnungsposition("Drucker", 0.5m, "Stunden", 80m),
            new("Halbe Cent", 0.333m, "Stunden", 0.015m));
        Assert.Equal(0.00m, r.Positionen[3].Summe);
        Assert.Equal(249.90m, r.Summe);
        Assert.Equal(new DateOnly(2027, 9, 29), r.Faellig);
    }

    [Fact]
    public void Nummernkreis_zaehlt_je_Jahr_und_ignoriert_DoubleOut_Nummern()
    {
        string?[] vorhanden = ["RE-2027-0001", "RE-2027-0003", "2027-0011", "RE-2026-0042", null];
        Assert.Equal("RE-2027-0004", Rechnungsnummer.Naechste(2027, vorhanden));
        Assert.Equal("RE-2028-0001", Rechnungsnummer.Naechste(2028, vorhanden));
        Assert.Null(Rechnungsnummer.Lesen("2027-0011"));
    }

    [Fact]
    public void Pruefung_findet_leere_Positionen_und_fehlende_Anschrift_ueber_400_Euro()
    {
        var ohneAnschrift = Entwurf(new Rechnungsposition("", 0, "Stück", 500m)) with { Empfaenger = new Rechnungsempfaenger("Kunde", null, null, null) };
        var fehler = Rechnungspruefung.Pruefen(ohneAnschrift);
        Assert.Contains("Position 1: Leistung fehlt.", fehler);
        Assert.Contains("Position 1: Menge muss größer als 0 sein.", fehler);

        var gross = Entwurf(new Rechnungsposition("Server", 1, "Stück", 500m)) with { Empfaenger = new Rechnungsempfaenger("Kunde", null, null, null) };
        Assert.Contains(Rechnungspruefung.Pruefen(gross), f => f.Contains("Anschrift"));
        Assert.Empty(Rechnungspruefung.Pruefen(Entwurf(new Rechnungsposition("Server", 1, "Stück", 500m))));
    }

    [Fact]
    public void Kleinbetragsrechnung_bis_400_Euro_braucht_keine_Anschrift()
    {
        var klein = Entwurf(new Rechnungsposition("Beratung", 1, "Pauschale", 400m)) with { Empfaenger = new Rechnungsempfaenger("Kunde", null, null, null) };
        Assert.Empty(Rechnungspruefung.Pruefen(klein));
    }

    [Fact]
    public void Stornorechnung_hebt_die_Rechnung_genau_auf_und_verweist_darauf()
    {
        var r = Entwurf(new Rechnungsposition("Pauschale", 1, "Pauschale", 120m), new Rechnungsposition("Stunden", 2.25m, "Stunden", 75m, [7, 8])) with { Nummer = "RE-2027-0002" };
        var s = Storno.Stornorechnung(r, new DateOnly(2027, 10, 1));
        Assert.Equal(Rechnungsart.Storno, s.Art);
        Assert.Equal(-r.Summe, s.Summe);
        Assert.Equal("RE-2027-0002", s.BezugNummer);
        Assert.Null(s.Nummer);
        Assert.All(s.Positionen, p => Assert.Null(p.ZeiteintragIds));
        Assert.Empty(Rechnungspruefung.Pruefen(s));
    }

    [Fact]
    public void Entwurf_kann_nicht_storniert_werden_und_Gutschrift_nicht_hoeher_als_die_Rechnung()
    {
        var r = Entwurf(new Rechnungsposition("Pauschale", 1, "Pauschale", 120m));
        Assert.Throws<InvalidOperationException>(() => Storno.Stornorechnung(r, new DateOnly(2027, 10, 1)));
        var ausgestellt = r with { Nummer = "RE-2027-0001" };
        Assert.Throws<ArgumentOutOfRangeException>(() => Storno.Gutschrift(ausgestellt, new DateOnly(2027, 10, 1), "Nachlass", 120.01m));
        Assert.Equal(-20m, Storno.Gutschrift(ausgestellt, new DateOnly(2027, 10, 1), "Nachlass", 20m).Summe);
    }
}
