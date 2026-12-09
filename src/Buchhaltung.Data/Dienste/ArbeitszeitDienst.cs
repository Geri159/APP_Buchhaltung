using Buchhaltung.Data.Entities;
using Buchhaltung.Engine.Arbeitszeit;
using Microsoft.EntityFrameworkCore;

namespace Buchhaltung.Data.Dienste;

/// <summary>Eine Zeile der Arbeitszeitliste mit Uhrzeiten in österreichischer Zeit.</summary>
public sealed record Zeitzeile(Zeitposten Posten, TimeOnly Von, TimeOnly? Bis);

/// <summary>
/// Arbeitszeit je Kunde: Stoppuhr (läuft am Server, auch ohne offenen Browser), Nachtragen, Ändern, Verwerfen und Zuordnen zu einer
/// DoubleOut-Rechnung. Eigene Rechnungen verrechnen Stunden über <see cref="RechnungDienst"/>. Verrechnete Einträge sind fest.
/// </summary>
public sealed class ArbeitszeitDienst(BuchhaltungDb db, TimeProvider zeit, EinstellungDienst einstellungen)
{
    public Task<Zeiteintrag?> LaufendAsync(CancellationToken ct = default) =>
        db.Zeiteintraege.AsNoTracking().Where(z => z.EndeUtc == null && !z.Verworfen).OrderByDescending(z => z.Id).FirstOrDefaultAsync(ct);

    /// <summary>Startet die Stoppuhr. Läuft schon eine, wird sie vorher gestoppt.</summary>
    public async Task<int> StartenAsync(int? kundeId, string taetigkeit, string von, CancellationToken ct = default)
    {
        await KundePruefenAsync(kundeId, ct);
        if (await LaufendAsync(ct) is not null) await StoppenAsync(von, ct);
        var jetzt = zeit.GetUtcNow().UtcDateTime;
        var z = new Zeiteintrag
        {
            KundeId = kundeId, Taetigkeit = Taetigkeit(taetigkeit), StartUtc = jetzt, Datum = DateOnly.FromDateTime(Ortszeit.AusUtc(jetzt)),
            AngelegtAmUtc = jetzt,
        };
        db.Zeiteintraege.Add(z);
        await db.SaveChangesAsync(ct);
        Protokoll.Schreiben(db, zeit, von, "Zeiteintrag", z.Id, "gestartet", z.Taetigkeit);
        await db.SaveChangesAsync(ct);
        return z.Id;
    }

    /// <summary>Stoppt die laufende Stoppuhr und rundet auf den Abrechnungstakt. Liefert die gerundeten Minuten (null = keine lief).</summary>
    public async Task<int?> StoppenAsync(string von, CancellationToken ct = default)
    {
        var z = await db.Zeiteintraege.Where(x => x.EndeUtc == null && !x.Verworfen).OrderByDescending(x => x.Id).FirstOrDefaultAsync(ct);
        if (z is null) return null;
        z.EndeUtc = zeit.GetUtcNow().UtcDateTime;
        z.Minuten = Zeiterfassung.Runden(z.EndeUtc.Value - z.StartUtc, await einstellungen.AbrechnungstaktAsync(ct));
        Protokoll.Schreiben(db, zeit, von, "Zeiteintrag", z.Id, "gestoppt", $"{z.Minuten} Min.");
        await db.SaveChangesAsync(ct);
        return z.Minuten;
    }

    /// <summary>Trägt eine Zeit nach (österreichische Zeit). Endet sie vor dem Beginn, geht sie über Mitternacht.</summary>
    public async Task<int> NachtragenAsync(int? kundeId, string taetigkeit, DateOnly tag, TimeOnly beginn, TimeOnly ende, string von, CancellationToken ct = default)
    {
        await KundePruefenAsync(kundeId, ct);
        var start = Ortszeit.NachUtc(tag, beginn);
        var schluss = Ortszeit.NachUtc(ende <= beginn ? tag.AddDays(1) : tag, ende);
        var z = new Zeiteintrag
        {
            KundeId = kundeId, Taetigkeit = Taetigkeit(taetigkeit), Datum = tag, StartUtc = start, EndeUtc = schluss,
            Minuten = Zeiterfassung.Runden(schluss - start, await einstellungen.AbrechnungstaktAsync(ct)),
            AngelegtAmUtc = zeit.GetUtcNow().UtcDateTime,
        };
        db.Zeiteintraege.Add(z);
        await db.SaveChangesAsync(ct);
        Protokoll.Schreiben(db, zeit, von, "Zeiteintrag", z.Id, "nachgetragen", $"{tag:dd.MM.yyyy} {beginn:HH\\:mm}–{ende:HH\\:mm}, {z.Taetigkeit}");
        await db.SaveChangesAsync(ct);
        return z.Id;
    }

