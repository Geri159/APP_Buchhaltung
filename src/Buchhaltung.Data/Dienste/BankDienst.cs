using Buchhaltung.Bankimport;
using Buchhaltung.Data.Entities;
using Buchhaltung.Engine.Bank;
using Buchhaltung.Engine.Rechnungen;
using Microsoft.EntityFrameworkCore;

namespace Buchhaltung.Data.Dienste;

/// <summary>Ergebnis eines Einlesens.</summary>
public sealed record Einleseergebnis(int Auszuege, int Buchungen, int Neu, int Doppelt, int Vorgemerkt, IReadOnlyList<string> Hinweise);

/// <summary>Vorschlag für eine offene Bankbewegung (Rechnungen, vorhandene Ausgabe oder neue Ausgabe einer Kategorie).</summary>
public sealed record Bankvorschlag(Vorschlagsart Art, IReadOnlyList<string> Rechnungen, int? AusgabeId, string? Ausgabetext, string? Kategorie,
    bool Sicher, string Grund)
{
    public string Text => Art switch
    {
        Vorschlagsart.Rechnung => (Rechnungen.Count == 1 ? "Rechnung " : "Rechnungen ") + string.Join(", ", Rechnungen) + " bezahlt",
        Vorschlagsart.Ausgabe when AusgabeId is not null => $"Ausgabe „{Ausgabetext}“",
        Vorschlagsart.Ausgabe => $"neue Ausgabe · {Kategorie}",
        _ => "kein Vorschlag",
    };
}

public sealed record Bankzeile(Bankumsatz Umsatz, Bankvorschlag? Vorschlag);

/// <summary>Was Geri für eine Bankbewegung bestätigt.</summary>
public abstract record Bankentscheidung
{
    public sealed record Rechnungen(IReadOnlyList<string> Nummern) : Bankentscheidung;
    public sealed record VorhandeneAusgabe(int AusgabeId) : Bankentscheidung;
    public sealed record NeueAusgabe(string Text, string Kategorie, int? NutzungsdauerJahre = null) : Bankentscheidung;
    public sealed record Privat : Bankentscheidung;
    public sealed record Ignorieren : Bankentscheidung;
}

