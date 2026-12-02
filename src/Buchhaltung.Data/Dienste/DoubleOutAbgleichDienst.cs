using System.Text;
using Buchhaltung.Data.Entities;
using Buchhaltung.Engine.Import;
using Microsoft.EntityFrameworkCore;

namespace Buchhaltung.Data.Dienste;

/// <summary>Ergebnis eines Abholens: der Lauf (für „Letzter Import“) und die Rechnungen, deren Beleg noch abzuholen ist.</summary>
public sealed record Abholergebnis(DoubleOutImportlauf Lauf, IReadOnlyList<string> BelegeFehlen);

/// <summary>
/// Übernimmt, was die DoubleOut-Schnittstelle liefert (docs/schnittstelle-doubleout.md): Rechnungen wie beim CSV-Import (nie überschrieben,
/// Abweichungen gemeldet), Zahlungen aber einzeln mit der DoubleOut-Id. Aus dem CSV übernommene Zahlungen werden per Gegenbuchung ersetzt,
/// Zahlungen aus dem Bankabgleich nur verknüpft. Belege (HTML und eingefrorener Inhalt) landen mit Prüfsumme in der Belegablage.
/// </summary>
public sealed class DoubleOutAbgleichDienst(BuchhaltungDb db, TimeProvider zeit, Belegablage ablage)
{
    public const string Laufname = "Schnittstelle";
    public const string Quelle = "DoubleOut-Schnittstelle";
    public const string Abgewiesen = "abgewiesen";

    /// <summary>Ab wann beim nächsten Mal gefragt wird: Stand des letzten gelungenen Abholens, ein paar Minuten früher (Doppeltes ist harmlos).</summary>
    public async Task<DateTime?> SeitAsync(CancellationToken ct = default)
    {
        var stand = await db.DoubleOutImporte.AsNoTracking().Where(l => l.Dateiname == Laufname && l.StandUtc != null)
            .OrderByDescending(l => l.Id).Select(l => l.StandUtc).FirstOrDefaultAsync(ct);
        return stand?.AddMinutes(-5);
    }

    /// <summary>Letztes Abholen über die Schnittstelle (gelungen oder nicht).</summary>
    public Task<DoubleOutImportlauf?> LetzterLaufAsync(CancellationToken ct = default) =>
        db.DoubleOutImporte.AsNoTracking().Where(l => l.Dateiname == Laufname).OrderByDescending(l => l.Id).FirstOrDefaultAsync(ct);

    /// <summary>Hält ein fehlgeschlagenes Abholen fest (ohne Stand, das nächste Mal wird wieder ab dem letzten gelungenen gefragt).</summary>
    public async Task FehlerVermerkenAsync(string text, string von, CancellationToken ct = default)
    {
        db.DoubleOutImporte.Add(new DoubleOutImportlauf { Dateiname = Laufname, ZeitUtc = zeit.GetUtcNow().UtcDateTime, Von = von, Meldungen = Kuerzen(text, 8000) });
        await db.SaveChangesAsync(ct);
    }

