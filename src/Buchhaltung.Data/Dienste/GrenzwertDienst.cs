using Buchhaltung.Data.Entities;
using Buchhaltung.Data.Vorlagen;
using Buchhaltung.Engine.Grenzwerte;
using Microsoft.EntityFrameworkCore;

namespace Buchhaltung.Data.Dienste;

public enum Grenzwertaenderungsart { Angelegt, Bestaetigt, Geaendert }

/// <summary>Eine Zeile im Protokoll der Grenzwerte.</summary>
public sealed record Grenzwertaenderung(DateTime ZeitUtc, GrenzwertArt Art, Grenzwertaenderungsart Aenderung, decimal? Alt, decimal Neu, string? Quelle, string Von);

/// <summary>Grenzwerte je Jahr lesen, ein Jahr aus Vorjahr/Vorlage anlegen und Werte bestätigen oder ändern.</summary>
public sealed class GrenzwertDienst(BuchhaltungDb db, TimeProvider zeit)
{
    /// <summary>Ein Jahr wird nur einmal gleichzeitig angelegt (Menü und Seite fragen beim ersten Aufruf parallel).</summary>
    private static readonly SemaphoreSlim Anlegen = new(1, 1);

    /// <summary>Gültige Fassungen eines Jahres (ohne Nachfolger); null, wenn das Jahr noch nicht angelegt ist.</summary>
    public async Task<Jahresgrenzwerte?> LadenAsync(int jahr, CancellationToken ct = default)
    {
        var eintraege = await Gueltig(jahr).ToListAsync(ct);
        if (eintraege.GroupBy(e => e.Art).Any(g => g.Count() > 1)) eintraege = await DoppelteZusammenfuehrenAsync(jahr, ct);
        return eintraege.Count == 0
            ? null
            : new Jahresgrenzwerte(jahr, eintraege.Select(e => new Grenzwert(e.Jahr, e.Art, e.Wert, e.Bestaetigt)));
    }

    /// <summary>
    /// Legt ein Jahr mit Vorschlagswerten an (aus dem Vorjahr, sonst aus der Vorlage). Ist das Jahr schon angelegt, werden nur fehlende
    /// Arten ergänzt; bestehende Werte bleiben unverändert. Liefert die Zahl der neu angelegten Werte.
    /// </summary>
    public async Task<int> JahrAnlegenAsync(int jahr, string von, CancellationToken ct = default)
    {
        await Anlegen.WaitAsync(ct);
        try { return await JahrAnlegenIntern(jahr, von, ct); }
        finally { Anlegen.Release(); }
    }

    private async Task<int> JahrAnlegenIntern(int jahr, string von, CancellationToken ct)
    {
        var vorhanden = await Gueltig(jahr).Select(e => e.Art).ToListAsync(ct);
        var vorjahr = await LadenAsync(jahr - 1, ct);
        var vorlage = Vorlage.Grenzwerte();
        var quelleAusVorlage = vorlage.Where(v => v.Jahr is null || v.Jahr == jahr)
            .GroupBy(v => v.Art).ToDictionary(g => g.Key, g => g.OrderBy(v => v.Jahr is null).First().Quelle);
        var fuerJahr = vorlage.Where(v => v.Jahr == jahr).Select(v => v.Art).ToHashSet();
        var vorschlaege = GrenzwertVorschlag.Fuer(jahr, vorjahr, vorlage.Select(v => new GrenzwertVorlage(v.Art, v.Wert, v.Jahr)));

        var jetzt = zeit.GetUtcNow().UtcDateTime;
        var neu = 0;
        foreach (var v in vorschlaege.Where(v => !vorhanden.Contains(v.Art)))
        {
            var ausVorjahr = !fuerJahr.Contains(v.Art) && vorjahr?.Alle.Any(w => w.Art == v.Art) == true;
            db.Grenzwerte.Add(new GrenzwertEintrag
            {
                Jahr = jahr, Art = v.Art, Wert = v.Wert, Bestaetigt = false,
                Quelle = ausVorjahr ? $"Vorjahr {jahr - 1}" : $"Vorlage: {quelleAusVorlage.GetValueOrDefault(v.Art)}",
                AngelegtAmUtc = jetzt, AngelegtVon = von,
            });
            neu++;
        }
        if (neu > 0) Protokoll.Schreiben(db, zeit, von, "Grenzwert", jahr, "Jahr angelegt", $"{neu} Vorschlagswerte");
        await db.SaveChangesAsync(ct);
        return neu;
    }

