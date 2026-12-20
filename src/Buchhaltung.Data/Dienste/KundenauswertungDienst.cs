using Buchhaltung.Engine.Auswertung;
using Microsoft.EntityFrameworkCore;

namespace Buchhaltung.Data.Dienste;

/// <summary>
/// Auswertung je Kunde und Jahr: eigene Rechnungen und DoubleOut-Rechnungen, Zahlungen und Arbeitszeit. DoubleOut-Rechnungen werden über
/// die beim Import gemerkte Kunden-Nummer zugeordnet, sonst über den Namen im Kundenstamm. Nur lesend.
/// </summary>
public sealed class KundenauswertungDienst(BuchhaltungDb db, EinnahmenDienst einnahmen, ArbeitszeitDienst arbeitszeit)
{
    public async Task<Kundenauswertungsergebnis> JahrAsync(int jahr, CancellationToken ct = default)
    {
        var kunden = await db.Kunden.AsNoTracking().Select(k => new { k.Id, k.Name }).ToListAsync(ct);
        var nachName = kunden.GroupBy(k => k.Name.Trim().ToLowerInvariant()).ToDictionary(g => g.Key, g => g.Min(k => k.Id));
        var eigeneKunden = await db.Rechnungen.AsNoTracking().Where(r => r.Nummer != null).ToDictionaryAsync(r => r.Id, r => (int?)r.KundeId, ct);
        var doKunden = await db.DoubleOutRechnungen.AsNoTracking().ToDictionaryAsync(r => r.Id, r => r.KundeId, ct);

        int? KundeVon(Einnahmezeile z)
        {
            var id = z.Quelle == Einnahmequelle.Eigen ? eigeneKunden.GetValueOrDefault(z.Id) : doKunden.GetValueOrDefault(z.Id);
            return id ?? (nachName.TryGetValue(z.Kunde.Trim().ToLowerInvariant(), out var n) ? n : null);
        }

        var rechnungen = (await einnahmen.ZeilenAsync(jahr, ct))
            .Select(z => new Kundenrechnung(KundeVon(z), z.Kunde, z.Rechnungsdatum, z.Betrag, z.Storniert, z.BezahltImJahr, z.Offen))
            .ToList();
        var namen = kunden.ToDictionary(k => k.Id, k => k.Name);
        // Name aus dem Kundenstamm, damit eigene und DoubleOut-Rechnungen gleich heißen.
        rechnungen = rechnungen.Select(r => r.KundeId is { } id && namen.TryGetValue(id, out var n) ? r with { Kunde = n } : r).ToList();
        return Kundenauswertung.Rechnen(jahr, rechnungen, await arbeitszeit.PostenAsync(ct), await arbeitszeit.StundensaetzeAsync(ct));
    }
}
