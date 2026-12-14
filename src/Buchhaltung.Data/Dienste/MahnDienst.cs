using Buchhaltung.Data.Entities;
using Buchhaltung.Engine;
using Buchhaltung.Engine.Post;
using Buchhaltung.Engine.Rechnungen;
using Microsoft.EntityFrameworkCore;

namespace Buchhaltung.Data.Dienste;

/// <summary>Eine überfällige eigene Rechnung mit ihrem Mahnstand.</summary>
/// <param name="Bisher">Letzte erfolgreiche Mahnung (null = noch keine).</param>
/// <param name="Naechste">Nächste Stufe (null = alle Stufen geschickt).</param>
public sealed record Mahnzeile(int RechnungId, string Nummer, string Kunde, string? Email, DateOnly Rechnungsdatum, DateOnly Faellig, decimal Betrag,
    decimal Offen, Mahnung? Bisher, Mahnvorschlag? Naechste)
{
    public int TageUeberfaellig(DateOnly heute) => heute.DayNumber - Faellig.DayNumber;
}

/// <summary>Vorschlag für das Fenster „Mahnung vorbereiten“.</summary>
public sealed record Mahnentwurf(int Stufe, string StufeName, DateOnly NeueFrist, string? An, string Betreff, string Text, decimal Offen, string Dateiname);

/// <summary>
/// Mahnwesen der eigenen Rechnungen: überfällige Rechnungen mit Mahnstand, Vorschlag der nächsten Stufe, Mahnung per E-Mail (Originalrechnung
/// im Anhang) oder nur vermerkt. Jede Mahnung steht in <see cref="BuchhaltungDb.Mahnungen"/> und im Protokoll; die Rechnung bleibt unverändert.
/// </summary>
public sealed class MahnDienst(BuchhaltungDb db, TimeProvider zeit, RechnungDienst rechnungen, EinstellungDienst einstellungen, IMailVersand versand)
{
    public const string WegMail = "E-Mail";
    public const string WegVermerkt = "vermerkt";

    /// <summary>Alle ausgestellten, nicht stornierten Rechnungen mit offenem Betrag, deren Fälligkeit vorbei ist (alle Jahre), älteste zuerst.</summary>
    public async Task<List<Mahnzeile>> UeberfaelligAsync(CancellationToken ct = default) =>
        await UeberfaelligAsync(db, Ortszeit.Heute(zeit), await einstellungen.MahnstufenAsync(ct), ct);

    /// <summary>Ohne Mail-Versand, für Menü und Übersicht.</summary>
    public static async Task<List<Mahnzeile>> UeberfaelligAsync(BuchhaltungDb db, DateOnly heute, IReadOnlyList<Mahnstufe> stufen, CancellationToken ct = default)
    {
        var kandidaten = await db.Rechnungen.AsNoTracking().Include(r => r.Zahlungen)
            .Where(r => r.Art == Rechnungsart.Rechnung && r.Stand == Rechnungsstand.Ausgestellt && !r.Verworfen && r.Faellig < heute)
            .ToListAsync(ct);
        if (kandidaten.Count == 0) return [];
        var ids = kandidaten.Select(r => r.Id).ToList();
        var storniert = await db.Rechnungen.AsNoTracking()
            .Where(r => r.BezugId != null && ids.Contains(r.BezugId.Value) && r.Art == Rechnungsart.Storno && r.Stand == Rechnungsstand.Ausgestellt)
            .Select(r => r.BezugId!.Value).ToListAsync(ct);
        // Gutschriften mindern den offenen Betrag.
        var gutschriften = (await db.Rechnungen.AsNoTracking()
                .Where(r => r.BezugId != null && ids.Contains(r.BezugId.Value) && r.Art == Rechnungsart.Gutschrift && r.Stand == Rechnungsstand.Ausgestellt)
                .Select(r => new { Bezug = r.BezugId!.Value, r.Betrag }).ToListAsync(ct))
            .GroupBy(g => g.Bezug).ToDictionary(g => g.Key, g => g.Sum(x => Math.Abs(x.Betrag)));
        var mahnungen = (await db.Mahnungen.AsNoTracking().Where(m => ids.Contains(m.RechnungId) && m.Ok).ToListAsync(ct))
            .ToLookup(m => m.RechnungId);
        var kunden = await db.Kunden.AsNoTracking().ToDictionaryAsync(k => k.Id, ct);
        var ergebnis = new List<Mahnzeile>();
        foreach (var r in kandidaten.Where(r => !storniert.Contains(r.Id)))
        {
            var offen = Geld.Runden(r.Betrag - r.Zahlungen.Sum(z => z.Betrag) - gutschriften.GetValueOrDefault(r.Id));
            if (offen <= 0) continue;
            var bisher = mahnungen[r.Id].OrderBy(m => m.Datum).ThenBy(m => m.Id).ToList();
            var naechste = Mahnwesen.Naechste(r.Faellig, offen, bisher.Select(m => new BisherigeMahnung(m.Stufe, m.Datum, m.NeueFrist)).ToList(), stufen, heute);
            var kunde = kunden.GetValueOrDefault(r.KundeId);
            ergebnis.Add(new Mahnzeile(r.Id, r.Nummer!, kunde?.Name ?? "?", kunde?.Email, r.Rechnungsdatum, r.Faellig, r.Betrag, offen,
                bisher.LastOrDefault(), naechste));
        }
        return ergebnis.OrderBy(z => z.Faellig).ThenBy(z => z.Nummer).ToList();
    }

