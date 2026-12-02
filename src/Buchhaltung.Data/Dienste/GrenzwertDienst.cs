using Buchhaltung.Data.Entities;
using Buchhaltung.Data.Vorlagen;
using Buchhaltung.Engine.Grenzwerte;
using Microsoft.EntityFrameworkCore;

namespace Buchhaltung.Data.Dienste;

/// <summary>Grenzwerte je Jahr lesen, ein Jahr aus Vorjahr/Vorlage anlegen und Werte bestätigen oder ändern.</summary>
public sealed class GrenzwertDienst(BuchhaltungDb db, TimeProvider zeit)
{
    /// <summary>Gültige Fassungen eines Jahres (ohne Nachfolger); null, wenn das Jahr noch nicht angelegt ist.</summary>
    public async Task<Jahresgrenzwerte?> LadenAsync(int jahr, CancellationToken ct = default)
    {
        var eintraege = await Gueltig(jahr).ToListAsync(ct);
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
        var vorhanden = await Gueltig(jahr).Select(e => e.Art).ToListAsync(ct);
        var vorjahr = await LadenAsync(jahr - 1, ct);
        var vorlage = Vorlage.Grenzwerte();
        var quelleAusVorlage = vorlage.ToDictionary(v => v.Art, v => v.Quelle);
        var vorschlaege = GrenzwertVorschlag.Fuer(jahr, vorjahr, vorlage.Select(v => new GrenzwertVorlage(v.Art, v.Wert)));

        var jetzt = zeit.GetUtcNow().UtcDateTime;
        var neu = 0;
        foreach (var v in vorschlaege.Where(v => !vorhanden.Contains(v.Art)))
        {
            var ausVorjahr = vorjahr?.Alle.Any(w => w.Art == v.Art) == true;
            db.Grenzwerte.Add(new GrenzwertEintrag
            {
                Jahr = jahr, Art = v.Art, Wert = v.Wert, Bestaetigt = false,
                Quelle = ausVorjahr ? $"Vorjahr {jahr - 1}" : $"Vorlage: {quelleAusVorlage.GetValueOrDefault(v.Art)}",
                AngelegtAmUtc = jetzt, AngelegtVon = von,
            });
            neu++;
        }
        await db.SaveChangesAsync(ct);
        return neu;
    }

    /// <summary>
    /// Bestätigt einen Wert (gleicher oder neuer Betrag). Legt immer eine neue Fassung an; die bisherige bleibt als Protokoll erhalten.
    /// </summary>
    public async Task BestaetigenAsync(int jahr, GrenzwertArt art, decimal wert, string von, string? quelle, CancellationToken ct = default)
    {
        var alt = await Gueltig(jahr).SingleOrDefaultAsync(e => e.Art == art, ct)
                  ?? throw new InvalidOperationException($"Für {jahr} gibt es noch keinen Wert {art}. Zuerst das Jahr anlegen.");

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var neu = new GrenzwertEintrag
        {
            Jahr = jahr, Art = art, Wert = wert, Bestaetigt = true, Quelle = quelle ?? alt.Quelle,
            AngelegtAmUtc = zeit.GetUtcNow().UtcDateTime, AngelegtVon = von,
        };
        db.Grenzwerte.Add(neu);
        await db.SaveChangesAsync(ct);
        alt.ErsetztDurchId = neu.Id;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    /// <summary>Alle Fassungen einer Art in zeitlicher Reihenfolge (Protokoll).</summary>
    public Task<List<GrenzwertEintrag>> VerlaufAsync(int jahr, GrenzwertArt art, CancellationToken ct = default) =>
        db.Grenzwerte.AsNoTracking().Where(e => e.Jahr == jahr && e.Art == art).OrderBy(e => e.Id).ToListAsync(ct);

    private IQueryable<GrenzwertEintrag> Gueltig(int jahr) =>
        db.Grenzwerte.Where(e => e.Jahr == jahr && e.ErsetztDurchId == null);
}
