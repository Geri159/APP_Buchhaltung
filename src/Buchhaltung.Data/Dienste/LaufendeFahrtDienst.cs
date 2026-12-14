using Buchhaltung.Data.Entities;
using Buchhaltung.Engine.Fahrten;
using Microsoft.EntityFrameworkCore;

namespace Buchhaltung.Data.Dienste;

/// <summary>Strecke laut Routendienst: einfache Kilometer (1 Stelle), Fahrzeit und welche Route.</summary>
public sealed record Routenergebnis(decimal Km, double Minuten, Routenwahl Wahl);

/// <summary>
/// Routendienst fürs Fahrtenbuch (OpenRouteService bei HeiGIT). Es gehen nur Koordinaten hinaus. Fehler (nicht erreichbar, Schlüssel
/// falsch) als <see cref="HttpRequestException"/> oder <see cref="InvalidOperationException"/>.
/// </summary>
public interface IRoutendienst
{
    /// <summary>Ob ein Schlüssel da ist (Einstellung oder Umgebung).</summary>
    Task<bool> EingerichtetAsync(CancellationToken ct = default);

    Task<Routenergebnis> StreckeAsync(Punkt von, Punkt nach, CancellationToken ct = default);

    /// <summary>Kurze Anschrift zu einem Standort (Reverse-Geocoding), null wenn nichts gefunden.</summary>
    Task<string?> AnschriftAsync(Punkt ort, CancellationToken ct = default);
}

/// <summary>
/// Fahrt per Standort: bei Abfahrt und Ankunft den Standort des Handys antippen, die App schlägt Anschriften und die Strecke vor.
/// Die begonnene Fahrt liegt in der Datenbank (<see cref="LaufendeFahrt"/>), damit sie Neuladen und Schließen der App übersteht.
/// Gespeichert wird erst nach der Prüfung durch den Benutzer über <see cref="FahrtenDienst.AnlegenAsync"/> (Zweck, Kunde, Kilometer änderbar).
/// </summary>
public sealed class LaufendeFahrtDienst(BuchhaltungDb db, TimeProvider zeit, IRoutendienst route, FahrtenDienst fahrten)
{
    public Task<LaufendeFahrt?> LesenAsync(string benutzer, CancellationToken ct = default) =>
        db.LaufendeFahrten.AsNoTracking().SingleOrDefaultAsync(l => l.Benutzer == benutzer, ct);

    public Task<bool> RoutendienstEingerichtetAsync(CancellationToken ct = default) => route.EingerichtetAsync(ct);

    /// <summary>Vorschlag für den Kilometerstand bei Abfahrt: Endstand der letzten Fahrt.</summary>
    public Task<int?> LetzterEndstandAsync(CancellationToken ct = default) => fahrten.VorigerEndstandAsync(ct: ct);

    public async Task<LaufendeFahrt> AbfahrtAsync(string benutzer, Punkt start, int? standBeginn = null, CancellationToken ct = default)
    {
        if (!Standort.Gueltig(start)) throw new InvalidOperationException("Der Standort ist ungültig. Bitte noch einmal versuchen.");
        StandPruefen(standBeginn, null);
        if (await db.LaufendeFahrten.AnyAsync(l => l.Benutzer == benutzer, ct))
            throw new InvalidOperationException("Es läuft schon eine Fahrt. Erst Ankunft antippen oder die Fahrt abbrechen.");
        var l = new LaufendeFahrt
        {
            Benutzer = benutzer, AbfahrtUtc = zeit.GetUtcNow().UtcDateTime,
            StartBreite = start.Breite, StartLaenge = start.Laenge, StartGenauigkeit = start.Genauigkeit, StandBeginn = standBeginn,
        };
        (l.StartAnschrift, var hinweis) = await AnschriftAsync(start, ct);
        l.Hinweis = hinweis;
        db.LaufendeFahrten.Add(l);
        Protokoll.Schreiben(db, zeit, benutzer, "Fahrt", null, "Abfahrt per Standort", l.StartAnschrift ?? Standort.Koordinaten(start));
        await db.SaveChangesAsync(ct);
        return l;
    }

