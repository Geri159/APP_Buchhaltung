using Buchhaltung.Engine.Ampel;

namespace Buchhaltung.Tests.Engine;

public sealed class MenuestandTests
{
    [Fact]
    public void Bank_rot_bei_offenen_Balken_nach_Anteil()
    {
        var k = Menuestand.Bank(offen: 2, gesamt: 20);
        Assert.Equal((2, Ampelfarbe.Rot), (k.Punkt!.Zahl, k.Punkt.Farbe));
        Assert.Equal((0.9m, Ampelfarbe.Gelb, "18 von 20 zugeordnet"), (k.Balken!.Anteil, k.Balken.Farbe, k.Balken.Text));
        Assert.Equal(Ampelfarbe.Rot, Menuestand.Bank(5, 10).Balken!.Farbe);
        var fertig = Menuestand.Bank(0, 10);
        Assert.Null(fertig.Punkt);
        Assert.Equal((Ampelfarbe.Gruen, "alles zugeordnet"), (fertig.Balken!.Farbe, fertig.Balken.Text));
        Assert.Equal(new Menuekachel(), Menuestand.Bank(0, 0));
    }

    [Fact]
    public void Ausgaben_gelb_ohne_Beleg()
    {
        var k = Menuestand.Ausgaben(mitBeleg: 18, gesamt: 20);
        Assert.Equal((2, Ampelfarbe.Gelb, "2 ohne Beleg"), (k.Punkt!.Zahl, k.Punkt.Farbe, k.Punkt.Hinweis));
        Assert.Equal("18 von 20 mit Beleg", k.Balken!.Text);
    }

    [Fact]
    public void Rechnungen_ueberfaellig_ist_rot_Entwurf_gelb()
    {
        var k = Menuestand.Rechnungen(offen: 1140m, ueberfaellig: 1, entwuerfe: 2, bezahltAnteil: 0.6m);
        Assert.Equal((1, Ampelfarbe.Rot), (k.Punkt!.Zahl, k.Punkt.Farbe));
        Assert.Equal(Ampelfarbe.Rot, k.Balken!.Farbe);
        Assert.Matches(@"^1\D140 € offen · 1 überfällig$", k.Balken.Text);
        var entwurf = Menuestand.Rechnungen(0m, 0, 1, null);
        Assert.Equal((Ampelfarbe.Gelb, "1 Entwurf"), (entwurf.Punkt!.Farbe, entwurf.Punkt.Hinweis));
        Assert.Null(entwurf.Balken);
        Assert.Equal((Ampelfarbe.Gruen, "alles bezahlt"), (Menuestand.Rechnungen(0m, 0, 0, 1m).Balken!.Farbe, Menuestand.Rechnungen(0m, 0, 0, 1m).Balken!.Text));
    }

    [Fact]
    public void Arbeitszeit_offene_Stunden_und_laufende_Stoppuhr()
    {
        var k = Menuestand.Arbeitszeit(offenMinuten: 750, offenWert: 1000m, verrechnetMinuten: 750, laeuft: true);
        Assert.Equal((null, Ampelfarbe.Gruen), (k.Punkt!.Zahl, k.Punkt.Farbe));
        Assert.Equal(0.5m, k.Balken!.Anteil);
        Assert.Matches(@"^12,5 h offen · 1\D000 €$", k.Balken.Text);
    }

    [Fact]
    public void Uebersicht_zeigt_die_schlimmere_Ampel()
    {
        var ku = new Ampelstand(Ampelfarbe.Gruen, 34000m, 55000m, 61.8m, 21000m);
        var svs = new Ampelstand(Ampelfarbe.Gelb, 6000m, 6613.20m, 90.7m, 613.2m);
        var k = Menuestand.Uebersicht(ku, svs, aufgaben: 3, dringend: false);
        Assert.Equal((Ampelfarbe.Gelb, 0.907m, "KU 62 % · SVS 91 %"), (k.Balken!.Farbe, k.Balken.Anteil, k.Balken.Text));
        Assert.Equal((3, Ampelfarbe.Gelb), (k.Punkt!.Zahl, k.Punkt.Farbe));
        Assert.Equal(1m, Menuestand.Uebersicht(ku with { Prozent = 120m }, svs, 0, false).Balken!.Anteil);
    }

