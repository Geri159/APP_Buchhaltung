using Buchhaltung.Data.Entities;
using Buchhaltung.Engine.Ea;
using Buchhaltung.Engine.Export;
using Buchhaltung.Engine.Fahrten;
using Buchhaltung.Engine.Grenzwerte;
using Microsoft.EntityFrameworkCore;

namespace Buchhaltung.Data.Dienste;

/// <summary>
/// Eingabe einer Fahrt. <see cref="KmEinfach"/> ist die einfache Strecke; bei <see cref="HinUndZurueck"/> zählt sie doppelt. Sind beide
/// Kilometerstände da, gelten die Kilometer aus deren Differenz (dann nie verdoppelt, der Stand am Ende enthält schon den Rückweg).
/// </summary>
public sealed record FahrtEingabe(DateOnly Datum, string Von, string Nach, string Zweck, decimal KmEinfach, bool HinUndZurueck, int? KundeId,
    int? StandBeginn = null, int? StandEnde = null)
{
    public bool AusStand => Kilometerstand.Km(StandBeginn, StandEnde) is not null;

    /// <summary>Einfache Kilometer, wie sie geprüft und gespeichert werden.</summary>
    public decimal KmWirksam => Kilometerstand.Km(StandBeginn, StandEnde) ?? KmEinfach;

    public bool HinUndZurueckWirksam => !AusStand && HinUndZurueck;
}

/// <summary>Eine Zeile des Fahrtenbuchs mit Kundenname und der Kilometergeld-Ausgabe, wenn schon gebucht.</summary>
public sealed record Fahrtzeile(Fahrt Fahrt, string? Kunde, string? Gebucht)
{
    public bool IstGebucht => Fahrt.AusgabeId is not null;
}

/// <summary>Kilometer eines Jahres je Kunde (ohne Kunde = „ohne Zuordnung“).</summary>
public sealed record KmJeKunde(int? KundeId, string Kunde, int Fahrten, decimal Km);

/// <summary>
/// Fahrtenbuch mit Kilometergeld: Fahrten erfassen (optional einem Kunden zuordnen), offene Fahrten ändern oder verwerfen, je abgelaufenem
/// Monat das Kilometergeld vorschlagen und erst auf Bestätigung als Ausgabe „Fahrt“ (privat bezahlt, Eigenbeleg) buchen. Satz und
/// Höchst-Kilometer kommen je Jahr aus den Grenzwerten. Gebuchte Fahrten bleiben unverändert; korrigiert wird über die Ausgabe (Gegenbuchung).
/// </summary>
public sealed class FahrtenDienst(BuchhaltungDb db, TimeProvider zeit, AusgabenDienst ausgaben, GrenzwertDienst grenzwerte)
{
    public const string Kategorie = "Fahrt";

    public Task<List<Fahrtzeile>> ListeAsync(int jahr, CancellationToken ct = default) => ZeilenAsync(db, jahr, ct);

    /// <summary>Fahrten eines Jahres (ohne verworfene), neueste zuerst.</summary>
    public static async Task<List<Fahrtzeile>> ZeilenAsync(BuchhaltungDb db, int jahr, CancellationToken ct = default)
    {
        var fahrten = await db.Fahrten.AsNoTracking().Where(f => !f.Verworfen && f.Datum.Year == jahr)
            .OrderByDescending(f => f.Datum).ThenByDescending(f => f.Id).ToListAsync(ct);
        var kunden = await KundennamenAsync(db, fahrten, ct);
        var ausgabeIds = fahrten.Where(f => f.AusgabeId != null).Select(f => f.AusgabeId!.Value).Distinct().ToList();
        var texte = await db.Ausgaben.AsNoTracking().Where(a => ausgabeIds.Contains(a.Id)).ToDictionaryAsync(a => a.Id, a => a.Text, ct);
        return fahrten.Select(f => new Fahrtzeile(f, f.KundeId is { } k ? kunden.GetValueOrDefault(k) : null,
            f.AusgabeId is { } a ? texte.GetValueOrDefault(a) : null)).ToList();
    }