    /// <summary>
    /// Ändert einen offenen Eintrag nachträglich: Kunde, Tätigkeit, Tag und Zeiten (österreichische Zeit). Die Minuten werden
    /// neu auf den Abrechnungstakt gerundet; endet die Zeit vor dem Beginn, geht sie über Mitternacht. Bei laufender Stoppuhr
    /// bleibt <paramref name="ende"/> leer, dann lassen sich nur Kunde, Tätigkeit und Beginn ändern. Verrechnete und verworfene
    /// Einträge sind fest. Alte und neue Werte stehen im Protokoll. Liefert false, wenn sich nichts geändert hat.
    /// </summary>
    public async Task<bool> AendernAsync(int id, int? kundeId, string taetigkeit, DateOnly tag, TimeOnly beginn, TimeOnly? ende, string von,
        CancellationToken ct = default)
    {
        var z = await db.Zeiteintraege.SingleAsync(x => x.Id == id, ct);
        if (z.Verworfen) throw new InvalidOperationException("Verworfene Einträge lassen sich nicht mehr ändern.");
        if (z.RechnungId is not null || z.DoubleOutRechnung is not null) throw new InvalidOperationException("Verrechnete Stunden bleiben unverändert.");
        await KundePruefenAsync(kundeId, ct);
        var text = Taetigkeit(taetigkeit);
        var start = Ortszeit.NachUtc(tag, beginn);
        DateTime? schluss = null;
        int? minuten = null;
        if (z.EndeUtc is null)
        {
            if (ende is not null) throw new InvalidOperationException("Die Stoppuhr läuft noch: zuerst stoppen, dann das Ende ändern.");
            if (start > zeit.GetUtcNow().UtcDateTime) throw new InvalidOperationException("Der Beginn liegt in der Zukunft.");
        }
        else
        {
            if (ende is not { } e) throw new InvalidOperationException("Bitte das Ende angeben.");
            schluss = Ortszeit.NachUtc(e <= beginn ? tag.AddDays(1) : tag, e);
            minuten = Zeiterfassung.Runden(schluss.Value - start, await einstellungen.AbrechnungstaktAsync(ct));
        }

        var namen = await db.Kunden.AsNoTracking().Where(k => k.Id == z.KundeId || k.Id == kundeId).ToDictionaryAsync(k => k.Id, k => k.Name, ct);
        string Name(int? k) => k is { } x ? namen.GetValueOrDefault(x, "?") : "Intern";
        var alt = Zeitspanne(z.Datum, z.StartUtc, z.EndeUtc);
        var neu = Zeitspanne(tag, start, schluss);
        var aenderungen = new List<string>();
        if (z.KundeId != kundeId) aenderungen.Add($"Kunde: {Name(z.KundeId)} → {Name(kundeId)}");
        if (z.Taetigkeit != text) aenderungen.Add($"Tätigkeit: {z.Taetigkeit} → {text}");
        if (alt != neu) aenderungen.Add($"Zeit: {alt} → {neu}");
        if (z.Minuten != minuten) aenderungen.Add($"Dauer: {z.Minuten} → {minuten} Min.");
        if (aenderungen.Count == 0) return false;

        z.KundeId = kundeId;
        z.Taetigkeit = text;
        z.Datum = tag;
        z.StartUtc = start;
        if (schluss is not null) { z.EndeUtc = schluss; z.Minuten = minuten; }
        Protokoll.Schreiben(db, zeit, von, "Zeiteintrag", id, "geändert", string.Join("; ", aenderungen));
        await db.SaveChangesAsync(ct);
        return true;
    }

    private static string Zeitspanne(DateOnly tag, DateTime startUtc, DateTime? endeUtc) =>
        $"{tag:dd.MM.yyyy} {Ortszeit.AusUtc(startUtc):HH\\:mm}–{(endeUtc is { } e ? Ortszeit.AusUtc(e).ToString("HH\\:mm") : "läuft")}";

