using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Buchhaltung.Data.Entities;
using Buchhaltung.Engine.Rechnungen;
using Microsoft.EntityFrameworkCore;

namespace Buchhaltung.Data.Dienste;

/// <summary>Erzeugt das PDF einer Rechnung (in der Web-App mit SkiaSharp umgesetzt).</summary>
public interface IRechnungsPdf
{
    byte[] Erzeugen(Rechnungsinhalt inhalt, Briefkopf kopf);
}

/// <summary>Eine Zeile der Rechnungsliste.</summary>
public sealed record Rechnungszeile(
    int Id, Rechnungsart Art, Rechnungsstand Stand, string? Nummer, int KundeId, string Kunde, string Leistung, DateOnly Rechnungsdatum,
    DateOnly Faellig, decimal Betrag, decimal Bezahlt, DateOnly? BezahltAm, string? BezugNummer, string? StorniertDurch)
{
    public bool IstOffen => Stand == Rechnungsstand.Ausgestellt && Art == Rechnungsart.Rechnung && StorniertDurch is null && Bezahlt < Betrag;
}

/// <summary>
/// Eigene Rechnungen: Entwurf speichern, ausstellen (Nummer, Prüfsumme, PDF in der Belegablage, Stunden verrechnet), stornieren,
/// Gutschrift und Zahlungen. Ausgestellte Rechnungen werden nie geändert oder gelöscht; alles steht im Protokoll.
/// </summary>
public sealed class RechnungDienst(BuchhaltungDb db, TimeProvider zeit, Belegablage ablage, IRechnungsPdf pdf, EinstellungDienst einstellungen)
{
    public static readonly JsonSerializerOptions Json = new() { Converters = { new JsonStringEnumConverter() } };

    public static Rechnungsinhalt Lesen(Rechnung r) => JsonSerializer.Deserialize<Rechnungsinhalt>(r.Inhalt, Json)!;

    public async Task<List<Rechnungszeile>> ListeAsync(int jahr, CancellationToken ct = default)
    {
        var rechnungen = await db.Rechnungen.AsNoTracking().Include(r => r.Zahlungen)
            .Where(r => !r.Verworfen && (r.Rechnungsdatum.Year == jahr || r.Stand == Rechnungsstand.Entwurf))
            .ToListAsync(ct);
        var kunden = await db.Kunden.AsNoTracking().ToDictionaryAsync(k => k.Id, k => k.Name, ct);
        var nummern = await db.Rechnungen.AsNoTracking().Where(r => r.Nummer != null).ToDictionaryAsync(r => r.Id, r => r.Nummer!, ct);
        var storniert = rechnungen.Where(r => r.Art == Rechnungsart.Storno && r.BezugId is not null && r.Stand == Rechnungsstand.Ausgestellt)
            .ToDictionary(r => r.BezugId!.Value, r => r.Nummer!);
        return rechnungen.Select(r =>
            {
                var inhalt = Lesen(r);
                var leistung = inhalt.Positionen.Count switch
                {
                    0 => "",
                    1 => inhalt.Positionen[0].Text,
                    var n => $"{inhalt.Positionen[0].Text} und {n - 1} weitere",
                };
                return new Rechnungszeile(r.Id, r.Art, r.Stand, r.Nummer, r.KundeId, kunden.GetValueOrDefault(r.KundeId, "?"), leistung,
                    r.Rechnungsdatum, r.Faellig, r.Betrag, r.Zahlungen.Sum(z => z.Betrag), r.Zahlungen.Select(z => (DateOnly?)z.Datum).Max(),
                    r.BezugId is { } b ? nummern.GetValueOrDefault(b) : null, storniert.GetValueOrDefault(r.Id));
            })
            .OrderBy(z => z.Stand != Rechnungsstand.Entwurf).ThenByDescending(z => z.Rechnungsdatum).ThenByDescending(z => z.Nummer)
            .ToList();
    }

    public async Task<(Rechnung Rechnung, Rechnungsinhalt Inhalt)?> LadenAsync(int id, CancellationToken ct = default) =>
        await db.Rechnungen.AsNoTracking().SingleOrDefaultAsync(r => r.Id == id, ct) is { } r ? (r, Lesen(r)) : null;

