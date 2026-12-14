using System.Text;
using System.Text.Json;
using Buchhaltung.Data.Entities;
using Buchhaltung.Engine.Fristen;
using Microsoft.EntityFrameworkCore;

namespace Buchhaltung.Data.Dienste;

/// <summary>Erinnerung an Fristen: so viele Tage vorher als „bald“ zeigen und optional per Mail an <see cref="Email"/> erinnern.</summary>
public sealed record Fristerinnerung(int VorlaufTage = 14, string? Email = null);

/// <summary>Eine Frist mit ihrem Stand gegenüber heute.</summary>
public sealed record Fristzeile(Frist Frist, Fristlage Lage, string Abstand, string? Verschiebung, string? Quelle)
{
    public bool IstEigene => Frist.Art == FristenDienst.Eigene;
}

/// <summary>
/// Fristenkalender: legt je Jahr die Vorschläge aus der Vorlage an (einmal je Art), zeigt offene, baldige und überfällige Fristen, lässt
/// Datum, Betrag und Notiz ändern, erledigen und eigene Fristen anlegen. Erinnerung per Mail (einmal je Frist) und Kalender-Export (.ics).
/// </summary>
public sealed class FristenDienst(BuchhaltungDb db, TimeProvider zeit, EinstellungDienst einstellungen)
{
    public const string Eigene = "Eigene";
    public const string Erinnerung = "Fristen.Erinnerung";

    /// <summary>Ein Jahr wird nur einmal gleichzeitig angelegt (Menü und Seite fragen parallel).</summary>
    private static readonly SemaphoreSlim Anlegen = new(1, 1);

    public async Task<Fristerinnerung> ErinnerungAsync(CancellationToken ct = default)
    {
        if (await einstellungen.LesenAsync(Erinnerung, ct) is not { } json) return new();
        try { return JsonSerializer.Deserialize<Fristerinnerung>(json) ?? new(); }
        catch (JsonException) { return new(); }
    }

    public async Task ErinnerungSetzenAsync(Fristerinnerung e, string von, CancellationToken ct = default)
    {
        if (e.VorlaufTage is < 0 or > 90) throw new InvalidOperationException("Der Vorlauf muss zwischen 0 und 90 Tagen liegen.");
        var mail = string.IsNullOrWhiteSpace(e.Email) ? null : e.Email.Trim();
        if (mail is not null && (!mail.Contains('@') || mail.Length > 254 || mail.Contains(' ')))
            throw new InvalidOperationException("Die E-Mail-Adresse für die Erinnerung ist ungültig.");
        await einstellungen.SetzenAsync(Erinnerung, JsonSerializer.Serialize(new Fristerinnerung(e.VorlaufTage, mail)), von, ct);
    }

    /// <summary>Legt fehlende Vorschläge eines Jahres aus der Vorlage an; bestehende bleiben, wie sie sind. Liefert die Zahl der neuen.</summary>
    public async Task<int> JahrAnlegenAsync(int jahr, string von, CancellationToken ct = default)
    {
        await Anlegen.WaitAsync(ct);
        try
        {
            var vorhanden = await db.Fristen.Where(f => f.Jahr == jahr).Select(f => f.Art).ToListAsync(ct);
            var neu = Fristkalender.Vorschlaege(jahr, Vorlagen.Vorlage.Fristen()).Where(v => !vorhanden.Contains(v.Art)).ToList();
            if (neu.Count == 0) return 0;
            var jetzt = zeit.GetUtcNow().UtcDateTime;
            var heute = Ortszeit.Heute(zeit);
            db.Fristen.AddRange(neu.Select(v => new Frist
            {
                Jahr = jahr, Art = v.Art, Bezeichnung = v.Bezeichnung, Stichtag = v.Stichtag, Faellig = v.Faellig, VorAnlage = v.Faellig < heute,
                AngelegtAmUtc = jetzt, AngelegtVon = von,
            }));
            Protokoll.Schreiben(db, zeit, von, "Frist", jahr, "Vorschläge angelegt", $"{neu.Count} Fristen {jahr} aus der Vorlage");
            await db.SaveChangesAsync(ct);
            return neu.Count;
        }
        finally { Anlegen.Release(); }
    }

    /// <summary>Fristen eines Jahres (legt die Vorschläge beim ersten Aufruf an), nach Fälligkeit.</summary>
    public async Task<List<Fristzeile>> JahrAsync(int jahr, string von, CancellationToken ct = default)
    {
        await JahrAnlegenAsync(jahr, von, ct);
        var fristen = await db.Fristen.AsNoTracking().Where(f => f.Jahr == jahr && !f.Verworfen).ToListAsync(ct);
        return await ZeilenAsync(fristen, ct);
    }

