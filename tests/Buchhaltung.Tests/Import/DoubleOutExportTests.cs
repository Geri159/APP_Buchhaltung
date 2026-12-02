using Buchhaltung.Engine.Import;

namespace Buchhaltung.Tests.Import;

public class DoubleOutExportTests
{
    // Aufbau wie GeschaeftDienst.ExportCsvAsync in DoubleOut (Semikolon, UTF-8 mit BOM, de-AT).
    private const string Kopf =
        "﻿Nummer;Art;Datum;Kunde;Land;UID Kunde;Leistung;Leistung von;Leistung bis;Netto;Umsatzsteuer;Brutto;Steuerfall;Bezahlt;Bezahlt am;Stand\r\n";

    private const string Beispiel = Kopf +
        "2027-0003;Rechnung;26.05.2027;DC Pfeilwerk Linz;AT;;Jahresabo 2027/28;01.06.2027;31.05.2028;380,00;0,00;380,00;Kleinunternehmer;0,00;;storniert\r\n" +
        "2027-0004;Storno;27.05.2027;DC Pfeilwerk Linz;AT;;Storno zu 2027-0003;01.06.2027;31.05.2028;-380,00;0,00;-380,00;Kleinunternehmer;0,00;;storniert\r\n" +
        "2027-0005;Rechnung;28.05.2027;DC Pfeilwerk Linz;AT;;Jahresabo 2027/28;01.06.2027;31.05.2028;380,00;0,00;380,00;Kleinunternehmer;380,00;03.06.2027;bezahlt\r\n" +
        "2027-0008;Rechnung;20.07.2027;SC Arrows München;DE;DE123456789;\"Jahresabo; Turnier \"\"Pro\"\"\";01.06.2027;31.05.2028;380,00;0,00;380,00;Reverse Charge DE;380,00;02.08.2027;bezahlt\r\n" +
        "2027-0011;Rechnung;05.09.2027;DC Oche Innsbruck;AT;;Jahresabo 2027/28;01.06.2027;31.05.2028;380,00;0,00;380,00;Kleinunternehmer;0,00;;offen\r\n" +
        "2027-0013;Rechnung;10.09.2027;DC Teil;AT;;Jahresabo 2027/28;01.06.2027;31.05.2028;1.380,00;0,00;1.380,00;Kleinunternehmer;1.000,00;12.09.2027;teilweise bezahlt\r\n";

    [Fact]
    public void Liest_alle_Spalten_samt_BOM_Anfuehrungszeichen_und_Semikolon_im_Feld()
    {
        var import = DoubleOutExport.Lesen(Beispiel);

        Assert.Empty(import.Fehler);
        Assert.Equal(6, import.Rechnungen.Count);
        var r = import.Rechnungen.Single(x => x.Nummer == "2027-0008");
        Assert.Equal("Jahresabo; Turnier \"Pro\"", r.Leistung);
        Assert.Equal("DE123456789", r.Uid);
        Assert.Equal("DE", r.Land);
        Assert.Equal(new DateOnly(2027, 8, 2), r.BezahltAm);
        Assert.Equal("Reverse Charge DE", r.Steuerfall);
        Assert.Equal(1380.00m, import.Rechnungen.Single(x => x.Nummer == "2027-0013").Brutto);
    }

    [Fact]
    public void Bezahlte_Rechnung_wird_Einnahme_am_Zahlungstag()
    {
        var r = DoubleOutExport.Lesen(Beispiel).Rechnungen.Single(x => x.Nummer == "2027-0005");
        var e = Assert.Single(DoubleOutExport.AlsEinnahmen(r));

        Assert.Equal(new DateOnly(2027, 6, 3), e.Bezahlt);
        Assert.Equal(380m, e.Betrag);
    }

    [Fact]
    public void Offene_Rechnung_wird_offene_Einnahme_mit_Faelligkeit()
    {
        var r = DoubleOutExport.Lesen(Beispiel).Rechnungen.Single(x => x.Nummer == "2027-0011");
        var e = Assert.Single(DoubleOutExport.AlsEinnahmen(r));

        Assert.True(e.IstOffen);
        Assert.Equal(new DateOnly(2027, 9, 19), e.Faellig);
    }

    [Fact]
    public void Teilzahlung_ergibt_bezahlten_Teil_und_offenen_Rest()
    {
        var r = DoubleOutExport.Lesen(Beispiel).Rechnungen.Single(x => x.Nummer == "2027-0013");
        var e = DoubleOutExport.AlsEinnahmen(r).ToList();

        Assert.Equal(2, e.Count);
        Assert.Equal(1000m, e[0].Betrag);
        Assert.False(e[0].IstOffen);
        Assert.Equal(380m, e[1].Betrag);
        Assert.True(e[1].IstOffen);
    }

    [Fact]
    public void Stornierte_Rechnung_und_Stornobeleg_ohne_Zahlung_ergeben_nichts()
    {
        var import = DoubleOutExport.Lesen(Beispiel);
        Assert.Empty(DoubleOutExport.AlsEinnahmen(import.Rechnungen.Single(x => x.Nummer == "2027-0003")));
        Assert.Empty(DoubleOutExport.AlsEinnahmen(import.Rechnungen.Single(x => x.Nummer == "2027-0004")));
    }

    [Fact]
    public void Fehlerhafte_Zeile_wird_gemeldet_die_anderen_werden_uebernommen()
    {
        var text = Kopf +
            "2027-0001;Rechnung;99.99.2027;X;AT;;L;01.06.2027;31.05.2028;380,00;0,00;380,00;Kleinunternehmer;0,00;;offen\n" +
            "2027-0002;Rechnung;01.06.2027;Y;AT;;L;01.06.2027;31.05.2028;abc;0,00;380,00;Kleinunternehmer;0,00;;offen\n" +
            "2027-0003;Rechnung;01.06.2027;Z;AT;;L;01.06.2027;31.05.2028;380,00;0,00;380,00;Kleinunternehmer;0,00;;offen\n" +
            "2027-0003;Rechnung;01.06.2027;Z;AT;;L;01.06.2027;31.05.2028;380,00;0,00;380,00;Kleinunternehmer;0,00;;offen\n";

        var import = DoubleOutExport.Lesen(text);

        Assert.Single(import.Rechnungen);
        Assert.Equal(3, import.Fehler.Count);
        Assert.Contains("Zeile 2", import.Fehler[0]);
        Assert.Contains("99.99.2027", import.Fehler[0]);
        Assert.Contains("abc", import.Fehler[1]);
        Assert.Contains("mehrfach", import.Fehler[2]);
    }

    [Fact]
    public void Andere_Datei_ohne_DoubleOut_Spalten_wird_abgelehnt()
    {
        var fehler = Assert.Throws<FormatException>(() => DoubleOutExport.Lesen("Datum;Betrag\n01.01.2027;5,00\n"));
        Assert.Contains("Nummer", fehler.Message);
        Assert.Throws<FormatException>(() => DoubleOutExport.Lesen(""));
    }
}