    /// <summary>
    /// Bestätigt einen Wert (gleicher oder neuer Betrag). Legt immer eine neue Fassung an; die bisherige bleibt als Protokoll erhalten.
    /// </summary>
    public async Task BestaetigenAsync(int jahr, GrenzwertArt art, decimal wert, string von, string? quelle, CancellationToken ct = default)
    {
        if (Grenzwerttexte.Fehler(art, wert) is { } fehler) throw new InvalidOperationException(fehler);
        var alt = await Gueltig(jahr).SingleOrDefaultAsync(e => e.Art == art, ct)
                  ?? throw new InvalidOperationException($"Für {jahr} gibt es noch keinen Wert {art}. Zuerst das Jahr anlegen.");
        if (art is GrenzwertArt.AmpelGelbProzent or GrenzwertArt.AmpelRotProzent)
        {
            var andere = await Gueltig(jahr).SingleOrDefaultAsync(e => e.Art == (art == GrenzwertArt.AmpelGelbProzent ? GrenzwertArt.AmpelRotProzent : GrenzwertArt.AmpelGelbProzent), ct);
            if (andere is not null && (art == GrenzwertArt.AmpelGelbProzent ? wert > andere.Wert : wert < andere.Wert))
                throw new InvalidOperationException("Die Ampel muss früher gelb als rot werden (gelb ≤ rot).");
        }

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var neu = new GrenzwertEintrag
        {
            Jahr = jahr, Art = art, Wert = wert, Bestaetigt = true, Quelle = quelle ?? alt.Quelle,
            AngelegtAmUtc = zeit.GetUtcNow().UtcDateTime, AngelegtVon = von,
        };
        db.Grenzwerte.Add(neu);
        await db.SaveChangesAsync(ct);
        alt.ErsetztDurchId = neu.Id;
        Protokoll.Schreiben(db, zeit, von, "Grenzwert", $"{jahr} {art}", alt.Wert == wert ? "bestätigt" : "geändert",
            alt.Wert == wert ? $"{wert:0.00}" : $"{alt.Wert:0.00} → {wert:0.00}");
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    /// <summary>Alle Fassungen einer Art in zeitlicher Reihenfolge (Protokoll).</summary>
    public Task<List<GrenzwertEintrag>> VerlaufAsync(int jahr, GrenzwertArt art, CancellationToken ct = default) =>
        db.Grenzwerte.AsNoTracking().Where(e => e.Jahr == jahr && e.Art == art).OrderBy(e => e.Id).ToListAsync(ct);

    /// <summary>Jahre, für die es Grenzwerte gibt (absteigend).</summary>
    public Task<List<int>> JahreAsync(CancellationToken ct = default) =>
        db.Grenzwerte.AsNoTracking().Select(e => e.Jahr).Distinct().OrderByDescending(j => j).ToListAsync(ct);

    /// <summary>Gültige Fassungen eines Jahres mit Herkunft und Zeitpunkt.</summary>
    public async Task<List<GrenzwertEintrag>> GueltigeAsync(int jahr, CancellationToken ct = default) =>
        (await Gueltig(jahr).AsNoTracking().ToListAsync(ct)).OrderBy(e => (int)e.Art).ToList();

    /// <summary>
    /// Protokoll eines Jahres aus der Kette der Fassungen, neueste zuerst: „angelegt“ (Vorschlag), „bestätigt“ (gleicher Wert)
    /// oder „geändert“ (alter → neuer Wert).
    /// </summary>
    public async Task<List<Grenzwertaenderung>> ProtokollAsync(int jahr, CancellationToken ct = default)
    {
        var alle = await db.Grenzwerte.AsNoTracking().Where(e => e.Jahr == jahr).ToListAsync(ct);
        // Nach dem Zusammenführen doppelter Werte kann eine Fassung mehrere Vorgänger haben; es zählt der jüngste.
        var vorgaenger = alle.Where(e => e.ErsetztDurchId != null).GroupBy(e => e.ErsetztDurchId!.Value).ToDictionary(g => g.Key, g => g.MaxBy(e => e.Id)!);
        return alle.Select(e => vorgaenger.TryGetValue(e.Id, out var alt)
                ? new Grenzwertaenderung(e.AngelegtAmUtc, e.Art, alt.Wert == e.Wert ? Grenzwertaenderungsart.Bestaetigt : Grenzwertaenderungsart.Geaendert, alt.Wert, e.Wert, e.Quelle, e.AngelegtVon)
                : new Grenzwertaenderung(e.AngelegtAmUtc, e.Art, Grenzwertaenderungsart.Angelegt, null, e.Wert, e.Quelle, e.AngelegtVon))
            .OrderByDescending(a => a.ZeitUtc).ThenByDescending(a => a.Art).ToList();
    }

    /// <summary>
    /// Bereinigt doppelt angelegte Werte eines Jahres (früher möglich, wenn zwei Aufrufe das Jahr gleichzeitig anlegten): Es bleibt der
    /// bestätigte, sonst der jüngste; die anderen bekommen ihn als Nachfolger. Nichts wird gelöscht.
    /// </summary>
    private async Task<List<GrenzwertEintrag>> DoppelteZusammenfuehrenAsync(int jahr, CancellationToken ct)
    {
        var gueltig = await Gueltig(jahr).ToListAsync(ct);
        foreach (var g in gueltig.GroupBy(e => e.Art).Where(g => g.Count() > 1))
        {
            var bleibt = g.OrderByDescending(e => e.Bestaetigt).ThenByDescending(e => e.Id).First();
            foreach (var e in g.Where(e => e != bleibt)) e.ErsetztDurchId = bleibt.Id;
            Protokoll.Schreiben(db, zeit, "System", "Grenzwert", $"{jahr} {g.Key}", "doppelt angelegt, zusammengeführt", $"{g.Count()} Fassungen, gilt {bleibt.Wert:0.00}");
        }
        await db.SaveChangesAsync(ct);
        return await Gueltig(jahr).ToListAsync(ct);
    }

    private IQueryable<GrenzwertEintrag> Gueltig(int jahr) =>
        db.Grenzwerte.Where(e => e.Jahr == jahr && e.ErsetztDurchId == null);
}