    [Fact]
    public void Postfach_zaehlt_neue_Mails_und_zeigt_den_Abruf()
    {
        var k = Menuestand.Postfach(neu: 2, gesamt: 10, eingerichtet: true, fehler: null);
        Assert.Equal((2, Ampelfarbe.Gelb), (k.Punkt!.Zahl, k.Punkt.Farbe));
        Assert.Equal((0.8m, Ampelfarbe.Gelb, "2 neu · 8 erledigt"), (k.Balken!.Anteil, k.Balken.Farbe, k.Balken.Text));
        var fertig = Menuestand.Postfach(0, 10, true, null);
        Assert.Null(fertig.Punkt);
        Assert.Equal((1m, Ampelfarbe.Gruen, "alles erledigt"), (fertig.Balken!.Anteil, fertig.Balken.Farbe, fertig.Balken.Text));
        var fehler = Menuestand.Postfach(0, 3, true, "Anmeldung fehlgeschlagen");
        Assert.Equal(Ampelfarbe.Rot, fehler.Punkt!.Farbe);
        Assert.Equal(Ampelfarbe.Rot, fehler.Balken!.Farbe);
        Assert.Equal("Abruf nicht eingerichtet", Menuestand.Postfach(0, 0, false, null).Balken!.Text);
    }

    [Fact]
    public void Fahrtenbuch_zeigt_offene_Monate_und_Kilometer_des_Jahres()
    {
        var k = Menuestand.Fahrten(2, 1500m, 30000m);
        Assert.Equal((2, Ampelfarbe.Gelb), (k.Punkt!.Zahl, k.Punkt.Farbe));
        Assert.Equal(1500m.ToString("#,##0", System.Globalization.CultureInfo.GetCultureInfo("de-AT")) + " km im Jahr", k.Balken!.Text);
        Assert.Equal(0.05m, k.Balken.Anteil);
        Assert.Null(Menuestand.Fahrten(0, 0m, 30000m).Punkt);
    }

    [Fact]
    public void Fristen_zeigen_ueberfaellige_rot_und_baldige_gelb()
    {
        Assert.Equal((3, Ampelfarbe.Rot), (Menuestand.Fristen(2, 1, "15.02. ESt").Punkt!.Zahl, Menuestand.Fristen(2, 1, "x").Punkt!.Farbe));
        Assert.Equal(Ampelfarbe.Gelb, Menuestand.Fristen(1, 0, "x").Punkt!.Farbe);
        var ruhig = Menuestand.Fristen(0, 0, "28.02. SVS-Beiträge");
        Assert.Null(ruhig.Punkt);
        Assert.Equal(("28.02. SVS-Beiträge", Ampelfarbe.Gruen), (ruhig.Balken!.Text, ruhig.Balken.Farbe));
    }

    [Fact]
    public void Steuer_zeigt_Betrag_je_Monat_und_was_schon_zurueckgelegt_ist()
    {
        Assert.Equal("keine Nachzahlung erwartet", Menuestand.Steuer(0m, 0m, false).Balken!.Text);
        var ohne = Menuestand.Steuer(1200m, 300m, false);
        Assert.Equal(1m, ohne.Balken!.Anteil);
        Assert.EndsWith("je Monat zurücklegen", ohne.Balken.Text);
        var halb = Menuestand.Steuer(1200m, 150m, false, zurueckgelegt: 600m);
        Assert.Equal(0.5m, halb.Balken!.Anteil);
        Assert.Equal("Rücklage vollständig", Menuestand.Steuer(1200m, 0m, false, zurueckgelegt: 1500m).Balken!.Text);
        Assert.Equal(Ampelfarbe.Gelb, Menuestand.Steuer(1200m, 300m, true).Punkt!.Farbe);
    }
}