    /// <summary>
    /// Speichert einen Entwurf (Id 0 = neu). Der Empfänger wird aus dem Kundenstamm übernommen. Aus der Arbeitszeit übernommene
    /// Einträge müssen offen sein und zum Kunden gehören. Liefert die Id.
    /// </summary>
    public async Task<int> EntwurfSpeichernAsync(int id, int kundeId, Rechnungsinhalt inhalt, string von, CancellationToken ct = default)
    {
        var kunde = await db.Kunden.AsNoTracking().SingleOrDefaultAsync(k => k.Id == kundeId, ct)
                    ?? throw new InvalidOperationException("Den Kunden gibt es nicht.");
        inhalt = inhalt with { Art = Rechnungsart.Rechnung, Nummer = null, Empfaenger = KundenDienst.Empfaenger(kunde), BezugNummer = null };
        await ZeiteintraegePruefenAsync(inhalt, kundeId, id, ct);
        await Lagerbuchung.PruefenAsync(db, inhalt, ct);

        Rechnung r;
        if (id == 0)
        {
            r = new Rechnung { Art = Rechnungsart.Rechnung, Stand = Rechnungsstand.Entwurf, AngelegtAmUtc = zeit.GetUtcNow().UtcDateTime };
            db.Rechnungen.Add(r);
        }
        else
        {
            r = await db.Rechnungen.SingleAsync(x => x.Id == id, ct);
            if (r.Stand != Rechnungsstand.Entwurf || r.Verworfen) throw new InvalidOperationException("Nur ein Entwurf kann geändert werden.");
        }
        Uebernehmen(r, kundeId, inhalt);
        await db.SaveChangesAsync(ct);
        Protokoll.Schreiben(db, zeit, von, "Rechnung", r.Id, id == 0 ? "Entwurf angelegt" : "Entwurf geändert", $"{kunde.Name}, {inhalt.Summe:0.00} €");
        await db.SaveChangesAsync(ct);
        return r.Id;
    }

