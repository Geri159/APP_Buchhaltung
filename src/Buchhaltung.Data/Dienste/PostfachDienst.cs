using Buchhaltung.Data.Entities;
using Buchhaltung.Engine.Ea;
using Microsoft.EntityFrameworkCore;

namespace Buchhaltung.Data.Dienste;

/// <summary>Eine eingegangene Mail, unabhängig vom Abruf (IMAP), damit sich das Einlesen ohne Mailserver prüfen lässt.</summary>
public sealed record EingangsMail(string MessageId, DateTime EingangUtc, string Von, string? VonName, string Betreff, string Text,
    IReadOnlyList<MailAnhang> Anhaenge);

/// <summary>Ausgabe ohne Beleg, zu der ein Anhang aus dem Postfach nachgereicht werden kann.</summary>
public sealed record AusgabeOhneBeleg(int Id, DateOnly Bezahlt, string Text, decimal Betrag);

/// <summary>
/// Postfach der Buchhaltung (z. B. buchhaltung@double-out.at), wie der Posteingang in DoubleOut: Der Abruf liest neue Mails ein, Anhänge, die
/// als Beleg taugen, kommen in die Belegablage (<c>postfach/</c>, mit Prüfsumme). Gebucht wird nur auf Knopfdruck: als neue Ausgabe oder als
/// nachgereichter Beleg zu einer Ausgabe ohne Beleg. Mails werden nie gelöscht, nur erledigt oder ignoriert.
/// </summary>
public sealed class PostfachDienst(BuchhaltungDb db, TimeProvider zeit, Belegablage ablage, AusgabenDienst ausgaben)
{
    /// <summary>Kleinere Bilder sind fast immer Logos aus der Signatur, keine Belege.</summary>
    public const int BildMindestens = 8 * 1024;

    /// <summary>Welche der Message-IDs schon eingelesen sind (der Abruf holt nur Neues).</summary>
    public async Task<HashSet<string>> BekannteAsync(IReadOnlyCollection<string> ids, CancellationToken ct = default) =>
        [.. await db.Postfach.AsNoTracking().Where(p => ids.Contains(p.MessageId)).Select(p => p.MessageId).ToListAsync(ct)];

    /// <summary>
    /// Liest eine Mail ein (schon bekannt = nichts, Rückgabe false). Mails von den eigenen Adressen (z. B. Kopien eigener Rechnungen) landen
    /// gleich unter „ignoriert“.
    /// </summary>
    public async Task<bool> EinlesenAsync(EingangsMail m, IReadOnlyCollection<string> eigeneAdressen, CancellationToken ct = default)
    {
        var mid = Kurz(m.MessageId, 300)!;
        if (await db.Postfach.AnyAsync(p => p.MessageId == mid, ct)) return false;
        var von = m.Von.Trim().ToLowerInvariant();
        var eigen = eigeneAdressen.Contains(von, StringComparer.OrdinalIgnoreCase);
        var jetzt = zeit.GetUtcNow().UtcDateTime;
        var mail = new Postfachmail
        {
            MessageId = mid, EingangUtc = m.EingangUtc, Von = Kurz(von, 254)!, VonName = Kurz(m.VonName?.Trim(), 200),
            Betreff = Kurz(string.IsNullOrWhiteSpace(m.Betreff) ? "(ohne Betreff)" : m.Betreff.Trim(), 300)!, Auszug = Kurz(Auszug(m.Text), 500),
            Stand = eigen ? Postfachstand.Ignoriert : Postfachstand.Neu, Notiz = eigen ? "von der eigenen Adresse" : null, EingelesenAmUtc = jetzt,
            ErledigtAmUtc = eigen ? jetzt : null, ErledigtVon = eigen ? "Postfach (automatisch)" : null,
        };
        List<string> andere = [];
        List<string> dateien = [];
        try
        {
            foreach (var a in m.Anhaenge)
            {
                var art = a.Daten.Length is > 0 and <= (int)Belegdatei.HoechstGroesse ? Belegdatei.Erkennen(a.Daten) : null;
                if (art is null || (art.Kurz == "Bild" && a.Daten.Length < BildMindestens))
                {
                    if (art is null) andere.Add(Path.GetFileName(a.Dateiname));
                    continue;
                }
                if (eigen) continue;
                var datei = $"postfach/{m.EingangUtc:yyyy}/{Guid.NewGuid():N}.{art.Endung}";
                var summe = await ablage.AblegenAsync(datei, a.Daten, ct);
                dateien.Add(datei);
                var name = Path.GetFileName(a.Dateiname);
                if (string.IsNullOrWhiteSpace(name)) name = $"anhang.{art.Endung}";
                mail.Anhaenge.Add(new Postfachanhang { Dateiname = Kurz(name, 255)!, Typ = art.Typ, Groesse = a.Daten.Length, Datei = datei, Pruefsumme = summe });
            }
            mail.AndereAnhaenge = andere.Count == 0 ? null : Kurz(string.Join("; ", andere), 500);
            db.Postfach.Add(mail);
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateException)
        {
            // Gleichzeitig schon eingelesen (eindeutige Message-ID): abgelegte Dateien bleiben liegen, schaden aber nicht.
            db.ChangeTracker.Clear();
            if (await db.Postfach.AnyAsync(p => p.MessageId == mid, ct)) return false;
            throw;
        }
    }

