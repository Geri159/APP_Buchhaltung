using Buchhaltung.Data.Entities;
using Buchhaltung.Engine.Ea;
using Buchhaltung.Engine.Import;
using Buchhaltung.Engine.Rechnungen;
using Microsoft.EntityFrameworkCore;

namespace Buchhaltung.Data.Dienste;

public enum Einnahmequelle { Eigen, DoubleOut }

/// <summary>Eine Zeile der Einnahmenliste: eigene Rechnung oder Rechnung aus DoubleOut.</summary>
public sealed record Einnahmezeile(
    Einnahmequelle Quelle, int Id, string Nummer, string Kunde, string Land, string Art, string Steuerfall, DateOnly Rechnungsdatum,
    DateOnly? Faellig, decimal Betrag, decimal Bezahlt, DateOnly? BezahltAm, decimal BezahltImJahr, int ZahlungenImJahr, bool Storniert,
    string? Bezug)
{
    public bool IstStornoOderGutschrift => Betrag < 0 || Storniert || Art is "Storno" or "Gutschrift";
    public decimal Offen => Storniert || Betrag <= 0 ? 0 : Betrag - Bezahlt;
    public bool IstOffen => Offen > 0;
}

/// <summary>
/// Einnahmen aus eigenen Rechnungen und aus DoubleOut. Gezählt wird der Zufluss (Zahlungsdatum). Der DoubleOut-Import ist
/// wiederholbar: Schlüssel ist die Rechnungsnummer, neue Zahlungen kommen als Differenz dazu, Rechnungsdaten werden nie überschrieben.
/// </summary>
public sealed class EinnahmenDienst(BuchhaltungDb db, TimeProvider zeit, EinstellungDienst einstellungen)
{
    public const string DoubleOutBank = "Bank:";

    /// <summary>Alle Zeilen, die das Jahr betreffen: Rechnungsdatum im Jahr, Zahlung im Jahr oder noch offen.</summary>
    public async Task<List<Einnahmezeile>> ZeilenAsync(int jahr, CancellationToken ct = default)
    {
        var alle = await ZeilenRohAsync(jahr, ct);
        return alle.Where(z => z.Rechnungsdatum.Year == jahr || z.ZahlungenImJahr > 0 || z.IstOffen)
            .OrderByDescending(z => z.Rechnungsdatum).ThenByDescending(z => z.Nummer).ToList();
    }

    /// <summary>Für den Rechenkern: jede Zahlung als Einnahme mit Zahlungsdatum, offene Reste mit Fälligkeit.</summary>
    public async Task<List<Einnahme>> EinnahmenAsync(CancellationToken ct = default)
    {
        var ergebnis = new List<Einnahme>();
        var eigene = await db.Rechnungen.AsNoTracking().Include(r => r.Zahlungen).Where(r => r.Stand == Rechnungsstand.Ausgestellt).ToListAsync(ct);
        var storniert = eigene.Where(r => r.Art == Rechnungsart.Storno && r.BezugId is not null).Select(r => r.BezugId!.Value).ToHashSet();
        foreach (var r in eigene)
        {
            ergebnis.AddRange(r.Zahlungen.Select(z => new Einnahme(r.Nummer!, r.Rechnungsdatum, null, z.Datum, z.Betrag)));
            var offen = r.Betrag - r.Zahlungen.Sum(z => z.Betrag);
            if (r.Art == Rechnungsart.Rechnung && !storniert.Contains(r.Id) && offen > 0)
                ergebnis.Add(new Einnahme(r.Nummer!, r.Rechnungsdatum, r.Faellig, null, offen));
        }
        var ziel = await einstellungen.ZahlungszielAsync(ct);
        var doRechnungen = await db.DoubleOutRechnungen.AsNoTracking().ToListAsync(ct);
        var doZahlungen = (await db.DoubleOutZahlungen.AsNoTracking().ToListAsync(ct)).ToLookup(z => z.Nummer);
        foreach (var r in doRechnungen)
        {
            ergebnis.AddRange(doZahlungen[r.Nummer].Select(z => new Einnahme(r.Nummer, r.Datum, null, z.Datum, z.Betrag)));
            var offen = r.Brutto - doZahlungen[r.Nummer].Sum(z => z.Betrag);
            if (offen > 0 && !IstStorniert(r) && r.Brutto > 0)
                ergebnis.Add(new Einnahme(r.Nummer, r.Datum, r.Faellig ?? r.Datum.AddDays(ziel), null, offen));
        }
        return ergebnis;
    }