    public async Task VerwerfenAsync(int id, string von, CancellationToken ct = default)
    {
        var r = await db.Rechnungen.SingleAsync(x => x.Id == id, ct);
        if (r.Stand != Rechnungsstand.Entwurf) throw new InvalidOperationException("Eine ausgestellte Rechnung kann nur storniert werden.");
        r.Verworfen = true;
        Protokoll.Schreiben(db, zeit, von, "Rechnung", id, "Entwurf verworfen");
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Stellt einen Entwurf aus: Prüfung, nächste Nummer, Inhalt einfrieren (SHA-256), PDF ablegen, übernommene Stunden als verrechnet
    /// markieren. Liefert die Fehler der Prüfung; leer = ausgestellt.
    /// </summary>
    public async Task<IReadOnlyList<string>> AusstellenAsync(int id, string von, CancellationToken ct = default)
    {
        var r = await db.Rechnungen.SingleAsync(x => x.Id == id, ct);
        if (r.Stand != Rechnungsstand.Entwurf || r.Verworfen) throw new InvalidOperationException("Die Rechnung ist schon ausgestellt.");
        var kunde = await db.Kunden.AsNoTracking().SingleAsync(k => k.Id == r.KundeId, ct);
        var inhalt = Lesen(r) with { Empfaenger = KundenDienst.Empfaenger(kunde) };
        var fehler = Rechnungspruefung.Pruefen(inhalt);
        if (fehler.Count > 0) return fehler;
        await ZeiteintraegePruefenAsync(inhalt, r.KundeId, r.Id, ct);
        await Lagerbuchung.PruefenAsync(db, inhalt, ct);

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await AusstellenIntern(r, inhalt, von, ct);
        var ids = inhalt.Positionen.SelectMany(p => p.ZeiteintragIds ?? []).ToList();
        if (ids.Count > 0)
            foreach (var z in await db.Zeiteintraege.Where(z => ids.Contains(z.Id)).ToListAsync(ct)) z.RechnungId = r.Id;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return [];
    }

    /// <summary>Storniert eine ausgestellte Rechnung mit einer Stornorechnung; verrechnete Stunden werden wieder offen. Liefert die Id des Stornos.</summary>
    public async Task<int> StornierenAsync(int id, DateOnly datum, string von, CancellationToken ct = default)
    {
        var r = await db.Rechnungen.AsNoTracking().SingleAsync(x => x.Id == id, ct);
        if (r.Art != Rechnungsart.Rechnung || r.Stand != Rechnungsstand.Ausgestellt)
            throw new InvalidOperationException("Nur eine ausgestellte Rechnung kann storniert werden.");
        if (await db.Rechnungen.AnyAsync(x => x.BezugId == id && x.Art == Rechnungsart.Storno && !x.Verworfen, ct))
            throw new InvalidOperationException("Die Rechnung ist schon storniert.");
        if (await db.Rechnungszahlungen.Where(z => z.RechnungId == id).SumAsync(z => z.Betrag, ct) != 0)
            throw new InvalidOperationException("Auf die Rechnung wurde schon gezahlt. Statt Storno eine Gutschrift ausstellen.");

        var storno = Storno.Stornorechnung(Lesen(r), datum);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var neu = new Rechnung { Art = Rechnungsart.Storno, Stand = Rechnungsstand.Entwurf, BezugId = id, AngelegtAmUtc = zeit.GetUtcNow().UtcDateTime };
        Uebernehmen(neu, r.KundeId, storno);
        db.Rechnungen.Add(neu);
        await db.SaveChangesAsync(ct);
        await AusstellenIntern(neu, storno, von, ct);
        // Über den Kontext statt ExecuteUpdate, damit schon geladene Einträge im selben Kontext nicht veraltet sind.
        var freizugeben = await db.Zeiteintraege.Where(z => z.RechnungId == id).ToListAsync(ct);
        foreach (var z in freizugeben) z.RechnungId = null;
        var frei = freizugeben.Count;
        if (frei > 0) Protokoll.Schreiben(db, zeit, von, "Zeiteintrag", null, "wieder offen", $"{frei} Einträge durch Storno von {r.Nummer}");
        // Pauschale Stunden bleiben pauschal, verlieren aber den Bezug zur stornierten Festpreis-Rechnung.
        foreach (var z in await db.Zeiteintraege.Where(z => z.PauschalRechnungId == id).ToListAsync(ct))
        {
            z.PauschalRechnungId = null;
            Protokoll.Schreiben(db, zeit, von, "Zeiteintrag", z.Id, "Pauschal-Rechnung gelöst", $"Pauschal-Rechnung: {r.Nummer} → keine (Storno)");
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return neu.Id;
    }

    /// <summary>Gutschrift zu einer ausgestellten Rechnung (Teilbetrag). Liefert die Id der Gutschrift.</summary>
    public async Task<int> GutschriftAsync(int id, DateOnly datum, string text, decimal betrag, string von, CancellationToken ct = default)
    {
        var r = await db.Rechnungen.AsNoTracking().SingleAsync(x => x.Id == id, ct);
        if (r.Art != Rechnungsart.Rechnung || r.Stand != Rechnungsstand.Ausgestellt)
            throw new InvalidOperationException("Eine Gutschrift braucht eine ausgestellte Rechnung.");
        var gutschrift = Storno.Gutschrift(Lesen(r), datum, text, betrag);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var neu = new Rechnung { Art = Rechnungsart.Gutschrift, Stand = Rechnungsstand.Entwurf, BezugId = id, AngelegtAmUtc = zeit.GetUtcNow().UtcDateTime };
        Uebernehmen(neu, r.KundeId, gutschrift);
        db.Rechnungen.Add(neu);
        await db.SaveChangesAsync(ct);
        await AusstellenIntern(neu, gutschrift, von, ct);
        await tx.CommitAsync(ct);
        return neu.Id;
    }

    /// <summary>Erfasst eine Zahlung. Eine falsche Zahlung wird mit negativem Betrag ausgeglichen, nie gelöscht.</summary>
    public async Task ZahlungErfassenAsync(int id, DateOnly datum, decimal betrag, string quelle, string von, CancellationToken ct = default)
    {
        var r = await db.Rechnungen.AsNoTracking().SingleAsync(x => x.Id == id, ct);
        if (r.Stand != Rechnungsstand.Ausgestellt) throw new InvalidOperationException("Zahlungen gibt es nur zu ausgestellten Rechnungen.");
        if (betrag == 0) throw new InvalidOperationException("Der Betrag darf nicht 0 sein.");
        db.Rechnungszahlungen.Add(new Rechnungszahlung
        {
            RechnungId = id, Datum = datum, Betrag = Engine.Geld.Runden(betrag), Quelle = quelle,
            AngelegtAmUtc = zeit.GetUtcNow().UtcDateTime, AngelegtVon = von,
        });
        Protokoll.Schreiben(db, zeit, von, "Rechnung", id, "Zahlung", $"{r.Nummer}: {betrag:0.00} € am {datum:dd.MM.yyyy} ({quelle})");
        await db.SaveChangesAsync(ct);
    }

    /// <summary>PDF einer Rechnung: ausgestellt aus der Belegablage (Prüfsumme wird kontrolliert), Entwurf frisch erzeugt.</summary>
    public async Task<(byte[] Inhalt, string Dateiname)> PdfAsync(int id, CancellationToken ct = default)
    {
        var r = await db.Rechnungen.AsNoTracking().SingleAsync(x => x.Id == id, ct);
        if (r.PdfDatei is { } datei)
        {
            var bytes = await ablage.LesenAsync(datei, ct);
            if (Belegablage.Pruefsumme(bytes) != r.PdfPruefsumme)
                throw new InvalidOperationException($"Das PDF von {r.Nummer} wurde verändert (Prüfsumme stimmt nicht).");
            return (bytes, $"{r.Nummer}.pdf");
        }
        var kunde = await db.Kunden.AsNoTracking().SingleAsync(k => k.Id == r.KundeId, ct);
        var inhalt = Lesen(r) with { Empfaenger = KundenDienst.Empfaenger(kunde) };
        return (pdf.Erzeugen(inhalt, await einstellungen.BriefkopfAsync(ct)), "Entwurf.pdf");
    }

    /// <summary>Prüfsumme über den gespeicherten Inhalt (zum Nachweis, dass eine ausgestellte Rechnung unverändert ist).</summary>
    public static string InhaltPruefsumme(string inhalt) => Belegablage.Pruefsumme(Encoding.UTF8.GetBytes(inhalt));

    private async Task AusstellenIntern(Rechnung r, Rechnungsinhalt inhalt, string von, CancellationToken ct)
    {
        var jahr = inhalt.Rechnungsdatum.Year;
        var vorhanden = await db.Rechnungen.Where(x => x.Nummer != null && x.Nummer.StartsWith($"{Rechnungsnummer.Vorsilbe}-{jahr}-"))
            .Select(x => x.Nummer).ToListAsync(ct);
        var nummer = Rechnungsnummer.Naechste(jahr, vorhanden);
        inhalt = inhalt with { Nummer = nummer };
        Uebernehmen(r, r.KundeId, inhalt);
        r.Stand = Rechnungsstand.Ausgestellt;
        r.Nummer = nummer;
        r.Pruefsumme = InhaltPruefsumme(r.Inhalt);
        r.AusgestelltAmUtc = zeit.GetUtcNow().UtcDateTime;
        r.AusgestelltVon = von;
        var bytes = pdf.Erzeugen(inhalt, await einstellungen.BriefkopfAsync(ct));
        r.PdfDatei = $"rechnungen/{jahr}/{nummer}.pdf";
        r.PdfPruefsumme = await ablage.AblegenAsync(r.PdfDatei, bytes, ct);
        Protokoll.Schreiben(db, zeit, von, "Rechnung", r.Id, $"{Rechnungstexte.Titel(inhalt.Art)} ausgestellt",
            $"{nummer}, {inhalt.Empfaenger.Name}, {inhalt.Summe:0.00} €{(inhalt.BezugNummer is { } b ? $", Bezug {b}" : "")}");
        // Artikel ab- bzw. beim Storno zurückbuchen (gleiche Transaktion).
        await Lagerbuchung.RechnungAsync(db, zeit, r, inhalt, von, ct);
        await db.SaveChangesAsync(ct);
    }

    private static void Uebernehmen(Rechnung r, int kundeId, Rechnungsinhalt inhalt)
    {
        r.KundeId = kundeId;
        r.Rechnungsdatum = inhalt.Rechnungsdatum;
        r.Faellig = inhalt.Faellig;
        r.Betrag = inhalt.Summe;
        r.Inhalt = JsonSerializer.Serialize(inhalt, Json);
    }

    private async Task ZeiteintraegePruefenAsync(Rechnungsinhalt inhalt, int kundeId, int rechnungId, CancellationToken ct)
    {
        var ids = inhalt.Positionen.SelectMany(p => p.ZeiteintragIds ?? []).ToList();
        if (ids.Count == 0) return;
        if (ids.Count != ids.Distinct().Count()) throw new InvalidOperationException("Ein Zeiteintrag ist mehrfach in der Rechnung.");
        var eintraege = await db.Zeiteintraege.AsNoTracking().Where(z => ids.Contains(z.Id)).ToListAsync(ct);
        if (eintraege.Count != ids.Count || eintraege.Any(z => z.Verworfen || z.KundeId != kundeId || z.Minuten is null))
            throw new InvalidOperationException("Übernommene Stunden passen nicht zum Kunden oder gibt es nicht mehr.");
        if (eintraege.Any(z => z.DoubleOutRechnung is not null || (z.RechnungId is not null && z.RechnungId != rechnungId)))
            throw new InvalidOperationException("Übernommene Stunden sind schon verrechnet.");
        if (eintraege.Any(z => z.Pauschal))
            throw new InvalidOperationException("Pauschal markierte Stunden werden nicht nach Stunden verrechnet. Zuerst „pauschal“ aufheben.");
    }
}
