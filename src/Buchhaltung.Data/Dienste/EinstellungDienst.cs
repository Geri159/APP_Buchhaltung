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
    /// <summary>Logo für dunklen Hintergrund, nur für das App-Symbol (helle Schrift/Linien). Optional.</summary>
    public const string LogoDunkel = "Firma.LogoDunkel";
    public const string DoubleOut = "DoubleOut.Verbindung";
    public const string DoubleOutSchluessel = "DoubleOut.Schluessel";
    public const string E1aZuordnung = "Auswertung.E1aZuordnung";
    public const string Mail = "Mail.Verbindung";
    public const string MailPasswort = "Mail.Passwort";
    public const string MailVorlage = "Mail.Rechnungsvorlage";
    public const string Mahnstufen = "Mahnwesen.Stufen";
    public const string Routendienst = "Fahrten.Routendienst";
    public const string OrsSchluessel = "Fahrten.OrsSchluessel";

    public const int StandardTakt = 15;
    public const int StandardZahlungsziel = 14;

    public async Task<string?> LesenAsync(string schluessel, CancellationToken ct = default) =>
        (await db.Einstellungen.AsNoTracking().SingleOrDefaultAsync(e => e.Schluessel == schluessel, ct))?.Wert;

    /// <summary>Eintrag ins Protokoll ohne Änderung einer Einstellung (z. B. „Update beauftragt“).</summary>
    public async Task ProtokollierenAsync(string von, string bereich, string aktion, string? text, CancellationToken ct = default)
    {
        Protokoll.Schreiben(db, zeit, von, bereich, null, aktion, text);
        await db.SaveChangesAsync(ct);
    }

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

    /// <summary>Zuordnung Kategorie → E1a-Kennzahl; ohne Einstellung der Vorschlag.</summary>
    public async Task<Buchhaltung.Engine.Auswertung.E1aZuordnung> E1aAsync(CancellationToken ct = default)
    {
        if (await LesenAsync(E1aZuordnung, ct) is not { } json) return Buchhaltung.Engine.Auswertung.E1aZuordnung.Vorschlag;
        try
        {
            var d = JsonSerializer.Deserialize<E1aDaten>(json);
            return d is null ? Buchhaltung.Engine.Auswertung.E1aZuordnung.Vorschlag : new(d.Kennzahlen.ToDictionary(), d.Kategorien.ToDictionary(), d.Abgang);
        }
        catch (JsonException)
        {
            return Buchhaltung.Engine.Auswertung.E1aZuordnung.Vorschlag;
        }
    }

    public async Task E1aSetzenAsync(Buchhaltung.Engine.Auswertung.E1aZuordnung z, string von, CancellationToken ct = default)
    {
        if (z.Fehler() is { Count: > 0 } f) throw new InvalidOperationException(string.Join(" ", f));
        var daten = new E1aDaten(z.Kennzahlen.OrderBy(x => x.Key).ToDictionary(x => x.Key, x => x.Value.Trim()),
            z.Kategorien.Where(x => x.Value != Buchhaltung.Engine.Auswertung.E1a.Uebrige).OrderBy(x => x.Key).ToDictionary(), z.Abgang);
        await SetzenAsync(E1aZuordnung, JsonSerializer.Serialize(daten), von, ct);
    }

    private sealed record E1aDaten(Dictionary<string, string> Kennzahlen, Dictionary<string, string> Kategorien, string Abgang);

    public async Task FarbschemaSetzenAsync(string schema, string von, CancellationToken ct = default) =>
        await SetzenAsync(Farbschema, schema, von, ct);

    /// <summary>Firmenangaben, Farbschema und Logo für PDFs und Exporte.</summary>
    public async Task<Briefkopf> BriefkopfAsync(CancellationToken ct = default) =>
        new(await FirmaAsync(ct), await FarbschemaAsync(ct), (await LogoAsync(ct))?.Inhalt);

    /// <summary>Logo nach Schlüssel: <see cref="Logo"/> (Vorgabe) oder <see cref="LogoDunkel"/>.</summary>
    public Task<Bild?> LogoAsync(CancellationToken ct = default) => LogoAsync(Logo, ct);

    public Task<Bild?> LogoAsync(string schluessel, CancellationToken ct = default)
    {
        Pruefen(schluessel);
        return db.Bilder.AsNoTracking().SingleOrDefaultAsync(b => b.Schluessel == schluessel, ct);
    }

    private static string Pruefen(string schluessel) =>
        schluessel is Logo or LogoDunkel ? schluessel : throw new ArgumentOutOfRangeException(nameof(schluessel));

    /// <summary>Speichert das (schon aufbereitete) Logo. Das alte wird ersetzt; das Protokoll hält beide Prüfsummen fest.</summary>
    public Task LogoSetzenAsync(byte[] inhalt, string typ, string von, CancellationToken ct = default) =>
        LogoSetzenAsync(Logo, inhalt, typ, von, ct);

    public async Task LogoSetzenAsync(string schluessel, byte[] inhalt, string typ, string von, CancellationToken ct = default)
    {
        Pruefen(schluessel);
        var b = await db.Bilder.SingleOrDefaultAsync(x => x.Schluessel == schluessel, ct);
        var summe = Belegablage.Pruefsumme(inhalt);
        if (b?.Pruefsumme == summe) return;
        Protokoll.Schreiben(db, zeit, von, "Einstellung", schluessel, b is null ? "Logo hochgeladen" : "Logo ersetzt",
            $"{b?.Pruefsumme ?? "(keins)"} → {summe}, {inhalt.Length / 1024} KB");
        if (b is null) db.Bilder.Add(b = new Bild { Schluessel = schluessel });
        b.Inhalt = inhalt;
        b.Typ = typ;
        b.Pruefsumme = summe;
        b.GeaendertAmUtc = zeit.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
    }

    public Task LogoEntfernenAsync(string von, CancellationToken ct = default) => LogoEntfernenAsync(Logo, von, ct);

    public async Task LogoEntfernenAsync(string schluessel, string von, CancellationToken ct = default)
    {
        Pruefen(schluessel);
        var b = await db.Bilder.SingleOrDefaultAsync(x => x.Schluessel == schluessel, ct);
        if (b is null) return;
        Protokoll.Schreiben(db, zeit, von, "Einstellung", schluessel, "Logo entfernt", b.Pruefsumme);
        db.Bilder.Remove(b);
        await db.SaveChangesAsync(ct);
    }

    public async Task<DoubleOutVerbindung> DoubleOutAsync(CancellationToken ct = default) =>
        await LesenAsync(DoubleOut, ct) is { } json ? JsonSerializer.Deserialize<DoubleOutVerbindung>(json) ?? new() : new();

    public Task DoubleOutSetzenAsync(DoubleOutVerbindung v, string von, CancellationToken ct = default) =>
        SetzenAsync(DoubleOut, JsonSerializer.Serialize(v), von, ct);

    public async Task<MailEinstellung> MailAsync(CancellationToken ct = default) =>
        await LesenAsync(Mail, ct) is { } json ? JsonSerializer.Deserialize<MailEinstellung>(json) ?? new() : new();

    public Task MailSetzenAsync(MailEinstellung m, string von, CancellationToken ct = default) =>
        SetzenAsync(Mail, JsonSerializer.Serialize(m), von, ct);

    /// <summary>Routendienst fürs Fahrtenbuch (welche Route); der Schlüssel liegt verschlüsselt unter <see cref="OrsSchluessel"/>.</summary>
    public async Task<RoutendienstEinstellung> RoutendienstAsync(CancellationToken ct = default)
    {
        if (await LesenAsync(Routendienst, ct) is not { } json) return new();
        try { return JsonSerializer.Deserialize<RoutendienstEinstellung>(json) ?? new(); }
        catch (JsonException) { return new(); }
    }

    public Task RoutendienstSetzenAsync(RoutendienstEinstellung r, string von, CancellationToken ct = default) =>
        SetzenAsync(Routendienst, JsonSerializer.Serialize(r), von, ct);

    public async Task<Buchhaltung.Engine.Post.Mailvorlage> MailvorlageAsync(CancellationToken ct = default)
    {
        if (await LesenAsync(MailVorlage, ct) is not { } json) return Buchhaltung.Engine.Post.Rechnungsmail.Vorschlag;
        try { return JsonSerializer.Deserialize<Buchhaltung.Engine.Post.Mailvorlage>(json) ?? Buchhaltung.Engine.Post.Rechnungsmail.Vorschlag; }
        catch (JsonException) { return Buchhaltung.Engine.Post.Rechnungsmail.Vorschlag; }
    }

    public Task MailvorlageSetzenAsync(Buchhaltung.Engine.Post.Mailvorlage v, string von, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(v.Betreff) || string.IsNullOrWhiteSpace(v.Text))
            throw new InvalidOperationException("Betreff und Text der E-Mail-Vorlage dürfen nicht leer sein.");
        return SetzenAsync(MailVorlage, JsonSerializer.Serialize(new Buchhaltung.Engine.Post.Mailvorlage(v.Betreff.Trim(), v.Text.Trim())), von, ct);
    }

    /// <summary>Mahnstufen aus den Einstellungen; ohne Einstellung der Vorschlag (Erinnerung, 1. und 2. Mahnung).</summary>
    public async Task<IReadOnlyList<Buchhaltung.Engine.Rechnungen.Mahnstufe>> MahnstufenAsync(CancellationToken ct = default)
    {
        if (await LesenAsync(Mahnstufen, ct) is not { } json) return Buchhaltung.Engine.Rechnungen.Mahnwesen.Vorschlag;
        try
        {
            var s = JsonSerializer.Deserialize<List<Buchhaltung.Engine.Rechnungen.Mahnstufe>>(json);
            return s is { Count: > 0 } ? s : Buchhaltung.Engine.Rechnungen.Mahnwesen.Vorschlag;
        }
        catch (JsonException) { return Buchhaltung.Engine.Rechnungen.Mahnwesen.Vorschlag; }
    }

    public Task MahnstufenSetzenAsync(IReadOnlyList<Buchhaltung.Engine.Rechnungen.Mahnstufe> stufen, string von, CancellationToken ct = default)
    {
        var bereinigt = stufen.Select(x => x with { Name = x.Name.Trim(), Betreff = x.Betreff.Trim(), Text = x.Text.Replace("\r\n", "\n").Trim() }).ToList();
        if (Buchhaltung.Engine.Rechnungen.Mahnwesen.Fehler(bereinigt) is { Count: > 0 } f) throw new InvalidOperationException(string.Join(" ", f));
        var json = JsonSerializer.Serialize(bereinigt);
        if (json.Length > 8000) throw new InvalidOperationException("Die Mahntexte sind zusammen zu lang (höchstens etwa 7.500 Zeichen).");
        return SetzenAsync(Mahnstufen, json, von, ct);
    }
}