    /// <summary>Offene Rechnungen (eigene und DoubleOut) für den Bankabgleich: Beleg = Nummer, Betrag = offener Rest.</summary>
    public async Task<List<Einnahme>> OffeneAsync(CancellationToken ct = default) =>
        (await EinnahmenAsync(ct)).Where(e => e.IstOffen).ToList();

    private static bool IstStorniert(DoubleOutRechnungseintrag r) =>
        r.Stand.Equals("storniert", StringComparison.OrdinalIgnoreCase) || r.Art.Equals("Storno", StringComparison.OrdinalIgnoreCase);

    private async Task<List<Einnahmezeile>> ZeilenRohAsync(int jahr, CancellationToken ct)
    {
        var zeilen = new List<Einnahmezeile>();
        var eigene = await db.Rechnungen.AsNoTracking().Include(r => r.Zahlungen).Where(r => r.Stand == Rechnungsstand.Ausgestellt).ToListAsync(ct);
        var kunden = await db.Kunden.AsNoTracking().ToDictionaryAsync(k => k.Id, ct);
        var nummern = eigene.ToDictionary(r => r.Id, r => r.Nummer!);
        var stornoVon = eigene.Where(r => r.Art == Rechnungsart.Storno && r.BezugId is not null).ToDictionary(r => r.BezugId!.Value, r => r.Nummer!);
        foreach (var r in eigene)
        {
            var k = kunden.GetValueOrDefault(r.KundeId);
            var imJahr = r.Zahlungen.Where(z => z.Datum.Year == jahr).ToList();
            var bezug = r.BezugId is { } b ? $"zu {nummern.GetValueOrDefault(b)}" : stornoVon.TryGetValue(r.Id, out var s) ? $"storniert durch {s}" : null;
            zeilen.Add(new Einnahmezeile(Einnahmequelle.Eigen, r.Id, r.Nummer!, k?.Name ?? "?", k?.Land ?? "AT", Rechnungstexte.Titel(r.Art),
                "Kleinunternehmer", r.Rechnungsdatum, r.Faellig, r.Betrag, r.Zahlungen.Sum(z => z.Betrag), r.Zahlungen.Select(z => (DateOnly?)z.Datum).Max(),
                imJahr.Sum(z => z.Betrag), imJahr.Count, stornoVon.ContainsKey(r.Id) || r.Art == Rechnungsart.Storno, bezug));
        }
        var ziel = await einstellungen.ZahlungszielAsync(ct);
        var doZahlungen = (await db.DoubleOutZahlungen.AsNoTracking().ToListAsync(ct)).ToLookup(z => z.Nummer);
        foreach (var r in await db.DoubleOutRechnungen.AsNoTracking().ToListAsync(ct))
        {
            var z = doZahlungen[r.Nummer].ToList();
            var imJahr = z.Where(x => x.Datum.Year == jahr).ToList();
            zeilen.Add(new Einnahmezeile(Einnahmequelle.DoubleOut, r.Id, r.Nummer, r.Kunde, r.Land, r.Art, r.Steuerfall, r.Datum, r.Faellig ?? r.Datum.AddDays(ziel),
                r.Brutto, z.Sum(x => x.Betrag), z.Select(x => (DateOnly?)x.Datum).Max(), imJahr.Sum(x => x.Betrag), imJahr.Count, IstStorniert(r),
                IstStorniert(r) ? r.Stand : null));
        }
        return zeilen;
    }

    public Task<DoubleOutImportlauf?> LetzterImportAsync(CancellationToken ct = default) =>
        db.DoubleOutImporte.AsNoTracking().OrderByDescending(i => i.Id).FirstOrDefaultAsync(ct);