    public async Task<List<Postfachmail>> ListeAsync(Postfachstand stand, CancellationToken ct = default) =>
        await db.Postfach.AsNoTracking().Include(p => p.Anhaenge).Where(p => p.Stand == stand)
            .OrderByDescending(p => p.EingangUtc).Take(stand == Postfachstand.Neu ? 500 : 100).ToListAsync(ct);

    public Task<int> AnzahlNeuAsync(CancellationToken ct = default) => db.Postfach.CountAsync(p => p.Stand == Postfachstand.Neu, ct);

    /// <summary>Anhang lesen und gegen die Prüfsumme prüfen.</summary>
    public async Task<(byte[] Inhalt, Postfachanhang Anhang)> AnhangLesenAsync(int anhangId, CancellationToken ct = default)
    {
        var a = await db.Postfachanhaenge.AsNoTracking().SingleOrDefaultAsync(x => x.Id == anhangId, ct)
                ?? throw new InvalidOperationException("Anhang nicht gefunden.");
        var inhalt = await ablage.LesenAsync(a.Datei, ct);
        if (Belegablage.Pruefsumme(inhalt) != a.Pruefsumme)
            throw new InvalidOperationException($"Der Anhang {a.Dateiname} wurde verändert (Prüfsumme stimmt nicht).");
        return (inhalt, a);
    }

