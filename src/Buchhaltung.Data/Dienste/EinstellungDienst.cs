using System.Globalization;
using System.Text.Json;
using Buchhaltung.Data.Entities;
using Buchhaltung.Engine.Rechnungen;
using Microsoft.EntityFrameworkCore;

namespace Buchhaltung.Data.Dienste;

/// <summary>Einstellungen der Buchhaltung. Jede Änderung steht im Protokoll (alter und neuer Wert).</summary>
public sealed class EinstellungDienst(BuchhaltungDb db, TimeProvider zeit)
{
    public const string Abrechnungstakt = "Arbeitszeit.Abrechnungstakt";
    public const string Firma = "Firma.Angaben";
    public const string Farbschema = "Oberflaeche.Farbschema";
    public const string Zahlungsziel = "Rechnung.ZahlungszielTage";
    public const string Schlusstext = "Rechnung.Schlusstext";

    public const int StandardTakt = 15;
    public const int StandardZahlungsziel = 14;

    public async Task<string?> LesenAsync(string schluessel, CancellationToken ct = default) =>
        (await db.Einstellungen.AsNoTracking().SingleOrDefaultAsync(e => e.Schluessel == schluessel, ct))?.Wert;

    public async Task SetzenAsync(string schluessel, string wert, string von, CancellationToken ct = default)
    {
        var e = await db.Einstellungen.SingleOrDefaultAsync(x => x.Schluessel == schluessel, ct);
        if (e?.Wert == wert) return;
        Protokoll.Schreiben(db, zeit, von, "Einstellung", schluessel, "geändert", $"{e?.Wert ?? "(leer)"} → {wert}");
        if (e is null) db.Einstellungen.Add(new Einstellung { Schluessel = schluessel, Wert = wert });
        else e.Wert = wert;
        await db.SaveChangesAsync(ct);
    }

    public async Task<int> AbrechnungstaktAsync(CancellationToken ct = default) =>
        int.TryParse(await LesenAsync(Abrechnungstakt, ct), CultureInfo.InvariantCulture, out var t) && t >= 1 ? t : StandardTakt;

    public async Task<int> ZahlungszielAsync(CancellationToken ct = default) =>
        int.TryParse(await LesenAsync(Zahlungsziel, ct), CultureInfo.InvariantCulture, out var t) && t >= 0 ? t : StandardZahlungsziel;

    public async Task<string> FarbschemaAsync(CancellationToken ct = default) => await LesenAsync(Farbschema, ct) ?? "rot";

    public async Task<Firmenangaben> FirmaAsync(CancellationToken ct = default) =>
        await LesenAsync(Firma, ct) is { } json ? JsonSerializer.Deserialize<Firmenangaben>(json) ?? new() : new();

    public Task FirmaSetzenAsync(Firmenangaben f, string von, CancellationToken ct = default) =>
        SetzenAsync(Firma, JsonSerializer.Serialize(f), von, ct);
}