    /// <summary>
    /// Übernimmt den DoubleOut-Export. Neu: Rechnung anlegen (Kunde in den Kundenstamm). Bekannt: nur eine neue Zahlung (Differenz zwischen
    /// „Bezahlt“ im Export und den schon erfassten Zahlungen) und der Stand; abweichende Rechnungsdaten werden gemeldet, nicht überschrieben.
    /// </summary>
    public async Task<DoubleOutImportlauf> ImportierenAsync(DoubleOutImport import, string dateiname, string von, CancellationToken ct = default)
    {
        var jetzt = zeit.GetUtcNow().UtcDateTime;
        var lauf = new DoubleOutImportlauf { Dateiname = Path.GetFileName(dateiname), ZeitUtc = jetzt, Von = von, Gelesen = import.Rechnungen.Count };
        var meldungen = new List<string>(import.Fehler);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var vorhandene = await db.DoubleOutRechnungen.ToDictionaryAsync(r => r.Nummer, ct);
        var bezahlt = (await db.DoubleOutZahlungen.AsNoTracking().ToListAsync(ct)).GroupBy(z => z.Nummer).ToDictionary(g => g.Key, g => g.Sum(z => z.Betrag));
        var kunden = await db.Kunden.ToListAsync(ct);
        foreach (var r in import.Rechnungen)
        {
            var geaendert = false;
            var istNeu = !vorhandene.ContainsKey(r.Nummer);
            if (!vorhandene.TryGetValue(r.Nummer, out var e))
            {
                e = await RechnungAnlegenAsync(db, zeit, kunden, r, lauf.Dateiname, von, jetzt, ct);
                vorhandene[r.Nummer] = e;
                lauf.Neu++;
            }
            else
            {
                var abweichung = Abweichung(e, r);
                if (abweichung is not null)
                {
                    lauf.Abweichungen++;
                    meldungen.Add($"{r.Nummer}: {abweichung} (nicht übernommen, in DoubleOut prüfen)");
                }
                if (!string.Equals(e.Stand, r.Stand, StringComparison.OrdinalIgnoreCase))
                {
                    Protokoll.Schreiben(db, zeit, von, "DoubleOut", r.Nummer, "Stand geändert", $"{e.Stand} → {r.Stand}");
                    e.Stand = r.Stand;
                    e.AktualisiertAmUtc = jetzt;
                    geaendert = true;
                }
            }

            var bekannt = bezahlt.GetValueOrDefault(r.Nummer);
            if (r.Bezahlt > bekannt)
            {
                if (r.BezahltAm is not { } am)
                {
                    meldungen.Add($"{r.Nummer}: bezahlt {r.Bezahlt:0.00} €, aber ohne Zahlungsdatum (nicht übernommen).");
                }
                else
                {
                    var neu = r.Bezahlt - bekannt;
                    db.DoubleOutZahlungen.Add(new DoubleOutZahlung { Nummer = r.Nummer, Datum = am, Betrag = neu, Quelle = $"Import {lauf.Dateiname}", AngelegtAmUtc = jetzt, AngelegtVon = von });
                    bezahlt[r.Nummer] = r.Bezahlt;
                    Protokoll.Schreiben(db, zeit, von, "DoubleOut", r.Nummer, "Zahlung", $"{neu:0.00} € am {am:dd.MM.yyyy} ({lauf.Dateiname})");
                    if (!istNeu) lauf.ZahlungErgaenzt++;
                    geaendert = true;
                }
            }
            else if (r.Bezahlt < bekannt)
            {
                lauf.Abweichungen++;
                meldungen.Add($"{r.Nummer}: in DoubleOut {r.Bezahlt:0.00} € bezahlt, hier schon {bekannt:0.00} € erfasst (z. B. aus dem Bankabgleich).");
            }
            if (!istNeu && !geaendert) lauf.Unveraendert++;
        }
        lauf.Meldungen = meldungen.Count == 0 ? null : string.Join("\n", meldungen).Length > 8000 ? string.Join("\n", meldungen)[..8000] : string.Join("\n", meldungen);
        db.DoubleOutImporte.Add(lauf);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return lauf;
    }