    /// <summary>Offene Fristen, die überfällig sind oder im Vorlauf liegen (für „Demnächst“, „Zu erledigen“ und die Mail).</summary>
    public async Task<List<Fristzeile>> DemnaechstAsync(string von, CancellationToken ct = default)
    {
        var heute = Ortszeit.Heute(zeit);
        await JahrAnlegenAsync(heute.Year, von, ct);
        if (heute.Month == 12) await JahrAnlegenAsync(heute.Year + 1, von, ct);
        var vorlauf = (await ErinnerungAsync(ct)).VorlaufTage;
        var bis = heute.AddDays(vorlauf);
        var fristen = await db.Fristen.AsNoTracking().Where(f => !f.Verworfen && f.Erledigt == null && !f.VorAnlage && f.Faellig <= bis).ToListAsync(ct);
        return await ZeilenAsync(fristen, ct);
    }

    /// <summary>Zahl der offenen Fristen im Vorlauf und der überfälligen (für Menükachel und „Zu erledigen“), ohne anzulegen.</summary>
    public static async Task<(int Bald, int Ueberfaellig)> AnzahlAsync(BuchhaltungDb db, DateOnly heute, int vorlaufTage, CancellationToken ct = default)
    {
        var bis = heute.AddDays(vorlaufTage);
        var offen = await db.Fristen.AsNoTracking().Where(f => !f.Verworfen && f.Erledigt == null && !f.VorAnlage && f.Faellig <= bis).Select(f => f.Faellig).ToListAsync(ct);
        return (offen.Count(f => f >= heute), offen.Count(f => f < heute));
    }

    /// <summary>Ändert Datum, Betrag und Notiz einer Frist (alt → neu ins Protokoll).</summary>
    public async Task AendernAsync(int id, DateOnly faellig, decimal? betrag, string? notiz, string von, CancellationToken ct = default)
    {
        if (betrag is < 0) throw new InvalidOperationException("Der Betrag darf nicht negativ sein.");
        var f = await LadenAsync(id, ct);
        if (faellig.Year < f.Jahr - 1 || faellig.Year > f.Jahr + 1) throw new InvalidOperationException($"Das Datum passt nicht zum Jahr {f.Jahr}.");
        var vorher = Beschreibung(f);
        f.Faellig = faellig;
        if (f.Art == Eigene) f.Stichtag = faellig;
        f.Betrag = betrag is { } b ? Engine.Geld.Runden(b) : null;
        f.Notiz = string.IsNullOrWhiteSpace(notiz) ? null : notiz.Trim();
        var nachher = Beschreibung(f);
        if (vorher == nachher) return;
        // Neues Datum: Erinnerung darf noch einmal kommen; ein selbst gesetztes Datum gilt als eingetragen (nicht mehr „vor dem Anlegen“).
        f.ErinnertUtc = null;
        f.VorAnlage = false;
        Protokoll.Schreiben(db, zeit, von, "Frist", f.Id, "geändert", $"{f.Bezeichnung}: vorher {vorher} · jetzt {nachher}");
        await db.SaveChangesAsync(ct);
    }

    public async Task ErledigtSetzenAsync(int id, bool erledigt, string von, CancellationToken ct = default)
    {
        var f = await LadenAsync(id, ct);
        if ((f.Erledigt is not null) == erledigt) return;
        f.Erledigt = erledigt ? Ortszeit.Heute(zeit) : null;
        f.ErledigtVon = erledigt ? von : null;
        Protokoll.Schreiben(db, zeit, von, "Frist", f.Id, erledigt ? "erledigt" : "wieder offen", $"{f.Bezeichnung}, fällig {f.Faellig:dd.MM.yyyy}");
        await db.SaveChangesAsync(ct);
    }