    /// <summary>Ankunft: Ziel, Anschrift und Strecke. Darf wiederholt werden (z. B. wenn der erste Standort ungenau war).</summary>
    public async Task<LaufendeFahrt> AnkunftAsync(string benutzer, Punkt ziel, int? standEnde = null, CancellationToken ct = default)
    {
        if (!Standort.Gueltig(ziel)) throw new InvalidOperationException("Der Standort ist ungültig. Bitte noch einmal versuchen.");
        var l = await db.LaufendeFahrten.SingleOrDefaultAsync(x => x.Benutzer == benutzer, ct)
            ?? throw new InvalidOperationException("Es läuft keine Fahrt. Bitte zuerst Abfahrt antippen.");
        StandPruefen(l.StandBeginn, standEnde);
        if (standEnde is not null) l.StandEnde = standEnde;
        l.AnkunftUtc = zeit.GetUtcNow().UtcDateTime;
        l.ZielBreite = ziel.Breite;
        l.ZielLaenge = ziel.Laenge;
        l.ZielGenauigkeit = ziel.Genauigkeit;
        var hinweise = new List<string>();
        (l.ZielAnschrift, var ah) = await AnschriftAsync(ziel, ct);
        if (ah is not null) hinweise.Add(ah);
        l.KmBerechnet = null;
        l.Route = null;
        var start = Start(l);
        if (await route.EingerichtetAsync(ct))
        {
            try
            {
                var r = await route.StreckeAsync(start, ziel, ct);
                l.KmBerechnet = r.Km;
                l.Route = r.Wahl.ToString();
            }
            catch (Exception e) when (e is HttpRequestException or InvalidOperationException or TaskCanceledException or System.Text.Json.JsonException
                                      && !ct.IsCancellationRequested)
            {
                hinweise.Add($"Strecke nicht berechnet ({e.Message}). Bitte die Kilometer selbst eintragen.");
            }
        }
        hinweise.AddRange(Standort.Hinweise(start, ziel, l.KmBerechnet));
        if (Kilometerstand.ZurRoute(Kilometerstand.Km(l.StandBeginn, l.StandEnde), l.KmBerechnet) is { } abw) hinweise.Add(abw.Text);
        l.Hinweis = hinweise.Count == 0 ? null : string.Join(" ", hinweise.Distinct());
        if (l.Hinweis is { Length: > 500 }) l.Hinweis = l.Hinweis[..500];
        Protokoll.Schreiben(db, zeit, benutzer, "Fahrt", null, "Ankunft per Standort",
            $"{l.StartAnschrift ?? Standort.Koordinaten(start)} → {l.ZielAnschrift ?? Standort.Koordinaten(ziel)}"
            + (l.KmBerechnet is { } km ? $", {km:0.0} km ({Routentext(l.Route)})" : ", ohne Strecke"));
        await db.SaveChangesAsync(ct);
        return l;
    }

    /// <summary>Kilometerstände der laufenden Fahrt nachtragen oder ändern (z. B. erst nach dem Aussteigen abgelesen).</summary>
    public async Task<LaufendeFahrt> StaendeSetzenAsync(string benutzer, int? standBeginn, int? standEnde, CancellationToken ct = default)
    {
        var l = await db.LaufendeFahrten.SingleOrDefaultAsync(x => x.Benutzer == benutzer, ct)
            ?? throw new InvalidOperationException("Es läuft keine Fahrt per Standort.");
        StandPruefen(standBeginn, standEnde);
        l.StandBeginn = standBeginn;
        l.StandEnde = standEnde;
        await db.SaveChangesAsync(ct);
        return l;
    }

    private static void StandPruefen(int? beginn, int? ende)
    {
        var f = Kilometerstand.Fehler(beginn, ende);
        if (f.Count > 0) throw new InvalidOperationException(string.Join(" ", f));
    }

    /// <summary>Begonnene Fahrt verwerfen (nichts wird ins Fahrtenbuch übernommen; steht im Protokoll).</summary>
    public async Task AbbrechenAsync(string benutzer, CancellationToken ct = default)
    {
        var l = await db.LaufendeFahrten.SingleOrDefaultAsync(x => x.Benutzer == benutzer, ct);
        if (l is null) return;
        db.LaufendeFahrten.Remove(l);
        Protokoll.Schreiben(db, zeit, benutzer, "Fahrt", null, "Fahrt per Standort abgebrochen",
            $"ab {l.StartAnschrift ?? Standort.Koordinaten(Start(l))}" + (l.ZielAnschrift is { } z ? $" bis {z}" : ""));
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Übernimmt die geprüfte Fahrt ins Fahrtenbuch (mit der berechneten Strecke zum Nachweis) und beendet die laufende Fahrt.</summary>
    public async Task<int> SpeichernAsync(string benutzer, FahrtEingabe e, CancellationToken ct = default)
    {
        var l = await db.LaufendeFahrten.SingleOrDefaultAsync(x => x.Benutzer == benutzer, ct)
            ?? throw new InvalidOperationException("Es läuft keine Fahrt per Standort.");
        if (!l.Angekommen) throw new InvalidOperationException("Bitte zuerst Ankunft antippen.");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var id = await fahrten.AnlegenAsync(e, benutzer, ct);
        var f = await db.Fahrten.SingleAsync(x => x.Id == id, ct);
        f.KmBerechnet = l.KmBerechnet;
        db.LaufendeFahrten.Remove(l);
        if (l.KmBerechnet is { } km && km != e.KmWirksam)
            Protokoll.Schreiben(db, zeit, benutzer, "Fahrt", id, "Kilometer abweichend", $"Routendienst {km:0.0} km ({Routentext(l.Route)}), "
                + (e.AusStand ? $"laut Kilometerstand {e.KmWirksam:0.#} km" : $"eingetragen {e.KmWirksam:0.0} km"));
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return id;
    }

    public static Punkt Start(LaufendeFahrt l) => new(l.StartBreite, l.StartLaenge, l.StartGenauigkeit);

    public static Punkt? Ziel(LaufendeFahrt l) =>
        l.ZielBreite is double b && l.ZielLaenge is double g ? new Punkt(b, g, l.ZielGenauigkeit) : null;

    public static string Routentext(string? route) => route == nameof(Routenwahl.Kuerzeste) ? "kürzeste Route" : "schnellste Route";

    private async Task<(string? Anschrift, string? Hinweis)> AnschriftAsync(Punkt p, CancellationToken ct)
    {
        if (!await route.EingerichtetAsync(ct)) return (null, null);
        try
        {
            var a = await route.AnschriftAsync(p, ct);
            return (a is { Length: > 200 } ? a[..200] : a, null);
        }
        catch (Exception e) when (e is HttpRequestException or InvalidOperationException or TaskCanceledException or System.Text.Json.JsonException
                                  && !ct.IsCancellationRequested)
        {
            return (null, $"Anschrift nicht gefunden ({e.Message}).");
        }
    }
}
