using Buchhaltung.Data.Dienste;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace Buchhaltung.Web.Dienste;

/// <summary>
/// Versand über SMTP mit MailKit, wie in DoubleOut (Port 465 = SSL/TLS von Anfang an, sonst STARTTLS). Schutz vor Versand an echte Adressen
/// aus Testdaten: Mit „Umleiten an“ gehen alle Mails dorthin (der Betreff nennt den eigentlichen Empfänger), sonst nur mit „An echte Empfänger
/// senden“ und nie aus einer Test-Datenbank.
/// </summary>
public sealed class MailVersand(EinstellungDienst einstellungen, MailZugang zugang, ILogger<MailVersand> log) : IMailVersand
{
    public async Task<Versandergebnis> SendenAsync(MailNachricht n, CancellationToken ct = default)
    {
        var w = await zugang.LesenAsync(einstellungen, ct);
        if (!w.Bereit) throw new InvalidOperationException(w.Hinweis ?? "E-Mail-Versand ist nicht bereit.");
        var ziel = w.Umleiten ?? n.An;
        var mail = new MimeMessage { Subject = w.Umleiten is null ? n.Betreff : $"[Test, eigentlich an {n.An}] {n.Betreff}" };
        mail.From.Add(new MailboxAddress(w.AbsenderName ?? w.Absender, w.Absender!));
        mail.To.Add(MailboxAddress.Parse(ziel));
        var inhalt = new BodyBuilder { TextBody = n.Text };
        foreach (var a in n.Anhaenge) inhalt.Attachments.Add(a.Dateiname, a.Daten, ContentType.Parse(a.Typ));
        mail.Body = inhalt.ToMessageBody();
        using var smtp = new SmtpClient { Timeout = 60_000 };
        try
        {
            await smtp.ConnectAsync(w.SmtpHost!, w.SmtpPort, w.SmtpPort == 465 ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTls, ct);
            if (w.Benutzer is { } benutzer) await smtp.AuthenticateAsync(benutzer, w.Passwort ?? "", ct);
            await smtp.SendAsync(mail, ct);
            await smtp.DisconnectAsync(true, ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            log.LogWarning(e, "E-Mail an {Ziel} nicht gesendet", ziel);
            throw new InvalidOperationException($"E-Mail an {ziel} nicht gesendet: {e.Message}");
        }
        log.LogInformation("E-Mail gesendet an {Ziel}{Umleitung}: {Betreff}", ziel, w.Umleiten is null ? "" : $" (umgeleitet, eigentlich an {n.An})", n.Betreff);
        return new Versandergebnis(w.Umleiten);
    }
}
