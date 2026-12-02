using Buchhaltung.Data.Entities;
using Buchhaltung.Engine;
using Buchhaltung.Engine.Anlagen;
using Buchhaltung.Engine.Ea;
using Microsoft.EntityFrameworkCore;

namespace Buchhaltung.Data.Dienste;

/// <summary>Eine Anlage, die vor dem Start der Buchhaltung angeschafft wurde (Altbestand, keine Ausgabe in dieser Buchhaltung).</summary>
public sealed record NeueAnlage(string Bezeichnung, DateOnly InBetriebAb, decimal Anschaffungskosten, int NutzungsdauerJahre, NeuerBeleg? Beleg = null);

/// <summary>Eine Zeile des Anlagenverzeichnisses für ein Jahr.</summary>
/// <param name="Afa">AfA im Jahr.</param>
/// <param name="Halbjahr">Im Jahr nur halbe AfA (Halbjahresregel bzw. Ausscheiden im ersten Halbjahr).</param>
/// <param name="BuchwertEnde">Buchwert am 31.12. des Jahres (0 nach dem Ausscheiden).</param>
/// <param name="Abgang">Restbuchwert, der beim Ausscheiden im Jahr als Ausgabe abgeht.</param>
public sealed record Anlagezeile(Anlagegut Anlage, Beleg? Beleg, IReadOnlyList<AfaJahr> Plan, decimal Afa, bool Halbjahr, decimal BuchwertEnde, decimal Abgang)
{
    public bool AusgeschiedenImJahr(int jahr) => Anlage.AusgeschiedenAm?.Year == jahr;
}

/// <summary>
/// Anlagenverzeichnis: Anlagen entstehen beim Buchen einer Ausgabe über der GWG-Grenze oder als Altbestand. Nichts wird gelöscht;
/// Ausscheiden (Verkauf, Defekt, Entnahme) wird einmal mit Datum und Grund erfasst.
/// </summary>
public sealed class AnlagenDienst(BuchhaltungDb db, TimeProvider zeit, Belegablage ablage, AusgabenDienst ausgaben)
{
    public static Anlage Fuer(Anlagegut a) => new(a.Nummer, a.Bezeichnung, a.InBetriebAb, a.Anschaffungskosten, a.NutzungsdauerJahre, a.AusgeschiedenAm);

    /// <summary>Alle Anlagen, die im Jahr im Betrieb waren (in Betrieb bis 31.12., nicht vor dem Jahr ausgeschieden).</summary>
    public async Task<List<Anlagezeile>> VerzeichnisAsync(int jahr, CancellationToken ct = default)
    {
        var anlagen = await db.Anlagen.AsNoTracking()
            .Where(a => a.InBetriebAb.Year <= jahr && (a.AusgeschiedenAm == null || a.AusgeschiedenAm.Value.Year >= jahr))
            .OrderBy(a => a.Nummer).ToListAsync(ct);
        var belegIds = anlagen.Where(a => a.BelegId is not null).Select(a => a.BelegId!.Value).ToList();
        var belege = await db.Belege.AsNoTracking().Where(b => belegIds.Contains(b.Id)).ToDictionaryAsync(b => b.Id, ct);
        return anlagen.Select(a =>
        {
            var plan = Afa.Plan(Fuer(a));
            var z = plan.FirstOrDefault(p => p.Jahr == jahr);
            return new Anlagezeile(a, a.BelegId is { } bi ? belege.GetValueOrDefault(bi) : null, plan,
                z?.Afa ?? 0m, z?.Halbjahr ?? false, z?.BuchwertEnde ?? 0m, z?.Restbuchwert ?? 0m);
        }).ToList();
    }

    /// <summary>AfA und Restbuchwerte ausgeschiedener Anlagen eines Jahres (für die Einnahmen-Ausgaben-Rechnung).</summary>
    public async Task<(decimal Afa, decimal Abgang)> JahrAsync(int jahr, CancellationToken ct = default)
    {
        var anlagen = (await db.Anlagen.AsNoTracking().Where(a => a.InBetriebAb.Year <= jahr).ToListAsync(ct)).Select(Fuer).ToList();
        return (Geld.Runden(Afa.ImJahr(anlagen, jahr)), Geld.Runden(Afa.AbgangImJahr(anlagen, jahr)));
    }