    /// <summary>Erledigt, ignoriert oder zurück zu „neu“; steht im Protokoll.</summary>
    public async Task StandSetzenAsync(int id, Postfachstand stand, string von, CancellationToken ct = default)
    {
        var p = await db.Postfach.SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new InvalidOperationException("Mail nicht gefunden.");
        if (p.Stand == stand) return;
        Protokoll.Schreiben(db, zeit, von, "Postfach", p.Id, stand switch { Postfachstand.Neu => "wieder neu", Postfachstand.Erledigt => "erledigt", _ => "ignoriert" },
            $"{p.Von}: {p.Betreff}");
        p.Stand = stand;
        p.ErledigtAmUtc = stand == Postfachstand.Neu ? null : zeit.GetUtcNow().UtcDateTime;
        p.ErledigtVon = stand == Postfachstand.Neu ? null : von;
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Bucht den Anhang als neue Ausgabe (der Beleg wird wie beim Hochladen abgelegt). Sind danach alle Anhänge der Mail verwendet, ist die
    /// Mail erledigt. Liefert die Id der Ausgabe.
    /// </summary>
    public async Task<int> AlsAusgabeBuchenAsync(int anhangId, NeueAusgabe ausgabe, string von, CancellationToken ct = default)
    {
        var (inhalt, a) = await AnhangLesenAsync(anhangId, ct);
        if (a.AusgabeId is not null) throw new InvalidOperationException("Dieser Anhang ist schon gebucht.");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var id = await ausgaben.BuchenAsync(ausgabe with { Beleg = new NeuerBeleg(a.Dateiname, inhalt) }, von, ct);
        await VerwendetAsync(anhangId, id, von, "als Ausgabe gebucht", ct);
        await tx.CommitAsync(ct);
        return id;
    }

    /// <summary>Reicht den Anhang als Beleg zu einer Ausgabe ohne Beleg nach (z. B. aus dem Bankabgleich gebucht).</summary>
    public async Task BelegNachreichenAsync(int anhangId, int ausgabeId, string von, CancellationToken ct = default)
    {
        var (inhalt, a) = await AnhangLesenAsync(anhangId, ct);
        if (a.AusgabeId is not null) throw new InvalidOperationException("Dieser Anhang ist schon verwendet.");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await ausgaben.BelegNachreichenAsync(ausgabeId, new NeuerBeleg(a.Dateiname, inhalt), von, ct);
        await VerwendetAsync(anhangId, ausgabeId, von, "als Beleg nachgereicht", ct);
        await tx.CommitAsync(ct);
    }

    /// <summary>Ausgaben der letzten 18 Monate ohne Beleg (ohne Privat, Gegenbuchungen und Aufgehobenes), neueste zuerst.</summary>
    public async Task<List<AusgabeOhneBeleg>> AusgabenOhneBelegAsync(CancellationToken ct = default)
    {
        var seit = Ortszeit.Heute(zeit).AddMonths(-18);
        var aufgehoben = db.Ausgaben.Where(x => x.GegenbuchungZuId != null).Select(x => x.GegenbuchungZuId);
        return await db.Ausgaben.AsNoTracking()
            .Where(a => a.BelegId == null && a.GegenbuchungZuId == null && a.Zahlungsweg != Zahlungsweg.Privat && a.Bezahlt >= seit && !aufgehoben.Contains((int?)a.Id))
            .OrderByDescending(a => a.Bezahlt).ThenByDescending(a => a.Id).Take(200)
            .Select(a => new AusgabeOhneBeleg(a.Id, a.Bezahlt, a.Text, a.Betrag)).ToListAsync(ct);
    }

    private async Task VerwendetAsync(int anhangId, int ausgabeId, string von, string aktion, CancellationToken ct)
    {
        var a = await db.Postfachanhaenge.SingleAsync(x => x.Id == anhangId, ct);
        a.AusgabeId = ausgabeId;
        var mail = await db.Postfach.Include(p => p.Anhaenge).SingleAsync(p => p.Id == a.PostfachmailId, ct);
        Protokoll.Schreiben(db, zeit, von, "Postfach", mail.Id, aktion, $"{a.Dateiname} → Ausgabe {ausgabeId} ({mail.Von}: {mail.Betreff})");
        if (mail.Stand == Postfachstand.Neu && mail.Anhaenge.All(x => x.AusgabeId is not null))
        {
            mail.Stand = Postfachstand.Erledigt;
            mail.ErledigtAmUtc = zeit.GetUtcNow().UtcDateTime;
            mail.ErledigtVon = von;
        }
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Erste Zeilen des Texts ohne Leerzeilen und ohne Zitat, für die Liste.</summary>
    public static string? Auszug(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var zeilen = text.Replace("\r", "").Split('\n').Select(z => z.Trim()).Where(z => z.Length > 0 && !z.StartsWith('>'))
            .TakeWhile(z => !z.StartsWith("-----", StringComparison.Ordinal) && !z.StartsWith("Von:", StringComparison.Ordinal) && !z.StartsWith("From:", StringComparison.Ordinal));
        var s = string.Join(" ", zeilen);
        return s.Length == 0 ? null : s.Length <= 200 ? s : s[..199].TrimEnd() + "…";
    }

    private static string? Kurz(string? s, int n) => s is null ? null : s.Length <= n ? s : s[..n];
}
