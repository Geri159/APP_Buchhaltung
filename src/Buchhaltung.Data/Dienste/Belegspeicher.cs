using Buchhaltung.Data.Entities;

namespace Buchhaltung.Data.Dienste;

/// <summary>Legt eine Datei in der Belegablage an und trägt sie mit Prüfsumme in die Tabelle <c>Belege</c> ein.</summary>
internal static class Belegspeicher
{
    public static async Task<Beleg> AnlegenAsync(BuchhaltungDb db, TimeProvider zeit, Belegablage ablage, string ordner, string dateiname,
        byte[] inhalt, string typ, string endung, string von, CancellationToken ct)
    {
        var datei = $"{ordner}/{Guid.NewGuid():N}.{endung}";
        var summe = await ablage.AblegenAsync(datei, inhalt, ct);
        var name = Path.GetFileName(dateiname);
        var b = new Beleg
        {
            Datei = datei, Dateiname = name.Length > 255 ? name[..255] : name, Typ = typ, Groesse = inhalt.Length, Pruefsumme = summe,
            HochgeladenAmUtc = zeit.GetUtcNow().UtcDateTime, HochgeladenVon = von,
        };
        db.Belege.Add(b);
        await db.SaveChangesAsync(ct);
        return b;
    }
}