    /// <summary>Verwirft einen offenen Eintrag (bleibt gespeichert, zählt nicht mehr). Verrechnete Einträge sind fest.</summary>
    public async Task VerwerfenAsync(int id, string von, CancellationToken ct = default)
    {
        var z = await db.Zeiteintraege.SingleAsync(x => x.Id == id, ct);
        if (z.RechnungId is not null || z.DoubleOutRechnung is not null) throw new InvalidOperationException("Verrechnete Stunden bleiben unverändert.");
        z.Verworfen = true;
        Protokoll.Schreiben(db, zeit, von, "Zeiteintrag", id, "verworfen", z.Taetigkeit);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Ordnet offene Stunden einer DoubleOut-Rechnung zu (Leistungen, die über DoubleOut abgerechnet werden).</summary>
    public async Task DoubleOutZuordnenAsync(IReadOnlyCollection<int> ids, string rechnungsnummer, string von, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(rechnungsnummer)) throw new InvalidOperationException("Die Rechnungsnummer fehlt.");
        var eintraege = await db.Zeiteintraege.Where(z => ids.Contains(z.Id)).ToListAsync(ct);
        if (eintraege.Any(z => z.Verworfen || z.KundeId is null || z.Minuten is null || z.RechnungId is not null || z.DoubleOutRechnung is not null))
            throw new InvalidOperationException("Nur offene, verrechenbare Stunden können zugeordnet werden.");
        foreach (var z in eintraege) z.DoubleOutRechnung = rechnungsnummer.Trim();
        Protokoll.Schreiben(db, zeit, von, "Zeiteintrag", null, "DoubleOut zugeordnet", $"{eintraege.Count} Einträge → {rechnungsnummer.Trim()}");
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Einträge (ohne verworfene) ab <paramref name="ab"/>, neueste zuerst; Kunde null = alle.</summary>
    public async Task<List<Zeitzeile>> ZeilenAsync(DateOnly ab, int? nurKunde = null, bool nurIntern = false, CancellationToken ct = default)
    {
        var namen = await db.Kunden.AsNoTracking().ToDictionaryAsync(k => k.Id, k => k.Name, ct);
        var nummern = await db.Rechnungen.AsNoTracking().Where(r => r.Nummer != null).ToDictionaryAsync(r => r.Id, r => r.Nummer!, ct);
        var q = db.Zeiteintraege.AsNoTracking().Where(z => !z.Verworfen && z.Datum >= ab);
        if (nurIntern) q = q.Where(z => z.KundeId == null);
        else if (nurKunde is { } k) q = q.Where(z => z.KundeId == k);
        var liste = await q.OrderByDescending(z => z.StartUtc).ToListAsync(ct);
        return liste.Select(z => new Zeitzeile(
                Posten(z, namen, nummern),
                TimeOnly.FromDateTime(Ortszeit.AusUtc(z.StartUtc)),
                z.EndeUtc is { } e ? TimeOnly.FromDateTime(Ortszeit.AusUtc(e)) : null))
            .ToList();
    }

    /// <summary>Alle Einträge als Rechenkern-Posten (für Kennzahlen und Übernahme in Rechnungen).</summary>
    public async Task<List<Zeitposten>> PostenAsync(CancellationToken ct = default)
    {
        var namen = await db.Kunden.AsNoTracking().ToDictionaryAsync(k => k.Id, k => k.Name, ct);
        var nummern = await db.Rechnungen.AsNoTracking().Where(r => r.Nummer != null).ToDictionaryAsync(r => r.Id, r => r.Nummer!, ct);
        return (await db.Zeiteintraege.AsNoTracking().Where(z => !z.Verworfen).ToListAsync(ct)).Select(z => Posten(z, namen, nummern)).ToList();
    }

    public Task<Dictionary<int, decimal>> StundensaetzeAsync(CancellationToken ct = default) =>
        db.Kunden.AsNoTracking().Where(k => k.Stundensatz != null).ToDictionaryAsync(k => k.Id, k => k.Stundensatz!.Value, ct);

    private static Zeitposten Posten(Zeiteintrag z, Dictionary<int, string> namen, Dictionary<int, string> nummern) =>
        new(z.Id, z.KundeId, z.KundeId is { } k ? namen.GetValueOrDefault(k, "?") : "Intern", z.Taetigkeit, z.Datum, z.Minuten,
            z.RechnungId is { } r ? nummern.GetValueOrDefault(r, "Entwurf") : z.DoubleOutRechnung);

    private async Task KundePruefenAsync(int? kundeId, CancellationToken ct)
    {
        if (kundeId is { } id && !await db.Kunden.AnyAsync(k => k.Id == id, ct)) throw new InvalidOperationException("Den Kunden gibt es nicht.");
    }

    private static string Taetigkeit(string t) =>
        string.IsNullOrWhiteSpace(t) ? throw new InvalidOperationException("Bitte die Tätigkeit angeben.") : t.Trim();
}
