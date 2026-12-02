using Buchhaltung.Data.Entities;

namespace Buchhaltung.Data.Dienste;

/// <summary>Hängt einen Protokolleintrag an (gespeichert mit dem nächsten SaveChanges des Aufrufers).</summary>
public static class Protokoll
{
    public static void Schreiben(BuchhaltungDb db, TimeProvider zeit, string von, string bereich, object? schluessel, string aktion, string? text = null) =>
        db.Protokoll.Add(new Protokolleintrag
        {
            ZeitUtc = zeit.GetUtcNow().UtcDateTime, Von = von, Bereich = bereich, Schluessel = schluessel?.ToString(), Aktion = aktion,
            Text = text is { Length: > 2000 } ? text[..2000] : text,
        });
}
