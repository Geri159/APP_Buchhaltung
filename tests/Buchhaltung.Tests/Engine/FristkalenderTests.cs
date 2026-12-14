using Buchhaltung.Engine.Fristen;

namespace Buchhaltung.Tests.Engine;

public sealed class FristkalenderTests
{
    [Fact]
    public void Ostern_und_bewegliche_Feiertage_stimmen()
    {
        Assert.Equal(new DateOnly(2026, 4, 5), Fristkalender.Ostersonntag(2026));
        Assert.Equal(new DateOnly(2027, 3, 28), Fristkalender.Ostersonntag(2027));
        var f = Fristkalender.Feiertage(2026);
        Assert.Equal("Ostermontag", f[new DateOnly(2026, 4, 6)]);
        Assert.Equal("Christi Himmelfahrt", f[new DateOnly(2026, 5, 14)]);
        Assert.Equal("Fronleichnam", f[new DateOnly(2026, 6, 4)]);
        Assert.Equal(13, f.Count);
    }

    [Fact]
    public void Wochenende_und_Feiertag_verschieben_auf_den_naechsten_Werktag()
    {
        Assert.Equal(new DateOnly(2027, 8, 16), Fristkalender.NaechsterWerktag(new DateOnly(2027, 8, 15))); // Sonntag und Feiertag
        Assert.Equal(new DateOnly(2026, 2, 16), Fristkalender.NaechsterWerktag(new DateOnly(2026, 2, 15))); // Sonntag
        Assert.Equal(new DateOnly(2026, 12, 9), Fristkalender.NaechsterWerktag(new DateOnly(2026, 12, 8))); // Mariä Empfängnis
        Assert.Equal(new DateOnly(2026, 12, 14), Fristkalender.NaechsterWerktag(new DateOnly(2026, 12, 14)));
    }

    [Fact]
    public void Vorschlaege_ersetzen_Jahr_und_nennen_die_Verschiebung()
    {
        var v = Fristkalender.Vorschlaege(2027, [
            new Fristvorlage("EstVz3", "ESt-Vorauszahlung 3. Quartal {Jahr}", 8, 15),
            new Fristvorlage("Erkl", "Einkommensteuererklärung {Vorjahr}", 6, 30),
            new Fristvorlage("Fix", "Ohne Verschieben", 8, 15, Verschieben: false),
        ]);
        var vz = v.Single(x => x.Art == "EstVz3");
        Assert.Equal(("ESt-Vorauszahlung 3. Quartal 2027", new DateOnly(2027, 8, 16)), (vz.Bezeichnung, vz.Faellig));
        Assert.Equal("15.08. ist Feiertag (Mariä Himmelfahrt) → nächster Werktag", vz.Verschiebung);
        Assert.Equal("Einkommensteuererklärung 2026", v.Single(x => x.Art == "Erkl").Bezeichnung);
        Assert.Equal(new DateOnly(2027, 8, 15), v.Single(x => x.Art == "Fix").Faellig);
    }

    [Fact]
    public void Lage_nach_Vorlauf_und_Erledigt()
    {
        var heute = new DateOnly(2026, 8, 22);
        Assert.Equal(Fristlage.Ueberfaellig, Fristkalender.Lage(new(2026, 8, 17), null, heute, 14));
        Assert.Equal(Fristlage.Bald, Fristkalender.Lage(new(2026, 8, 31), null, heute, 14));
        Assert.Equal(Fristlage.Spaeter, Fristkalender.Lage(new(2026, 11, 30), null, heute, 14));
        Assert.Equal(Fristlage.Erledigt, Fristkalender.Lage(new(2026, 8, 17), heute, heute, 14));
        Assert.Equal("in 9 Tagen", Fristkalender.Abstand(new(2026, 8, 31), heute));
        Assert.Equal("seit 5 Tagen", Fristkalender.Abstand(new(2026, 8, 17), heute));
    }

    [Fact]
    public void Ics_hat_ganztaegige_Termine_mit_Erinnerung()
    {
        var ics = Fristkalender.Ics([new Kalenderfrist("frist-1@buchhaltung", "SVS-Beiträge 4. Quartal; 2026", new(2026, 11, 30), "155,40 €")],
            new DateTime(2026, 12, 14, 10, 0, 0, DateTimeKind.Utc), 14);
        Assert.Contains("DTSTART;VALUE=DATE:20261130", ics);
        Assert.Contains("DTEND;VALUE=DATE:20261201", ics);
        Assert.Contains("SUMMARY:SVS-Beiträge 4. Quartal\\; 2026", ics);
        Assert.Contains("TRIGGER:-P14D", ics);
        Assert.Contains("DESCRIPTION:155\\,40 €", ics);
        Assert.StartsWith("BEGIN:VCALENDAR\r\n", ics);
    }
}