/// <summary>
/// E-Mail der Buchhaltung (z. B. buchhaltung@double-out.at): Versand über SMTP, Abruf des Postfachs über IMAP (nur lesen). Das Passwort
/// liegt verschlüsselt unter <see cref="EinstellungDienst.MailPasswort"/>. Leere Felder nimmt die App aus der Umgebung (<c>Mail__Host</c> …),
/// wie bei DoubleOut. Gesendet wird nur mit <see cref="Umleiten"/> (Testbetrieb) oder mit <see cref="Echt"/>.
/// </summary>
public sealed record MailEinstellung(string? SmtpHost = null, int? SmtpPort = null, string? Benutzer = null, string? Absender = null,
    string? AbsenderName = null, string? Umleiten = null, bool Echt = false, bool Abruf = false, string? ImapHost = null, int? ImapPort = null,
    string? ImapOrdner = null);

/// <summary>Was auf PDFs und Exporten oben steht.</summary>
/// <summary>Routendienst fürs Fahrtenbuch: welche Route OpenRouteService rechnet (Vorgabe: schnellste) [prüfen: welche Strecke fürs Kilometergeld zählt].</summary>
public sealed record RoutendienstEinstellung(Buchhaltung.Engine.Fahrten.Routenwahl Wahl = Buchhaltung.Engine.Fahrten.Routenwahl.Schnellste);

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
