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
    public const string Logo = "Firma.Logo";
    public const string DoubleOut = "DoubleOut.Verbindung";
    public const string DoubleOutSchluessel = "DoubleOut.Schluessel";

    public const int StandardTakt = 15;
    public const int StandardZahlungsziel = 14;

    public async Task<string?> LesenAsync(string schluessel, CancellationToken ct = default) =>
        (await db.Einstellungen.AsNoTracking().SingleOrDefaultAsync(e => e.Schluessel == schluessel, ct))?.Wert;

    /// <param name="geheim">Wert nicht ins Protokoll schreiben (z. B. verschlüsselter Schlüssel), nur dass er geändert wurde.</param>
    public async Task SetzenAsync(string schluessel, string wert, string von, CancellationToken ct = default, bool geheim = false)
    {
        var e = await db.Einstellungen.SingleOrDefaultAsync(x => x.Schluessel == schluessel, ct);
        if (e?.Wert == wert) return;
        Protokoll.Schreiben(db, zeit, von, "Einstellung", schluessel, "geändert", geheim ? "(geheimer Wert geändert)" : $"{e?.Wert ?? "(leer)"} → {wert}");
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

    public async Task FarbschemaSetzenAsync(string schema, string von, CancellationToken ct = default) =>
        await SetzenAsync(Farbschema, schema, von, ct);

    /// <summary>Firmenangaben, Farbschema und Logo für PDFs und Exporte.</summary>
    public async Task<Briefkopf> BriefkopfAsync(CancellationToken ct = default) =>
        new(await FirmaAsync(ct), await FarbschemaAsync(ct), (await LogoAsync(ct))?.Inhalt);

    public Task<Bild?> LogoAsync(CancellationToken ct = default) =>
        db.Bilder.AsNoTracking().SingleOrDefaultAsync(b => b.Schluessel == Logo, ct);

    /// <summary>Speichert das (schon aufbereitete) Logo. Das alte wird ersetzt; das Protokoll hält beide Prüfsummen fest.</summary>
    public async Task LogoSetzenAsync(byte[] inhalt, string typ, string von, CancellationToken ct = default)
    {
        var b = await db.Bilder.SingleOrDefaultAsync(x => x.Schluessel == Logo, ct);
        var summe = Belegablage.Pruefsumme(inhalt);
        if (b?.Pruefsumme == summe) return;
        Protokoll.Schreiben(db, zeit, von, "Einstellung", Logo, b is null ? "Logo hochgeladen" : "Logo ersetzt",
            $"{b?.Pruefsumme ?? "(keins)"} → {summe}, {inhalt.Length / 1024} KB");
        if (b is null) db.Bilder.Add(b = new Bild { Schluessel = Logo });
        b.Inhalt = inhalt;
        b.Typ = typ;
        b.Pruefsumme = summe;
        b.GeaendertAmUtc = zeit.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
    }

    public async Task LogoEntfernenAsync(string von, CancellationToken ct = default)
    {
        var b = await db.Bilder.SingleOrDefaultAsync(x => x.Schluessel == Logo, ct);
        if (b is null) return;
        Protokoll.Schreiben(db, zeit, von, "Einstellung", Logo, "Logo entfernt", b.Pruefsumme);
        db.Bilder.Remove(b);
        await db.SaveChangesAsync(ct);
    }

    public async Task<DoubleOutVerbindung> DoubleOutAsync(CancellationToken ct = default) =>
        await LesenAsync(DoubleOut, ct) is { } json ? JsonSerializer.Deserialize<DoubleOutVerbindung>(json) ?? new() : new();

    public Task DoubleOutSetzenAsync(DoubleOutVerbindung v, string von, CancellationToken ct = default) =>
        SetzenAsync(DoubleOut, JsonSerializer.Serialize(v), von, ct);
}

/// <summary>Was auf PDFs und Exporten oben steht.</summary>
public sealed record Briefkopf(Firmenangaben Firma, string Farbschema, byte[]? Logo);

/// <summary>Keine Verbindung; anderer Server über HTTPS (nur abholen); gleicher Server über 127.0.0.1 (beide Richtungen);
/// andere VM im internen Netz des eigenen Servers (private Adresse, http erlaubt, nur abholen).</summary>
public enum DoubleOutArt { Keine, Https, GleicherServer, InternesNetz }
public enum DoubleOutTakt { NurVonHand, Stuendlich, Taeglich }

/// <summary>
/// Verbindung zur DoubleOut-Service-Instanz. Anderer Server: nur abholen (Pull). Gleicher Server (127.0.0.1): beide Richtungen.
/// Der Schlüssel liegt verschlüsselt unter <see cref="EinstellungDienst.DoubleOutSchluessel"/>.
/// </summary>
public sealed record DoubleOutVerbindung(DoubleOutArt Art = DoubleOutArt.Keine, string? Adresse = null, DoubleOutTakt Takt = DoubleOutTakt.NurVonHand,
    DateTime? ZuletztGeprueftUtc = null, bool? ZuletztErreichbar = null);