    /// <summary>Jahre mit Fahrten, dazu das laufende Jahr.</summary>
    public async Task<List<int>> JahreAsync(CancellationToken ct = default)
    {
        var jahre = await db.Fahrten.Where(f => !f.Verworfen).Select(f => f.Datum.Year).Distinct().ToListAsync(ct);
        jahre.Add(Ortszeit.Heute(zeit).Year);
        return jahre.Distinct().OrderDescending().ToList();
    }

    /// <summary>Kilometergeld je Monat für alle offenen Fahrten (buchbar sind nur abgelaufene Monate).</summary>
    public async Task<IReadOnlyList<Monatsvorschlag>> VorschlaegeAsync(string von, CancellationToken ct = default)
    {
        var posten = await db.Fahrten.AsNoTracking().Where(f => !f.Verworfen)
            .Select(f => new Fahrtposten(f.Datum, f.Km, f.AusgabeId != null)).ToListAsync(ct);
        var werte = new Dictionary<int, (decimal, decimal)>();
        foreach (var jahr in posten.Where(p => !p.Gebucht).Select(p => p.Datum.Year).Distinct())
            werte[jahr] = await SatzAsync(jahr, von, ct);
        return Kilometergeld.Vorschlaege(posten, j => werte.TryGetValue(j, out var w) ? w : null, Ortszeit.Heute(zeit));
    }

    /// <summary>Satz je km und Höchst-Kilometer eines Jahres (legt fehlende Grenzwerte aus Vorjahr bzw. Vorlage an).</summary>
    public async Task<(decimal Satz, decimal HoechstKm)> SatzAsync(int jahr, string von, CancellationToken ct = default)
    {
        var w = await grenzwerte.LadenAsync(jahr, ct);
        if (w is null || w.Alle.Count < Enum.GetValues<GrenzwertArt>().Length)
        {
            await grenzwerte.JahrAnlegenAsync(jahr, von, ct);
            w = await grenzwerte.LadenAsync(jahr, ct) ?? throw new InvalidOperationException($"Grenzwerte {jahr} fehlen.");
        }
        return (w[GrenzwertArt.Kilometergeld], w[GrenzwertArt.KilometergeldHoechstKm]);
    }

    /// <summary>Ob Satz und Höchst-Kilometer des Jahres bestätigt sind (sonst „[prüfen]“ auf der Seite).</summary>
    public async Task<bool> SatzBestaetigtAsync(int jahr, CancellationToken ct = default) =>
        await grenzwerte.LadenAsync(jahr, ct) is { } w && w.IstBestaetigt(GrenzwertArt.Kilometergeld) && w.IstBestaetigt(GrenzwertArt.KilometergeldHoechstKm);

    /// <summary>Zahl der abgelaufenen Monate mit offenen Fahrten (für Menükachel und „Zu erledigen“).</summary>
    public static async Task<int> AnzahlBuchbarAsync(BuchhaltungDb db, DateOnly heute, CancellationToken ct = default)
    {
        var monate = await db.Fahrten.AsNoTracking().Where(f => !f.Verworfen && f.AusgabeId == null)
            .Select(f => new { f.Datum.Year, f.Datum.Month }).Distinct().ToListAsync(ct);
        return monate.Count(m => Kilometergeld.Monatsende(m.Year, m.Month) < heute);
    }

    public async Task<int> AnlegenAsync(FahrtEingabe e, string von, CancellationToken ct = default)
    {
        await PruefenAsync(e, ct);
        var f = new Fahrt { AngelegtAmUtc = zeit.GetUtcNow().UtcDateTime, AngelegtVon = von };
        Uebernehmen(f, e);
        db.Fahrten.Add(f);
        await db.SaveChangesAsync(ct);
        Protokoll.Schreiben(db, zeit, von, "Fahrt", f.Id, "angelegt", await BeschreibungAsync(f, ct));
        await db.SaveChangesAsync(ct);
        return f.Id;
    }