    /// <summary>Altbestand erfassen: Anlage ohne Ausgabe (Kauf vor dem Start der Buchhaltung).</summary>
    public async Task<int> ErfassenAsync(NeueAnlage n, string von, CancellationToken ct = default)
    {
        var heute = Ortszeit.Heute(zeit);
        if (string.IsNullOrWhiteSpace(n.Bezeichnung)) throw new InvalidOperationException("Bezeichnung fehlt.");
        if (n.InBetriebAb > heute) throw new InvalidOperationException("Die Inbetriebnahme liegt in der Zukunft.");
        if (n.Anschaffungskosten <= 0 || n.Anschaffungskosten != Geld.Runden(n.Anschaffungskosten))
            throw new InvalidOperationException("Die Anschaffungskosten müssen größer als 0 sein und höchstens 2 Nachkommastellen haben.");
        if (n.NutzungsdauerJahre is < 1 or > 50) throw new InvalidOperationException("Die Nutzungsdauer muss zwischen 1 und 50 Jahren liegen.");
        var grenze = await ausgaben.GwgGrenzeAsync(n.InBetriebAb.Year, von, ct);
        if (Gwg.IstSofortAusgabe(n.Anschaffungskosten, grenze))
            throw new InvalidOperationException($"Bis {grenze:#,##0.00} € (GWG-Grenze {n.InBetriebAb.Year}) ist das keine Anlage, sondern eine Ausgabe.");

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        Beleg? beleg = null;
        if (n.Beleg is { } neu)
        {
            if (neu.Inhalt.Length > Belegdatei.HoechstGroesse) throw new InvalidOperationException("Der Beleg darf höchstens 15 MB groß sein.");
            var art = Belegdatei.Erkennen(neu.Inhalt) ?? throw new InvalidOperationException("Als Beleg gehen PDF, JPG, PNG, HEIC und WebP.");
            beleg = await Belegspeicher.AnlegenAsync(db, zeit, ablage, $"anlagen/{n.InBetriebAb.Year}", neu.Dateiname, neu.Inhalt, art.Typ, art.Endung, von, ct);
        }
        var nummern = await db.Anlagen.Select(a => a.Nummer).ToListAsync(ct);
        var anlage = new Anlagegut
        {
            Nummer = Anlagennummer.Naechste(nummern), Bezeichnung = n.Bezeichnung.Trim(), InBetriebAb = n.InBetriebAb,
            Anschaffungskosten = n.Anschaffungskosten, NutzungsdauerJahre = n.NutzungsdauerJahre, BelegId = beleg?.Id,
            AngelegtAmUtc = zeit.GetUtcNow().UtcDateTime, AngelegtVon = von,
        };
        db.Anlagen.Add(anlage);
        await db.SaveChangesAsync(ct);
        Protokoll.Schreiben(db, zeit, von, "Anlage", anlage.Id, "erfasst (Altbestand)",
            $"{anlage.Nummer} {anlage.Bezeichnung}, {anlage.Anschaffungskosten:0.00} €, {anlage.NutzungsdauerJahre} Jahre, in Betrieb {anlage.InBetriebAb:dd.MM.yyyy}");
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return anlage.Id;
    }

    /// <summary>Ausscheiden (einmalig). Der Restbuchwert geht im Jahr des Ausscheidens als Ausgabe ab [prüfen].</summary>
    public async Task AusscheidenAsync(int id, DateOnly datum, string grund, string von, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(grund)) throw new InvalidOperationException("Bitte den Grund angeben (z. B. Verkauf, Defekt, Entnahme).");
        var a = await db.Anlagen.SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new InvalidOperationException("Anlage nicht gefunden.");
        if (a.AusgeschiedenAm is not null) throw new InvalidOperationException($"{a.Nummer} ist schon am {a.AusgeschiedenAm:dd.MM.yyyy} ausgeschieden.");
        if (datum < a.InBetriebAb) throw new InvalidOperationException("Das Ausscheiden kann nicht vor der Inbetriebnahme liegen.");
        if (datum > Ortszeit.Heute(zeit)) throw new InvalidOperationException("Das Ausscheiden liegt in der Zukunft.");
        a.AusgeschiedenAm = datum;
        a.AusscheidenGrund = grund.Trim();
        var rest = Afa.Plan(Fuer(a)).FirstOrDefault(p => p.Jahr == datum.Year)?.Restbuchwert ?? 0m;
        Protokoll.Schreiben(db, zeit, von, "Anlage", a.Id, "ausgeschieden", $"{a.Nummer} am {datum:dd.MM.yyyy}: {a.AusscheidenGrund}, Restbuchwert {rest:0.00} €");
        await db.SaveChangesAsync(ct);
    }
}