    /// <summary>Zahl der Rechnungen, bei denen heute eine Mahnstufe fällig ist (Menü, Übersicht).</summary>
    public static async Task<int> AnzahlFaelligAsync(BuchhaltungDb db, DateOnly heute, IReadOnlyList<Mahnstufe> stufen, CancellationToken ct = default) =>
        (await UeberfaelligAsync(db, heute, stufen, ct)).Count(z => z.Naechste is { Faellig: true });

    /// <summary>Alle Mahnungen einer Rechnung (auch fehlgeschlagene), neueste zuerst.</summary>
    public async Task<List<Mahnung>> VerlaufAsync(int rechnungId, CancellationToken ct = default) =>
        await db.Mahnungen.AsNoTracking().Where(m => m.RechnungId == rechnungId).OrderByDescending(m => m.Id).ToListAsync(ct);

    /// <summary>Entwurf der nächsten Mahnung (oder einer gewählten Stufe) mit gefülltem Text.</summary>
    public async Task<Mahnentwurf> EntwurfAsync(int rechnungId, int? stufe = null, CancellationToken ct = default)
    {
        var heute = Ortszeit.Heute(zeit);
        var stufen = await einstellungen.MahnstufenAsync(ct);
        var z = (await UeberfaelligAsync(db, heute, stufen, ct)).SingleOrDefault(x => x.RechnungId == rechnungId)
                ?? throw new InvalidOperationException("Die Rechnung ist nicht überfällig oder schon bezahlt.");
        var nr = stufe ?? z.Naechste?.Stufe ?? stufen.Count;
        if (nr < 1 || nr > stufen.Count) throw new InvalidOperationException("Diese Mahnstufe gibt es nicht.");
        var s = stufen[nr - 1];
        var frist = heute.AddDays(s.FristTage);
        var firma = await einstellungen.FirmaAsync(ct);
        var (betreff, text) = Mahnwesen.Fuellen(s, new Mahndaten(z.Nummer, z.Rechnungsdatum, z.Faellig, z.Betrag, z.Offen, z.Kunde, firma.Name, frist, z.Bisher?.Datum));
        return new Mahnentwurf(nr, s.Name, frist, z.Email, betreff, text, z.Offen, $"{z.Nummer}.pdf");
    }

