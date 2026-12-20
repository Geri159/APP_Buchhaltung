namespace Buchhaltung.Engine.Ea;

/// <summary>Eine gebuchte Ausgabe, zu der der Beleg fehlt.</summary>
public sealed record FehlenderBeleg(int Id, DateOnly Bezahlt, string Text, string Kategorie, decimal Betrag);

/// <summary>Einstellung der Erinnerung an fehlende Belege.</summary>
/// <param name="Aktiv">Erinnerungs-Mail schicken (an die Adresse der Fristen-Erinnerung).</param>
/// <param name="NachTagen">Erst erinnern, wenn die Zahlung so viele Tage zurückliegt (Zeit, den Beleg normal abzulegen).</param>
/// <param name="AlleTage">Höchstens so oft (in Tagen) eine Sammel-Mail.</param>
public sealed record Belegerinnerungseinstellung(bool Aktiv = true, int NachTagen = 14, int AlleTage = 7);

/// <summary>
/// Regeln für die Erinnerung an fehlende Belege (BAO § 132: Belege 7 Jahre aufbewahren). Nur Zahlen rein, keine Datenbank.
/// </summary>
public static class Belegerinnerung
{
    /// <summary>Tage seit der Zahlung (nie negativ).</summary>
    public static int Alter(DateOnly bezahlt, DateOnly heute) => Math.Max(0, heute.DayNumber - bezahlt.DayNumber);

    /// <summary>Fehlende Belege, deren Zahlung mindestens <paramref name="nachTagen"/> zurückliegt, älteste zuerst.</summary>
    public static IReadOnlyList<FehlenderBeleg> Faellig(IEnumerable<FehlenderBeleg> fehlend, DateOnly heute, int nachTagen) =>
        fehlend.Where(f => Alter(f.Bezahlt, heute) >= nachTagen).OrderBy(f => f.Bezahlt).ThenBy(f => f.Id).ToList();

    /// <summary>Ob heute eine Sammel-Mail fällig ist: eingeschaltet, etwas fällig und die letzte Mail mindestens <c>AlleTage</c> her.</summary>
    public static bool SollErinnern(Belegerinnerungseinstellung e, int anzahlFaellig, DateOnly heute, DateOnly? zuletzt) =>
        e.Aktiv && anzahlFaellig > 0 && (zuletzt is not { } z || heute.DayNumber - z.DayNumber >= Math.Max(1, e.AlleTage));

    /// <summary>Prüft die Einstellung; wirft mit lesbarem Text.</summary>
    public static void Pruefen(Belegerinnerungseinstellung e)
    {
        if (e.NachTagen is < 0 or > 365) throw new InvalidOperationException("„Erinnern nach“ muss zwischen 0 und 365 Tagen liegen.");
        if (e.AlleTage is < 1 or > 90) throw new InvalidOperationException("Der Abstand der Erinnerungen muss zwischen 1 und 90 Tagen liegen.");
    }
}