    public async Task<int> EigeneAnlegenAsync(string bezeichnung, DateOnly faellig, decimal? betrag, string? notiz, string von, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(bezeichnung)) throw new InvalidOperationException("Bitte sagen, worum es bei der Frist geht.");
        if (bezeichnung.Trim().Length > 200) throw new InvalidOperationException("Die Bezeichnung ist zu lang (höchstens 200 Zeichen).");
        if (betrag is < 0) throw new InvalidOperationException("Der Betrag darf nicht negativ sein.");
        var f = new Frist
        {
            Jahr = faellig.Year, Art = Eigene, Bezeichnung = bezeichnung.Trim(), Stichtag = faellig, Faellig = faellig,
            Betrag = betrag is { } b ? Engine.Geld.Runden(b) : null, Notiz = string.IsNullOrWhiteSpace(notiz) ? null : notiz.Trim(),
            AngelegtAmUtc = zeit.GetUtcNow().UtcDateTime, AngelegtVon = von,
        };
        db.Fristen.Add(f);
        await db.SaveChangesAsync(ct);
        Protokoll.Schreiben(db, zeit, von, "Frist", f.Id, "angelegt", Beschreibung(f));
        await db.SaveChangesAsync(ct);
        return f.Id;
    }

    /// <summary>Verwirft eine Frist, die nicht gebraucht wird (z. B. keine ESt-Vorauszahlung vorgeschrieben). Sie bleibt in der Datenbank.</summary>
    public async Task VerwerfenAsync(int id, string von, CancellationToken ct = default)
    {
        var f = await LadenAsync(id, ct);
        f.Verworfen = true;
        Protokoll.Schreiben(db, zeit, von, "Frist", f.Id, "verworfen", Beschreibung(f));
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Offene Fristen ab heute (und die überfälligen) als Kalenderdatei.</summary>
    public async Task<string> IcsAsync(string von, CancellationToken ct = default)
    {
        var heute = Ortszeit.Heute(zeit);
        await JahrAnlegenAsync(heute.Year, von, ct);
        await JahrAnlegenAsync(heute.Year + 1, von, ct);
        var fristen = await db.Fristen.AsNoTracking().Where(f => !f.Verworfen && f.Erledigt == null && !f.VorAnlage).OrderBy(f => f.Faellig).ToListAsync(ct);
        var vorlauf = (await ErinnerungAsync(ct)).VorlaufTage;
        return Fristkalender.Ics(fristen.Select(f => new Kalenderfrist($"frist-{f.Id}@buchhaltung", f.Bezeichnung, f.Faellig,
            string.Join(" · ", new[] { f.Betrag is { } b ? $"{b:0.00} €" : null, f.Notiz }.Where(x => x is not null)))), zeit.GetUtcNow().UtcDateTime, vorlauf);
    }

    /// <summary>
    /// Schickt eine Sammel-Mail mit allen offenen Fristen im Vorlauf, an die noch nicht erinnert wurde, wenn eine Adresse eingestellt ist.
    /// Liefert die Zahl der erinnerten Fristen (0 = nichts zu tun). Ein Fehler beim Senden wirft und lässt die Fristen offen.
    /// </summary>
    public async Task<int> ErinnernAsync(IMailVersand versand, CancellationToken ct = default)
    {
        var e = await ErinnerungAsync(ct);
        if (e.Email is null) return 0;
        var heute = Ortszeit.Heute(zeit);
        var bis = heute.AddDays(e.VorlaufTage);
        var faellig = await db.Fristen.Where(f => !f.Verworfen && f.Erledigt == null && !f.VorAnlage && f.ErinnertUtc == null && f.Faellig <= bis && f.Faellig >= heute.AddDays(-7))
            .OrderBy(f => f.Faellig).ToListAsync(ct);
        if (faellig.Count == 0) return 0;
        var text = new StringBuilder("Diese Fristen stehen an:\n\n");
        foreach (var f in faellig)
            text.Append($"- {f.Faellig:dd.MM.yyyy} ({Fristkalender.Abstand(f.Faellig, heute)}): {f.Bezeichnung}{(f.Betrag is { } b ? $", {b:0.00} €" : "")}\n");
        text.Append("\nErledigt markieren unter „Fristen“ in der Buchhaltung.\n");
        var betreff = faellig.Count == 1 ? $"Frist: {faellig[0].Bezeichnung} am {faellig[0].Faellig:dd.MM.yyyy}" : $"{faellig.Count} Fristen bis {faellig[^1].Faellig:dd.MM.yyyy}";
        await versand.SendenAsync(new MailNachricht(e.Email, betreff, text.ToString(), []), ct);
        var jetzt = zeit.GetUtcNow().UtcDateTime;
        foreach (var f in faellig) f.ErinnertUtc = jetzt;
        Protokoll.Schreiben(db, zeit, "System", "Frist", null, "Erinnerung gesendet", $"{faellig.Count} Fristen an {e.Email}");
        await db.SaveChangesAsync(ct);
        return faellig.Count;
    }

    private async Task<List<Fristzeile>> ZeilenAsync(List<Frist> fristen, CancellationToken ct)
    {
        var heute = Ortszeit.Heute(zeit);
        var vorlauf = (await ErinnerungAsync(ct)).VorlaufTage;
        var vorlage = Vorlagen.Vorlage.Fristen().ToDictionary(v => v.Art);
        return fristen.OrderBy(f => f.Faellig).ThenBy(f => f.Id).Select(f => new Fristzeile(f, Fristkalender.Lage(f.Faellig, f.Erledigt, heute, vorlauf, f.VorAnlage),
                Fristkalender.Abstand(f.Faellig, heute),
                f.Faellig != f.Stichtag && Fristkalender.Grund(f.Stichtag) is { } g && f.Faellig == Fristkalender.NaechsterWerktag(f.Stichtag)
                    ? $"{f.Stichtag:dd.MM.} ist {g} → nächster Werktag" : null,
                vorlage.GetValueOrDefault(f.Art)?.Quelle))
            .ToList();
    }

    private async Task<Frist> LadenAsync(int id, CancellationToken ct) =>
        await db.Fristen.SingleOrDefaultAsync(f => f.Id == id && !f.Verworfen, ct) ?? throw new InvalidOperationException("Frist nicht gefunden.");

    private static string Beschreibung(Frist f) =>
        $"{f.Faellig:dd.MM.yyyy}" + (f.Betrag is { } b ? $", {b:0.00} €" : "") + (f.Notiz is { } n ? $", „{n}“" : "")
        + (f.Art == Eigene ? $", {f.Bezeichnung}" : "");
}
