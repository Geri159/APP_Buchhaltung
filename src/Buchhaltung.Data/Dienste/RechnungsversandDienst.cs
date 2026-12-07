using Buchhaltung.Data.Entities;
using Buchhaltung.Engine.Post;
using Buchhaltung.Engine.Rechnungen;
using Microsoft.EntityFrameworkCore;

namespace Buchhaltung.Data.Dienste;

/// <summary>Datei im Anhang einer Mail.</summary>
public sealed record MailAnhang(string Dateiname, string Typ, byte[] Daten);

/// <summary>Eine zu sendende Mail (nur Text, Anhänge optional).</summary>
public sealed record MailNachricht(string An, string Betreff, string Text, IReadOnlyList<MailAnhang> Anhaenge);

/// <summary>Wohin die Mail tatsächlich ging: <see cref="UmgeleitetAn"/> im Testbetrieb, sonst null.</summary>
public sealed record Versandergebnis(string? UmgeleitetAn);

/// <summary>Versand über SMTP (in der Web-App mit MailKit). Wirft <see cref="InvalidOperationException"/> mit lesbarem Text, wenn es nicht geht.</summary>
public interface IMailVersand
{
    Task<Versandergebnis> SendenAsync(MailNachricht nachricht, CancellationToken ct = default);
}

/// <summary>Vorschlag für das Fenster „Per E-Mail senden“.</summary>
public sealed record Versandvorschlag(string? An, string Betreff, string Text, string Dateiname);

/// <summary>
/// Ausgestellte Rechnungen per E-Mail an den Kunden senden, mit dem PDF aus der Belegablage (Prüfsumme wird vorher kontrolliert). Jeder
/// Versuch steht in <see cref="BuchhaltungDb.Rechnungsversand"/> und im Protokoll, auch ein fehlgeschlagener.
/// </summary>
public sealed class RechnungsversandDienst(BuchhaltungDb db, TimeProvider zeit, RechnungDienst rechnungen, EinstellungDienst einstellungen, IMailVersand versand)
{
    public async Task<Versandvorschlag> VorschlagAsync(int rechnungId, CancellationToken ct = default)
    {
        var (r, inhalt) = await AusgestelltAsync(rechnungId, ct);
        var kunde = await db.Kunden.AsNoTracking().SingleAsync(k => k.Id == r.KundeId, ct);
        var firma = await einstellungen.FirmaAsync(ct);
        var text = Rechnungsmail.Fuellen(await einstellungen.MailvorlageAsync(ct), inhalt, firma.Name);
        return new(kunde.Email, text.Betreff, text.Text, $"{r.Nummer}.pdf");
    }

    public async Task<List<Rechnungsversand>> VerlaufAsync(int rechnungId, CancellationToken ct = default) =>
        await db.Rechnungsversand.AsNoTracking().Where(v => v.RechnungId == rechnungId).OrderByDescending(v => v.Id).ToListAsync(ct);

    /// <summary>Sendet die Rechnung. Liefert den Eintrag; schlägt der Versand fehl, steht er trotzdem drin und es kommt eine Ausnahme.</summary>
    public async Task<Rechnungsversand> SendenAsync(int rechnungId, string an, string betreff, string text, string von, CancellationToken ct = default)
    {
        an = an.Trim();
        if (!Rechnungsmail.AdresseGueltig(an)) throw new InvalidOperationException("Bitte eine gültige E-Mail-Adresse eingeben (nur eine).");
        if (string.IsNullOrWhiteSpace(betreff)) throw new InvalidOperationException("Bitte einen Betreff eingeben.");
        if (string.IsNullOrWhiteSpace(text)) throw new InvalidOperationException("Bitte einen Text eingeben.");
        var (r, _) = await AusgestelltAsync(rechnungId, ct);
        var (pdf, dateiname) = await rechnungen.PdfAsync(rechnungId, ct);
        var eintrag = new Rechnungsversand
        {
            RechnungId = r.Id, An = an, Betreff = Kurz(betreff.Trim(), 300), Text = Kurz(text.Trim(), 5000), PdfPruefsumme = Belegablage.Pruefsumme(pdf), Von = von,
        };
        try
        {
            var ergebnis = await versand.SendenAsync(new MailNachricht(an, eintrag.Betreff, eintrag.Text, [new MailAnhang(dateiname, "application/pdf", pdf)]), ct);
            eintrag.Ok = true;
            eintrag.UmgeleitetAn = ergebnis.UmgeleitetAn;
        }
        catch (InvalidOperationException e)
        {
            eintrag.Fehler = Kurz(e.Message, 1000);
        }
        eintrag.ZeitUtc = zeit.GetUtcNow().UtcDateTime;
        db.Rechnungsversand.Add(eintrag);
        Protokoll.Schreiben(db, zeit, von, "Rechnung", r.Id, eintrag.Ok ? "per E-Mail gesendet" : "E-Mail fehlgeschlagen",
            $"{r.Nummer} an {an}{(eintrag.UmgeleitetAn is { } u ? $" (Testbetrieb, umgeleitet an {u})" : "")}{(eintrag.Fehler is { } f ? $": {f}" : "")}");
        await db.SaveChangesAsync(CancellationToken.None);
        if (!eintrag.Ok) throw new InvalidOperationException(eintrag.Fehler);
        return eintrag;
    }

    private async Task<(Rechnung, Rechnungsinhalt)> AusgestelltAsync(int id, CancellationToken ct)
    {
        var r = await db.Rechnungen.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new InvalidOperationException("Die Rechnung gibt es nicht.");
        if (r.Stand != Rechnungsstand.Ausgestellt || r.Nummer is null) throw new InvalidOperationException("Nur eine ausgestellte Rechnung kann gesendet werden.");
        return (r, RechnungDienst.Lesen(r));
    }

    private static string Kurz(string s, int n) => s.Length <= n ? s : s[..n];
}