    /// <summary>Ändert eine offene Fahrt (alt → neu ins Protokoll). Gebuchte Fahrten bleiben, wie sie sind.</summary>
    public async Task AendernAsync(int id, FahrtEingabe e, string von, CancellationToken ct = default)
    {
        await PruefenAsync(e, ct);
        var f = await OffeneAsync(id, ct);
        var vorher = await BeschreibungAsync(f, ct);
        Uebernehmen(f, e);
        var nachher = await BeschreibungAsync(f, ct);
        if (vorher == nachher) return;
        Protokoll.Schreiben(db, zeit, von, "Fahrt", f.Id, "geändert", $"vorher: {vorher} · jetzt: {nachher}");
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Verwirft eine offene Fahrt (bleibt in der Datenbank, zählt aber nicht mehr).</summary>
    public async Task VerwerfenAsync(int id, string von, CancellationToken ct = default)
    {
        var f = await OffeneAsync(id, ct);
        f.Verworfen = true;
        Protokoll.Schreiben(db, zeit, von, "Fahrt", f.Id, "verworfen", await BeschreibungAsync(f, ct));
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Offene Fahrten eines Monats, ältere zuerst (für den Eigenbeleg).</summary>
    public async Task<List<Fahrtzeile>> MonatAsync(int jahr, int monat, CancellationToken ct = default)
    {
        var fahrten = await db.Fahrten.AsNoTracking()
            .Where(f => !f.Verworfen && f.AusgabeId == null && f.Datum.Year == jahr && f.Datum.Month == monat)
            .OrderBy(f => f.Datum).ThenBy(f => f.Id).ToListAsync(ct);
        var kunden = await KundennamenAsync(db, fahrten, ct);
        return fahrten.Select(f => new Fahrtzeile(f, f.KundeId is { } k ? kunden.GetValueOrDefault(k) : null, null)).ToList();
    }

    /// <summary>
    /// Bucht das Kilometergeld eines abgelaufenen Monats als Ausgabe „Fahrt“ (privat bezahlt, Zahlungsdatum = Monatsletzter, nie ein
    /// Anlagegut) mit der Berechnung in der Notiz und dem Fahrtenbuch des Monats als Eigenbeleg. Die Fahrten sind danach gebucht.
    /// </summary>
    public async Task<int> BuchenAsync(int jahr, int monat, NeuerBeleg? beleg, string von, CancellationToken ct = default)
    {
        var v = (await VorschlaegeAsync(von, ct)).SingleOrDefault(x => x.Jahr == jahr && x.Monat == monat)
            ?? throw new InvalidOperationException("Für diesen Monat gibt es keine offenen Fahrten.");
        if (!v.Buchbar) throw new InvalidOperationException("Das Kilometergeld wird erst nach Monatsende gebucht.");
        if (v.Betrag <= 0) throw new InvalidOperationException("Die Höchstgrenze an Kilometern für das Jahr ist erreicht, es gibt kein Kilometergeld mehr.");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var fahrten = await db.Fahrten.Where(f => !f.Verworfen && f.AusgabeId == null && f.Datum.Year == jahr && f.Datum.Month == monat).ToListAsync(ct);
        var notiz = $"Eigenbeleg Kilometergeld: {Kilometergeld.Berechnung(v)}, {fahrten.Count} Fahrten laut Fahrtenbuch";
        var ausgabeId = await ausgaben.BuchenAsync(new NeueAusgabe(Kilometergeld.Text(jahr, monat), Kategorie, v.Stichtag, v.Stichtag, v.Betrag,
            Zahlungsweg.Privat, beleg, Notiz: notiz, NieAnlage: true), von, ct);
        foreach (var f in fahrten) f.AusgabeId = ausgabeId;
        Protokoll.Schreiben(db, zeit, von, "Fahrt", $"{jahr}-{monat:00}", "Kilometergeld gebucht", $"{notiz} → Ausgabe {ausgabeId}");
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return ausgabeId;
    }

    /// <summary>
    /// Nach der Gegenbuchung einer Kilometergeld-Ausgabe sind deren Fahrten wieder offen: änderbar und im Monat neu buchbar. Welche
    /// Fahrten mit welcher Ausgabe gebucht waren, steht im Protokoll (je Fahrt und für den Monat).
    /// </summary>
    public static async Task WiederOeffnenAsync(BuchhaltungDb db, TimeProvider zeit, Ausgabebuchung aufgehoben, Ausgabebuchung gegenbuchung, string von,
        CancellationToken ct = default)
    {
        var fahrten = await db.Fahrten.Where(f => f.AusgabeId == aufgehoben.Id).ToListAsync(ct);
        if (fahrten.Count == 0) return;
        foreach (var f in fahrten)
        {
            f.AusgabeId = null;
            Protokoll.Schreiben(db, zeit, von, "Fahrt", f.Id, "wieder offen",
                $"Ausgabe {aufgehoben.Id} „{aufgehoben.Text}“ mit Gegenbuchung {gegenbuchung.Id} aufgehoben");
        }
        var monate = string.Join(", ", fahrten.Select(f => $"{f.Datum.Year}-{f.Datum.Month:00}").Distinct().Order());
        Protokoll.Schreiben(db, zeit, von, "Fahrt", monate, "Kilometergeld aufgehoben",
            $"Ausgabe {aufgehoben.Id} ({aufgehoben.Betrag:0.00} €) mit Gegenbuchung {gegenbuchung.Id} aufgehoben, {fahrten.Count} Fahrten wieder offen");
    }

    public async Task<List<KmJeKunde>> JeKundeAsync(int jahr, CancellationToken ct = default)
    {
        var fahrten = await db.Fahrten.AsNoTracking().Where(f => !f.Verworfen && f.Datum.Year == jahr).ToListAsync(ct);
        var kunden = await KundennamenAsync(db, fahrten, ct);
        return fahrten.GroupBy(f => f.KundeId)
            .Select(g => new KmJeKunde(g.Key, g.Key is { } k ? kunden.GetValueOrDefault(k) ?? "?" : "ohne Kunde", g.Count(), g.Sum(f => f.Km)))
            .OrderBy(k => k.KundeId is null).ThenByDescending(k => k.Km).ToList();
    }

    /// <summary>Fahrtenbuch eines Jahres als CSV (Semikolon, de-AT, UTF-8 mit BOM), älteste Fahrt zuerst.</summary>
    public async Task<byte[]> CsvAsync(int jahr, CancellationToken ct = default) =>
        await CsvAsync(db, jahr, (await SatzAsync(jahr, "System", ct)).Satz, ct);

    /// <summary>Fahrtenbuch als CSV mit dem Kilometergeld je Fahrt zum angegebenen Satz (auch für das Jahrespaket).</summary>
    public static async Task<byte[]> CsvAsync(BuchhaltungDb db, int jahr, decimal satz, CancellationToken ct = default)
    {
        var zeilen = (await ZeilenAsync(db, jahr, ct)).OrderBy(z => z.Fahrt.Datum).ThenBy(z => z.Fahrt.Id).ToList();
        var de = System.Globalization.CultureInfo.GetCultureInfo("de-AT");
        var liste = new List<IReadOnlyList<object?>> { new object?[] { "Datum", "Von", "Nach", "Zweck", "Kunde", "Hin und zurück", "Km-Stand Beginn", "Km-Stand Ende", "Km", "Kilometergeld", "Stand" } };
        liste.AddRange(zeilen.Select(z => (IReadOnlyList<object?>)new object?[]
        {
            z.Fahrt.Datum, z.Fahrt.Von, z.Fahrt.Nach, z.Fahrt.Zweck, z.Kunde, z.Fahrt.HinUndZurueck ? "ja" : "nein", z.Fahrt.StandBeginn, z.Fahrt.StandEnde, z.Fahrt.Km.ToString("0.0", de),
            Kilometergeld.Betrag(z.Fahrt.Km, satz), z.Gebucht ?? "offen",
        }));
        if (zeilen.Count > 0) liste.Add(["Summe", null, null, null, null, null, null, null, zeilen.Sum(z => z.Fahrt.Km).ToString("0.0", de), null, null]);
        return CsvDatei.Erzeugen(liste);
    }

    /// <summary>
    /// Endstand der Fahrt mit Kilometerstand, die zuletzt vor <paramref name="datum"/> (bzw. am selben Tag davor) lag; ohne Datum die
    /// letzte überhaupt. Vorschlag für den Stand bei Beginn und Vergleich (Lücke = privat gefahren, Rückschritt = Tippfehler).
    /// </summary>
    public async Task<int?> VorigerEndstandAsync(DateOnly? datum = null, int? ohneId = null, CancellationToken ct = default)
    {
        var q = db.Fahrten.AsNoTracking().Where(f => !f.Verworfen && f.StandEnde != null);
        if (ohneId is int id) q = q.Where(f => f.Id != id);
        if (datum is DateOnly d) q = ohneId is int i ? q.Where(f => f.Datum < d || (f.Datum == d && f.Id < i)) : q.Where(f => f.Datum <= d);
        return await q.OrderByDescending(f => f.Datum).ThenByDescending(f => f.Id).Select(f => f.StandEnde).FirstOrDefaultAsync(ct);
    }

    private async Task PruefenAsync(FahrtEingabe e, CancellationToken ct)
    {
        var fehler = Kilometerstand.Fehler(e.StandBeginn, e.StandEnde).ToList();
        fehler.AddRange(Kilometergeld.Fehler(e.Datum, e.Von, e.Nach, e.Zweck, e.KmWirksam, Ortszeit.Heute(zeit)));
        if (e.KundeId is { } k && !await db.Kunden.AnyAsync(x => x.Id == k, ct)) fehler.Add("Kunde nicht gefunden.");
        if (fehler.Count > 0) throw new InvalidOperationException(string.Join(" ", fehler));
    }

    private async Task<Fahrt> OffeneAsync(int id, CancellationToken ct)
    {
        var f = await db.Fahrten.SingleOrDefaultAsync(x => x.Id == id && !x.Verworfen, ct) ?? throw new InvalidOperationException("Fahrt nicht gefunden.");
        if (f.AusgabeId is not null) throw new InvalidOperationException("Diese Fahrt ist schon mit dem Kilometergeld gebucht und bleibt, wie sie ist.");
        return f;
    }

    private static void Uebernehmen(Fahrt f, FahrtEingabe e)
    {
        f.Datum = e.Datum;
        f.Von = e.Von.Trim();
        f.Nach = e.Nach.Trim();
        f.Zweck = e.Zweck.Trim();
        f.HinUndZurueck = e.HinUndZurueckWirksam;
        f.Km = Kilometergeld.Gesamt(e.KmWirksam, e.HinUndZurueckWirksam);
        f.StandBeginn = e.StandBeginn;
        f.StandEnde = e.StandEnde;
        f.KundeId = e.KundeId;
    }

    private async Task<string> BeschreibungAsync(Fahrt f, CancellationToken ct)
    {
        var kunde = f.KundeId is { } k ? await db.Kunden.Where(x => x.Id == k).Select(x => x.Name).SingleOrDefaultAsync(ct) : null;
        return $"{f.Datum:dd.MM.yyyy} {f.Von} → {f.Nach}{(f.HinUndZurueck ? " und zurück" : "")}, {f.Km:0.0} km, {f.Zweck}"
            + (f.StandBeginn is int b ? $", Kilometerstand {Kilometerstand.Zahl(b)}" + (f.StandEnde is int en ? $"–{Kilometerstand.Zahl(en)}" : "") : "")
            + (kunde is null ? "" : $", Kunde {kunde}");
    }

    private static async Task<Dictionary<int, string>> KundennamenAsync(BuchhaltungDb db, IEnumerable<Fahrt> fahrten, CancellationToken ct)
    {
        var ids = fahrten.Where(f => f.KundeId != null).Select(f => f.KundeId!.Value).Distinct().ToList();
        return ids.Count == 0 ? [] : await db.Kunden.AsNoTracking().Where(k => ids.Contains(k.Id)).ToDictionaryAsync(k => k.Id, k => k.Name, ct);
    }
}