    public async Task<Abholergebnis> UebernehmenAsync(SsListe liste, string von, CancellationToken ct = default)
    {
        var jetzt = zeit.GetUtcNow().UtcDateTime;
        var lauf = new DoubleOutImportlauf { Dateiname = Laufname, ZeitUtc = jetzt, Von = von, Gelesen = liste.Rechnungen.Count, StandUtc = liste.Stand };
        var meldungen = new List<string>();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var vorhandene = await db.DoubleOutRechnungen.ToDictionaryAsync(r => r.Nummer, ct);
        var zahlungen = (await db.DoubleOutZahlungen.ToListAsync(ct)).ToLookup(z => z.Nummer);
        var kunden = await db.Kunden.ToListAsync(ct);

        foreach (var r in liste.Rechnungen.DistinctBy(r => r.Nummer))
        {
            if (string.IsNullOrWhiteSpace(r.Nummer) || r.Nummer.Length > 30)
            {
                meldungen.Add($"Rechnung ohne gültige Nummer („{r.Nummer}“) übersprungen.");
                continue;
            }
            var zeile = r.AlsZeile();
            var geaendert = false;
            var istNeu = !vorhandene.TryGetValue(r.Nummer, out var e);
            if (e is null)
            {
                e = await EinnahmenDienst.RechnungAnlegenAsync(db, zeit, kunden, zeile, Laufname, von, jetzt, ct);
                e.Faellig = r.Faellig;
                e.Pruefsumme = r.Pruefsumme;
                vorhandene[r.Nummer] = e;
                lauf.Neu++;
            }
            else
            {
                if (EinnahmenDienst.Abweichung(e, zeile) is { } abweichung)
                {
                    lauf.Abweichungen++;
                    meldungen.Add($"{r.Nummer}: {abweichung} (nicht übernommen, in DoubleOut prüfen)");
                }
                if (!string.IsNullOrEmpty(r.Stand) && !string.Equals(e.Stand, r.Stand, StringComparison.OrdinalIgnoreCase))
                {
                    Protokoll.Schreiben(db, zeit, von, "DoubleOut", r.Nummer, "Stand geändert", $"{e.Stand} → {r.Stand}");
                    e.Stand = r.Stand;
                    geaendert = true;
                }
                if (e.Faellig is null && r.Faellig is not null) { e.Faellig = r.Faellig; geaendert = true; }
                if (e.Pruefsumme is null && r.Pruefsumme is not null) { e.Pruefsumme = r.Pruefsumme; geaendert = true; }
                else if (r.Pruefsumme is not null && e.Pruefsumme != r.Pruefsumme)
                {
                    lauf.Abweichungen++;
                    meldungen.Add($"{r.Nummer}: Prüfsumme in DoubleOut hat sich geändert (Beleg bleibt wie abgelegt, in DoubleOut prüfen).");
                }
                if (geaendert) e.AktualisiertAmUtc = jetzt;
            }

            // Zahlungen
            var lokal = zahlungen[r.Nummer].ToList();
            var plan = Zahlungsabgleich.Planen(r.Nummer, r.Zahlungen ?? [],
                lokal.Select(z => new LokaleZahlung(z.Id, z.Datum, z.Betrag, z.Quelle, z.DoubleOutId)).ToList());
            meldungen.AddRange(plan.Meldungen);
            foreach (var (lokalId, doId) in plan.Verknuepfen)
            {
                var z = lokal.Single(x => x.Id == lokalId);
                z.DoubleOutId = doId;
                Protokoll.Schreiben(db, zeit, von, "DoubleOut", r.Nummer, "Zahlung verknüpft", $"{z.Betrag:0.00} € am {z.Datum:dd.MM.yyyy} ({z.Quelle}) ist in DoubleOut erfasst");
            }
            foreach (var csv in plan.CsvErsetzen)
            {
                var z = lokal.Single(x => x.Id == csv.Id);
                z.DoubleOutId = Zahlungsabgleich.CsvErsetzt;
                db.DoubleOutZahlungen.Add(new DoubleOutZahlung
                {
                    Nummer = r.Nummer, Datum = z.Datum, Betrag = -z.Betrag, Quelle = Kuerzen(z.Quelle + " (ersetzt durch Schnittstelle)", 200)!,
                    DoubleOutId = Zahlungsabgleich.CsvErsetzt, AngelegtAmUtc = jetzt, AngelegtVon = von,
                });
                Protokoll.Schreiben(db, zeit, von, "DoubleOut", r.Nummer, "CSV-Zahlung ersetzt", $"{-z.Betrag:0.00} € am {z.Datum:dd.MM.yyyy} (Gegenbuchung zu {z.Quelle})");
                geaendert = true;
            }
            foreach (var n in plan.Neu)
            {
                db.DoubleOutZahlungen.Add(new DoubleOutZahlung
                {
                    Nummer = r.Nummer, Datum = n.Datum, Betrag = n.Betrag, Quelle = Quelle, DoubleOutId = Kuerzen(n.Id, 64), AngelegtAmUtc = jetzt, AngelegtVon = von,
                });
                Protokoll.Schreiben(db, zeit, von, "DoubleOut", r.Nummer, "Zahlung", $"{n.Betrag:0.00} € am {n.Datum:dd.MM.yyyy} ({Quelle})");
                geaendert = true;
            }
            if (plan.Neu.Count > 0 && !istNeu) lauf.ZahlungErgaenzt++;
            if (!istNeu && !geaendert && plan.Verknuepfen.Count == 0) lauf.Unveraendert++;
        }
        lauf.Meldungen = meldungen.Count == 0 ? null : Kuerzen(string.Join("\n", meldungen), 8000);
        db.DoubleOutImporte.Add(lauf);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        // Auch Belege, die bei einem früheren Abholen nicht geklappt haben (höchstens 50 je Lauf).
        var belege = await db.DoubleOutRechnungen.AsNoTracking().Where(r => r.BelegId == null && r.Pruefsumme != null)
            .OrderBy(r => r.Datum).ThenBy(r => r.Nummer).Select(r => r.Nummer).Take(50).ToListAsync(ct);
        return new Abholergebnis(lauf, belege);
    }