    /// <summary>
    /// Schickt die Mahnung per E-Mail mit der Originalrechnung (PDF aus der Belegablage) im Anhang. Ein fehlgeschlagener Versand steht trotzdem
    /// im Verlauf (zählt nicht als Stufe) und es kommt eine Ausnahme.
    /// </summary>
    public async Task<Mahnung> SendenAsync(int rechnungId, int stufe, DateOnly neueFrist, string an, string betreff, string text, string von,
        CancellationToken ct = default)
    {
        an = an.Trim();
        if (!Rechnungsmail.AdresseGueltig(an)) throw new InvalidOperationException("Bitte eine gültige E-Mail-Adresse eingeben (nur eine).");
        var m = await NeuAsync(rechnungId, stufe, neueFrist, betreff, text, von, ct);
        m.Weg = WegMail;
        m.An = an;
        var (pdf, dateiname) = await rechnungen.PdfAsync(rechnungId, ct);
        try
        {
            var ergebnis = await versand.SendenAsync(new MailNachricht(an, m.Betreff, m.Text, [new MailAnhang(dateiname, "application/pdf", pdf)]), ct);
            m.Ok = true;
            m.UmgeleitetAn = ergebnis.UmgeleitetAn;
        }
        catch (InvalidOperationException e)
        {
            m.Fehler = Kurz(e.Message, 1000);
        }
        await SpeichernAsync(m, rechnungId, von);
        if (!m.Ok) throw new InvalidOperationException(m.Fehler);
        return m;
    }

    /// <summary>Vermerkt eine Mahnung, die anders geschickt wurde (Brief, Telefon). Zählt als Stufe.</summary>
    public async Task<Mahnung> VermerkenAsync(int rechnungId, int stufe, DateOnly neueFrist, string betreff, string text, string von, CancellationToken ct = default)
    {
        var m = await NeuAsync(rechnungId, stufe, neueFrist, betreff, text, von, ct);
        m.Weg = WegVermerkt;
        m.Ok = true;
        await SpeichernAsync(m, rechnungId, von);
        return m;
    }

    private async Task<Mahnung> NeuAsync(int rechnungId, int stufe, DateOnly neueFrist, string betreff, string text, string von, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(betreff)) throw new InvalidOperationException("Bitte einen Betreff eingeben.");
        if (string.IsNullOrWhiteSpace(text)) throw new InvalidOperationException("Bitte einen Text eingeben.");
        var heute = Ortszeit.Heute(zeit);
        if (neueFrist < heute) throw new InvalidOperationException("Die neue Frist darf nicht in der Vergangenheit liegen.");
        var stufen = await einstellungen.MahnstufenAsync(ct);
        if (stufe < 1 || stufe > stufen.Count) throw new InvalidOperationException("Diese Mahnstufe gibt es nicht.");
        var z = (await UeberfaelligAsync(db, heute, stufen, ct)).SingleOrDefault(x => x.RechnungId == rechnungId)
                ?? throw new InvalidOperationException("Die Rechnung ist nicht überfällig oder schon bezahlt.");
        return new Mahnung
        {
            RechnungId = rechnungId, Stufe = stufe, StufeName = Kurz(stufen[stufe - 1].Name, 60), Datum = heute, NeueFrist = neueFrist, Offen = z.Offen,
            Betreff = Kurz(betreff.Trim(), 300), Text = Kurz(text.Trim(), 5000), Von = von,
        };
    }

    private async Task SpeichernAsync(Mahnung m, int rechnungId, string von)
    {
        m.ZeitUtc = zeit.GetUtcNow().UtcDateTime;
        db.Mahnungen.Add(m);
        var nummer = await db.Rechnungen.Where(r => r.Id == rechnungId).Select(r => r.Nummer).SingleAsync(CancellationToken.None);
        Protokoll.Schreiben(db, zeit, von, "Rechnung", rechnungId,
            m.Weg == WegVermerkt ? $"{m.StufeName} vermerkt" : m.Ok ? $"{m.StufeName} per E-Mail" : $"{m.StufeName} fehlgeschlagen",
            $"{nummer}: offen {m.Offen:0.00} €, neue Frist {m.NeueFrist:dd.MM.yyyy}"
            + (m.An is { } an ? $", an {an}" : "") + (m.UmgeleitetAn is { } u ? $" (Testbetrieb, umgeleitet an {u})" : "") + (m.Fehler is { } f ? $": {f}" : ""));
        await db.SaveChangesAsync(CancellationToken.None);
    }

    private static string Kurz(string s, int n) => s.Length <= n ? s : s[..n];
}