    /// <summary>Zahlung aus dem Bankabgleich (bzw. Gegenbetrag beim Rückgängigmachen).</summary>
    public async Task DoubleOutZahlungAsync(string nummer, DateOnly datum, decimal betrag, string quelle, string von, CancellationToken ct = default)
    {
        if (!await db.DoubleOutRechnungen.AnyAsync(r => r.Nummer == nummer, ct)) throw new InvalidOperationException($"DoubleOut-Rechnung {nummer} ist nicht importiert.");
        db.DoubleOutZahlungen.Add(new DoubleOutZahlung { Nummer = nummer, Datum = datum, Betrag = betrag, Quelle = quelle, AngelegtAmUtc = zeit.GetUtcNow().UtcDateTime, AngelegtVon = von });
        Protokoll.Schreiben(db, zeit, von, "DoubleOut", nummer, "Zahlung", $"{betrag:0.00} € am {datum:dd.MM.yyyy} ({quelle})");
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Legt eine DoubleOut-Rechnung an (CSV und Schnittstelle), den Kunden bei Bedarf im Kundenstamm. Speichert nicht selbst (außer dem Kunden).</summary>
    internal static async Task<DoubleOutRechnungseintrag> RechnungAnlegenAsync(BuchhaltungDb db, TimeProvider zeit, List<Kunde> kunden, DoubleOutRechnung r,
        string quelle, string von, DateTime jetzt, CancellationToken ct)
    {
        var kunde = kunden.FirstOrDefault(k => string.Equals(k.Name.Trim(), r.Kunde.Trim(), StringComparison.OrdinalIgnoreCase));
        if (kunde is null && r.Kunde.Trim().Length > 0)
        {
            kunde = new Kunde { Name = r.Kunde.Trim(), Land = r.Land.Length == 2 ? r.Land.ToUpperInvariant() : "AT", Uid = r.Uid, AusDoubleOut = true, AngelegtAmUtc = jetzt };
            db.Kunden.Add(kunde);
            await db.SaveChangesAsync(ct);
            kunden.Add(kunde);
            Protokoll.Schreiben(db, zeit, von, "Kunde", kunde.Id, "angelegt", $"{kunde.Name} (aus DoubleOut {r.Nummer})");
        }
        else if (kunde is not null && !kunde.AusDoubleOut)
        {
            kunde.AusDoubleOut = true;
        }
        var e = new DoubleOutRechnungseintrag
        {
            Nummer = r.Nummer, Art = r.Art, Datum = r.Datum, Kunde = r.Kunde, KundeId = kunde?.Id, Land = r.Land, Uid = r.Uid, Leistung = r.Leistung,
            LeistungVon = r.LeistungVon, LeistungBis = r.LeistungBis, Netto = r.Netto, Umsatzsteuer = r.Umsatzsteuer, Brutto = r.Brutto,
            Steuerfall = r.Steuerfall, Stand = r.Stand, ImportiertAmUtc = jetzt, AktualisiertAmUtc = jetzt,
        };
        db.DoubleOutRechnungen.Add(e);
        Protokoll.Schreiben(db, zeit, von, "DoubleOut", r.Nummer, "Rechnung übernommen", $"{r.Kunde}, {r.Brutto:0.00} €, {r.Datum:dd.MM.yyyy}, {quelle}");
        return e;
    }

    internal static string? Abweichung(DoubleOutRechnungseintrag e, DoubleOutRechnung r)
    {
        var teile = new List<string>();
        if (e.Brutto != r.Brutto) teile.Add($"Betrag {e.Brutto:0.00} → {r.Brutto:0.00}");
        if (e.Datum != r.Datum) teile.Add($"Datum {e.Datum:dd.MM.yyyy} → {r.Datum:dd.MM.yyyy}");
        if (!string.Equals(e.Kunde, r.Kunde, StringComparison.Ordinal)) teile.Add($"Kunde „{e.Kunde}“ → „{r.Kunde}“");
        return teile.Count == 0 ? null : string.Join(", ", teile);
    }
}