/// <summary>
/// Bankabgleich: Kontoauszüge (CAMT.053, ersatzweise CSV-Umsatzliste) einlesen, jede Bewegung nur einmal übernehmen (Schlüssel), Zuordnung vorschlagen und erst nach
/// Bestätigung buchen. Rückgängig bucht einen Gegenbetrag bzw. hebt die angelegte Ausgabe mit einer Gegenbuchung auf; nichts wird gelöscht.
/// </summary>
public sealed class BankDienst(BuchhaltungDb db, TimeProvider zeit, Belegablage ablage, EinnahmenDienst einnahmen, AusgabenDienst ausgaben,
    RechnungDienst rechnungen, EinstellungDienst einstellungen)
{
    public const long HoechstGroesse = 20 * 1024 * 1024;

    public async Task<Einleseergebnis> EinlesenAsync(byte[] inhalt, string dateiname, string von, CancellationToken ct = default)
    {
        if (inhalt.Length > HoechstGroesse) throw new InvalidOperationException("Der Kontoauszug darf höchstens 20 MB groß sein.");
        IReadOnlyList<Bankimport.Kontoauszug> auszuege;
        var istCsv = !SiehtAusWieXml(inhalt);
        try
        {
            // Konto für eine CSV ohne IBAN-Spalte: aus den Einstellungen, sonst das des letzten Kontoauszugs.
            var konto = Iban.Bereinigen((await einstellungen.FirmaAsync(ct)).Iban) is { Length: > 0 } i ? i
                : await db.Kontoauszuege.AsNoTracking().OrderByDescending(k => k.Id).Select(k => k.Iban).FirstOrDefaultAsync(ct);
            auszuege = istCsv
                ? [CsvUmsatzLeser.Lesen(inhalt, konto)]
                : Camt053Leser.Lesen(new MemoryStream(inhalt));
        }
        catch (Exception e) when (e is FormatException or System.Xml.XmlException or InvalidOperationException)
        {
            throw new InvalidOperationException((istCsv ? "Keine lesbare CSV-Umsatzliste: " : "Kein lesbarer Kontoauszug im Format CAMT.053: ") + e.Message);
        }
        if (auszuege.Count == 0) throw new InvalidOperationException("Die Datei enthält keinen Kontoauszug.");

        var hinweise = new List<string>();
        var eigeneIban = Iban.Bereinigen((await einstellungen.FirmaAsync(ct)).Iban);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var beleg = await Belegspeicher.AnlegenAsync(db, zeit, ablage, $"bank/{auszuege.Max(a => a.Bis ?? Ortszeit.Heute(zeit)).Year}",
            dateiname, inhalt, istCsv ? "text/csv" : "application/xml", istCsv ? "csv" : "xml", von, ct);
        var schluessel = auszuege.SelectMany(a => a.Buchungen).Select(b => b.Schluessel).ToList();
        var bekannt = (await db.Bankumsaetze.Where(u => schluessel.Contains(u.Schluessel)).Select(u => u.Schluessel).ToListAsync(ct)).ToHashSet();
        int neu = 0, doppelt = 0, vorgemerkt = 0;
        // CSV hat keine Bankreferenz: Bewegungen, die schon (z. B. aus einem CAMT-Auszug) mit gleichem Konto, Tag, Betrag und Text da sind,
        // zählen als schon eingelesen, so oft sie schon da sind.
        var vorhanden = new Dictionary<string, int>();
        if (istCsv)
        {
            var von_ = auszuege.Min(a => a.Von);
            var bis_ = auszuege.Max(a => a.Bis);
            foreach (var u in await db.Bankumsaetze.AsNoTracking().Where(u => u.Buchungsdatum >= von_ && u.Buchungsdatum <= bis_).ToListAsync(ct))
            {
                var key = Vergleich(u.Iban, u.Buchungsdatum, u.Betrag, u.Verwendungszweck);
                vorhanden[key] = vorhanden.GetValueOrDefault(key) + 1;
            }
        }
        foreach (var a in auszuege)
        {
            if (eigeneIban.Length > 0 && Iban.Bereinigen(a.Iban) != eigeneIban)
                hinweise.Add($"Konto {Iban.Formatieren(a.Iban)} ist nicht das Geschäftskonto aus den Einstellungen.");
            if (a.SaldoStimmt == false) hinweise.Add($"Salden von {Iban.Formatieren(a.Iban)} passen nicht zu den Buchungen (Auszug unvollständig?).");
            var k = new Entities.Kontoauszug
            {
                Dateiname = beleg.Dateiname, Iban = Iban.Bereinigen(a.Iban), Von = a.Von, Bis = a.Bis, Anfangssaldo = a.Anfangssaldo, Endsaldo = a.Endsaldo,
                SaldoStimmt = a.SaldoStimmt, Buchungen = a.Buchungen.Count, BelegId = beleg.Id, EingelesenAmUtc = zeit.GetUtcNow().UtcDateTime, EingelesenVon = von,
            };
            db.Kontoauszuege.Add(k);
            await db.SaveChangesAsync(ct);
            foreach (var b in a.Buchungen)
            {
                // Vorgemerkte Umsätze sind noch nicht endgültig; sie kommen mit dem nächsten Auszug als gebuchte.
                if (!b.Gebucht) { vorgemerkt++; continue; }
                if (!bekannt.Add(b.Schluessel)) { doppelt++; continue; }
                if (istCsv && vorhanden.GetValueOrDefault(Vergleich(Iban.Bereinigen(a.Iban), b.Buchungsdatum, b.Betrag, Kuerzen(b.Verwendungszweck, 1000) ?? "")) is > 0 and var n)
                {
                    vorhanden[Vergleich(Iban.Bereinigen(a.Iban), b.Buchungsdatum, b.Betrag, Kuerzen(b.Verwendungszweck, 1000) ?? "")] = n - 1;
                    doppelt++;
                    continue;
                }
                db.Bankumsaetze.Add(new Bankumsatz
                {
                    Schluessel = b.Schluessel, KontoauszugId = k.Id, Iban = k.Iban, Buchungsdatum = b.Buchungsdatum, Valuta = b.Valuta, Betrag = b.Betrag,
                    Waehrung = b.Waehrung, Gegenpartei = Kuerzen(b.Gegenpartei, 200), GegenIban = b.GegenIban, Verwendungszweck = Kuerzen(b.Verwendungszweck, 1000) ?? "",
                    Referenz = Kuerzen(b.Referenz, 200), Storno = b.Storno, Gebucht = b.Gebucht,
                });
                neu++;
            }
            await db.SaveChangesAsync(ct);
        }
        var auszugIds = await db.Kontoauszuege.Where(x => x.BelegId == beleg.Id).ToListAsync(ct);
        foreach (var k in auszugIds)
        {
            k.Neu = await db.Bankumsaetze.CountAsync(u => u.KontoauszugId == k.Id, ct);
            k.Doppelt = k.Buchungen - k.Neu;
        }
        Protokoll.Schreiben(db, zeit, von, "Bank", beleg.Id, "Kontoauszug eingelesen", $"{beleg.Dateiname}: {neu} neu, {doppelt} schon eingelesen, {vorgemerkt} vorgemerkt");
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new Einleseergebnis(auszuege.Count, neu + doppelt + vorgemerkt, neu, doppelt, vorgemerkt, hinweise);
    }

    public Task<Entities.Kontoauszug?> LetzterAuszugAsync(CancellationToken ct = default) =>
        db.Kontoauszuege.AsNoTracking().OrderByDescending(k => k.Id).FirstOrDefaultAsync(ct);

    public async Task<(int Gesamt, int Bestaetigt, int Offen)> StandAsync(int? auszugBelegId, CancellationToken ct = default)
    {
        var q = db.Bankumsaetze.AsNoTracking();
        if (auszugBelegId is { } b)
        {
            var ids = await db.Kontoauszuege.Where(k => k.BelegId == b).Select(k => k.Id).ToListAsync(ct);
            q = q.Where(u => ids.Contains(u.KontoauszugId));
        }
        var stand = await q.GroupBy(u => u.Stand).Select(g => new { g.Key, Anzahl = g.Count() }).ToListAsync(ct);
        var best = stand.Where(s => s.Key == Bankstand.Bestaetigt).Sum(s => s.Anzahl);
        var offen = stand.Where(s => s.Key == Bankstand.Offen).Sum(s => s.Anzahl);
        return (best + offen, best, offen);
    }

    /// <summary>Offene Bewegungen mit Vorschlag, dazu die zuletzt bestätigten (für „Rückgängig“).</summary>
    public async Task<List<Bankzeile>> ZeilenAsync(int zuletztBestaetigt = 10, CancellationToken ct = default)
    {
        var offen = await db.Bankumsaetze.AsNoTracking().Where(u => u.Stand == Bankstand.Offen).OrderBy(u => u.Buchungsdatum).ThenBy(u => u.Id).ToListAsync(ct);
        var bestaetigt = await db.Bankumsaetze.AsNoTracking().Where(u => u.Stand == Bankstand.Bestaetigt)
            .OrderByDescending(u => u.BestaetigtAmUtc).Take(zuletztBestaetigt).ToListAsync(ct);
        var offeneRechnungen = await einnahmen.OffeneAsync(ct);
        var kategorien = await FruehereKategorienAsync(ct);
        var freieAusgaben = await db.Ausgaben.AsNoTracking()
            .Where(a => a.Zahlungsweg == Zahlungsweg.Bank && a.Bankschluessel == null && a.GegenbuchungZuId == null && a.Betrag > 0).ToListAsync(ct);
        var vergeben = new HashSet<int>();
        var zeilen = new List<Bankzeile>();
        foreach (var u in offen)
        {
            var v = Vorschlagen(u, offeneRechnungen, kategorien, freieAusgaben.Where(a => !vergeben.Contains(a.Id)));
            if (v.AusgabeId is { } aid) vergeben.Add(aid);
            zeilen.Add(new Bankzeile(u, v));
        }
        zeilen.AddRange(bestaetigt.Select(u => new Bankzeile(u, null)));
        return zeilen;
    }

    private static Bankvorschlag Vorschlagen(Bankumsatz u, IEnumerable<Engine.Ea.Einnahme> offene, IReadOnlyDictionary<string, string> kategorien,
        IEnumerable<Ausgabebuchung> freieAusgaben)
    {
        var b = new Bankbuchung(u.Schluessel, u.Buchungsdatum, u.Valuta, u.Betrag, u.Waehrung, u.Gegenpartei, u.GegenIban, u.Verwendungszweck, u.Referenz, u.Storno, u.Gebucht);
        if (!b.IstEingang)
        {
            var passend = freieAusgaben.Where(a => a.Betrag == -u.Betrag && Math.Abs(a.Bezahlt.DayNumber - u.Buchungsdatum.DayNumber) <= 14)
                .OrderBy(a => Math.Abs(a.Bezahlt.DayNumber - u.Buchungsdatum.DayNumber)).FirstOrDefault();
            if (passend is not null)
                return new(Vorschlagsart.Ausgabe, [], passend.Id, passend.Text, passend.Kategorie, true, $"schon erfasste Ausgabe vom {passend.Bezahlt:dd.MM.}, gleicher Betrag");
        }
        var v = Zuordnung.Vorschlagen(b, offene, kategorien);
        return new(v.Art, v.Rechnungen, null, null, v.Kategorie, v.Sicher, v.Grund);
    }

    private async Task<Dictionary<string, string>> FruehereKategorienAsync(CancellationToken ct)
    {
        var paare = await (from u in db.Bankumsaetze.AsNoTracking()
                           join a in db.Ausgaben.AsNoTracking() on u.AusgabeId equals a.Id
                           where u.Stand == Bankstand.Bestaetigt && u.Gegenpartei != null
                           orderby u.BestaetigtAmUtc
                           select new { u.Gegenpartei, a.Kategorie }).ToListAsync(ct);
        var d = new Dictionary<string, string>();
        foreach (var p in paare) d[Zuordnung.Normalisieren(p.Gegenpartei!)] = p.Kategorie;
        return d;
    }

    public async Task BestaetigenAsync(int id, Bankentscheidung e, string von, CancellationToken ct = default)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var u = await db.Bankumsaetze.SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new InvalidOperationException("Bankbewegung nicht gefunden.");
        if (u.Stand != Bankstand.Offen) throw new InvalidOperationException("Diese Bankbewegung ist schon bestätigt.");
        var quelle = $"Bank:{u.Schluessel}";
        switch (e)
        {
            case Bankentscheidung.Rechnungen r:
                if (u.Betrag <= 0) throw new InvalidOperationException("Ein Ausgang kann keine Rechnung bezahlen.");
                if (r.Nummern.Count == 0) throw new InvalidOperationException("Bitte mindestens eine Rechnung wählen.");
                var offene = (await einnahmen.OffeneAsync(ct)).Where(x => r.Nummern.Contains(x.Beleg)).ToDictionary(x => x.Beleg, x => x.Betrag);
                var rest = u.Betrag;
                for (var i = 0; i < r.Nummern.Count; i++)
                {
                    var nr = r.Nummern[i];
                    if (!offene.TryGetValue(nr, out var offen)) throw new InvalidOperationException($"Rechnung {nr} ist nicht offen.");
                    // Die letzte Rechnung bekommt den Rest (Über- oder Unterzahlung bleibt so sichtbar).
                    var betrag = i == r.Nummern.Count - 1 ? rest : Math.Min(offen, rest);
                    rest -= betrag;
                    await ZahlungBuchenAsync(nr, u.Buchungsdatum, betrag, quelle, von, ct);
                }
                u.Zuordnung = r.Nummern.All(n => n.StartsWith(Rechnungsnummer.Vorsilbe + "-", StringComparison.Ordinal)) ? Bankzuordnung.Rechnung : Bankzuordnung.DoubleOut;
                u.Bezug = string.Join(", ", r.Nummern);
                break;
            case Bankentscheidung.VorhandeneAusgabe va:
                var a = await db.Ausgaben.SingleOrDefaultAsync(x => x.Id == va.AusgabeId, ct) ?? throw new InvalidOperationException("Ausgabe nicht gefunden.");
                if (a.Bankschluessel is not null) throw new InvalidOperationException("Diese Ausgabe ist schon mit einer Bankbewegung abgeglichen.");
                if (a.Betrag != -u.Betrag) throw new InvalidOperationException($"Betrag passt nicht: Ausgabe {a.Betrag:0.00} €, Bank {u.Betrag:0.00} €.");
                a.Bankschluessel = u.Schluessel;
                u.Zuordnung = Bankzuordnung.Ausgabe;
                u.AusgabeId = a.Id;
                u.AusgabeNeu = false;
                u.Bezug = a.Text;
                break;
            case Bankentscheidung.NeueAusgabe na:
                if (u.Betrag >= 0) throw new InvalidOperationException("Ein Eingang ist keine Ausgabe. Eine Rückerstattung als Gegenbuchung auf der Seite Ausgaben erfassen.");
                var ausgabeId = await ausgaben.BuchenAsync(new Dienste.NeueAusgabe(na.Text, na.Kategorie, null, u.Buchungsdatum, -u.Betrag, Zahlungsweg.Bank,
                    NutzungsdauerJahre: na.NutzungsdauerJahre, Notiz: "aus dem Bankabgleich"), von, ct);
                var neu = await db.Ausgaben.SingleAsync(x => x.Id == ausgabeId, ct);
                neu.Bankschluessel = u.Schluessel;
                u.Zuordnung = Bankzuordnung.Ausgabe;
                u.AusgabeId = ausgabeId;
                u.AusgabeNeu = true;
                u.Bezug = neu.Text;
                break;
            case Bankentscheidung.Privat:
                u.Zuordnung = Bankzuordnung.Privat;
                u.Bezug = u.Betrag > 0 ? "Einlage" : "Entnahme";
                break;
            case Bankentscheidung.Ignorieren:
                u.Zuordnung = Bankzuordnung.Ignoriert;
                u.Bezug = "nicht betrieblich / Umbuchung";
                break;
        }
        u.Stand = Bankstand.Bestaetigt;
        u.BestaetigtAmUtc = zeit.GetUtcNow().UtcDateTime;
        u.BestaetigtVon = von;
        Protokoll.Schreiben(db, zeit, von, "Bank", u.Id, "bestätigt", $"{u.Buchungsdatum:dd.MM.yyyy} {u.Betrag:0.00} € {u.Gegenpartei} → {u.Zuordnung}: {u.Bezug}");
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    public async Task RueckgaengigAsync(int id, string von, CancellationToken ct = default)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var u = await db.Bankumsaetze.SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new InvalidOperationException("Bankbewegung nicht gefunden.");
        if (u.Stand != Bankstand.Bestaetigt) throw new InvalidOperationException("Diese Bankbewegung ist nicht bestätigt.");
        var quelle = $"Bank:{u.Schluessel}";
        var heute = Ortszeit.Heute(zeit);
        switch (u.Zuordnung)
        {
            case Bankzuordnung.Rechnung or Bankzuordnung.DoubleOut:
                // Gegenbetrag je Rechnung, damit die Zahlung wieder offen ist; die ursprüngliche Zahlung bleibt stehen.
                var eigene = await db.Rechnungszahlungen.Where(z => z.Quelle == quelle).ToListAsync(ct);
                foreach (var g in eigene.GroupBy(z => z.RechnungId))
                    await rechnungen.ZahlungErfassenAsync(g.Key, u.Buchungsdatum, -g.Sum(z => z.Betrag), quelle + " (rückgängig)", von, ct);
                var fremde = await db.DoubleOutZahlungen.Where(z => z.Quelle == quelle).ToListAsync(ct);
                foreach (var g in fremde.GroupBy(z => z.Nummer))
                    await einnahmen.DoubleOutZahlungAsync(g.Key, u.Buchungsdatum, -g.Sum(z => z.Betrag), quelle + " (rückgängig)", von, ct);
                break;
            case Bankzuordnung.Ausgabe when u.AusgabeId is { } aid:
                var a = await db.Ausgaben.SingleAsync(x => x.Id == aid, ct);
                a.Bankschluessel = null;
                if (u.AusgabeNeu)
                {
                    if (a.AnlageId is not null) throw new InvalidOperationException("Die Ausgabe wurde als Anlagegut angelegt. Rückgängig geht dann nur im Anlagenverzeichnis.");
                    await db.SaveChangesAsync(ct);
                    await ausgaben.GegenbuchenAsync(aid, heute < a.Bezahlt ? a.Bezahlt : heute, "Bankzuordnung rückgängig", von, ct);
                }
                break;
        }
        Protokoll.Schreiben(db, zeit, von, "Bank", u.Id, "rückgängig", $"war {u.Zuordnung}: {u.Bezug}");
        u.Stand = Bankstand.Offen;
        u.Zuordnung = Bankzuordnung.Keine;
        u.Bezug = null;
        u.AusgabeId = null;
        u.AusgabeNeu = false;
        u.BestaetigtAmUtc = null;
        u.BestaetigtVon = null;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    private async Task ZahlungBuchenAsync(string nummer, DateOnly datum, decimal betrag, string quelle, string von, CancellationToken ct)
    {
        if (nummer.StartsWith(Rechnungsnummer.Vorsilbe + "-", StringComparison.Ordinal))
        {
            var r = await db.Rechnungen.AsNoTracking().SingleOrDefaultAsync(x => x.Nummer == nummer, ct) ?? throw new InvalidOperationException($"Rechnung {nummer} nicht gefunden.");
            await rechnungen.ZahlungErfassenAsync(r.Id, datum, betrag, quelle, von, ct);
        }
        else
        {
            await einnahmen.DoubleOutZahlungAsync(nummer, datum, betrag, quelle, von, ct);
        }
    }

    private static bool SiehtAusWieXml(byte[] inhalt)
    {
        var start = inhalt.AsSpan(0, Math.Min(inhalt.Length, 200));
        foreach (var b in start)
        {
            if (b is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n' or 0xEF or 0xBB or 0xBF or 0xFF or 0xFE or 0) continue;
            return b == (byte)'<';
        }
        return false;
    }

    private static string Vergleich(string iban, DateOnly tag, decimal betrag, string zweck) =>
        $"{iban}|{tag:yyyy-MM-dd}|{betrag.ToString(System.Globalization.CultureInfo.InvariantCulture)}|{string.Join(" ", zweck.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant()}";

    private static string? Kuerzen(string? s, int n) => s is null ? null : s.Length > n ? s[..n] : s;
}