    /// <summary>Hängt Hinweise (z. B. zu Belegen und Rückmeldungen) an den Lauf an.</summary>
    public async Task MeldungenErgaenzenAsync(int laufId, IReadOnlyList<string> meldungen, CancellationToken ct = default)
    {
        if (meldungen.Count == 0) return;
        var lauf = await db.DoubleOutImporte.SingleAsync(l => l.Id == laufId, ct);
        lauf.Meldungen = Kuerzen(string.Join("\n", (lauf.Meldungen is null ? [] : new[] { lauf.Meldungen }).Concat(meldungen)), 8000);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Legt den Beleg einer Rechnung ab: eingefrorener Inhalt (geprüft gegen die Prüfsumme) und die HTML-Fassung. Liefert einen Fehlertext,
    /// wenn die Prüfsumme nicht stimmt (dann wird nichts abgelegt).
    /// </summary>
    public async Task<string?> BelegAblegenAsync(string nummer, string inhaltRoh, byte[] html, string von, CancellationToken ct = default)
    {
        var e = await db.DoubleOutRechnungen.SingleOrDefaultAsync(r => r.Nummer == nummer, ct);
        if (e is null || e.BelegId is not null) return null;
        var json = Encoding.UTF8.GetBytes(inhaltRoh);
        if (e.Pruefsumme is not null && Belegablage.Pruefsumme(json) != e.Pruefsumme)
            return $"{nummer}: Prüfsumme des Inhalts stimmt nicht, Beleg nicht abgelegt.";
        var ordner = $"doubleout/{e.Datum.Year}";
        var name = nummer.Replace('/', '-');
        var inhalt = await Belegspeicher.AnlegenAsync(db, zeit, ablage, ordner, $"{name}.json", json, "application/json", "json", von, ct);
        var beleg = await Belegspeicher.AnlegenAsync(db, zeit, ablage, ordner, $"{name}.html", html, "text/html", "html", von, ct);
        e.InhaltBelegId = inhalt.Id;
        e.BelegId = beleg.Id;
        Protokoll.Schreiben(db, zeit, von, "DoubleOut", nummer, "Beleg abgelegt", $"Prüfsumme {inhalt.Pruefsumme[..12]}…");
        await db.SaveChangesAsync(ct);
        return null;
    }

    /// <summary>Zahlungen aus dem Bankabgleich, die DoubleOut noch nicht kennt (nur „Gleicher Server“ meldet sie zurück).</summary>
    public Task<List<DoubleOutZahlung>> ZurueckzumeldenAsync(CancellationToken ct = default) =>
        db.DoubleOutZahlungen.AsNoTracking().Where(z => z.Quelle.StartsWith("Bank:") && z.DoubleOutId == null).OrderBy(z => z.Id).ToListAsync(ct);

    /// <summary>
    /// Vermerkt das Ergebnis einer Rückmeldung: Antwort von DoubleOut (die Rechnung mit der neuen Zahlung) oder ein Ablehnungsgrund.
    /// Eine abgelehnte Zahlung wird nicht noch einmal gemeldet.
    /// </summary>
    public async Task RueckmeldungVermerkenAsync(int zahlungId, SsRechnung? antwort, string? abgelehnt, string von, CancellationToken ct = default)
    {
        var z = await db.DoubleOutZahlungen.SingleAsync(x => x.Id == zahlungId, ct);
        if (z.DoubleOutId is not null) return;
        if (antwort?.Zahlungen?.FirstOrDefault(x => DoubleOutSchnittstelle.VonReferenz(x, z.Quelle)) is { } gemeldet)
        {
            z.DoubleOutId = Kuerzen(gemeldet.Id, 64);
            Protokoll.Schreiben(db, zeit, von, "DoubleOut", z.Nummer, "Zahlung an DoubleOut gemeldet", $"{z.Betrag:0.00} € am {z.Datum:dd.MM.yyyy} ({z.Quelle})");
        }
        else
        {
            z.DoubleOutId = Abgewiesen;
            Protokoll.Schreiben(db, zeit, von, "DoubleOut", z.Nummer, "Rückmeldung abgelehnt", $"{z.Betrag:0.00} € am {z.Datum:dd.MM.yyyy}: {abgelehnt ?? "DoubleOut hat die Zahlung nicht bestätigt"}");
        }
        await db.SaveChangesAsync(ct);
    }

    private static string? Kuerzen(string? s, int n) => s is null ? null : s.Length > n ? s[..n] : s;
}
