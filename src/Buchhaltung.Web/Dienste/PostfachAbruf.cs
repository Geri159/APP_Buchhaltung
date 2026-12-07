using Buchhaltung.Data.Dienste;
using MailKit;
using MailKit.Net.Imap;
using MailKit.Search;
using MailKit.Security;
using MimeKit;

namespace Buchhaltung.Web.Dienste;

/// <summary>
/// Postfach der Buchhaltung (z. B. buchhaltung@double-out.at), wie der Posteingang in DoubleOut: holt alle 5 Minuten per IMAP die Mails der
/// letzten 30 Tage, die noch nicht eingelesen sind, und gibt sie an <see cref="PostfachDienst.EinlesenAsync"/>. Das Postfach wird nur gelesen
/// (nichts gelöscht, verschoben oder als gelesen markiert). Läuft nur, wenn in den Einstellungen „Postfach abrufen“ an ist.
/// </summary>
public sealed class PostfachAbruf(IServiceScopeFactory bereiche, MailZugang zugang, TimeProvider zeit, ILogger<PostfachAbruf> log)
    : BackgroundService, IPostfachStand
{
    public static readonly TimeSpan Takt = TimeSpan.FromMinutes(5);
    private const int Tage = 30;
    private readonly SemaphoreSlim _sperre = new(1, 1);

    public DateTime? ZuletztUtc { get; private set; }
    public string? LetzterFehler { get; private set; }

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        try
        {
            // Nach dem Start kurz warten, damit Migrationen und Anmeldung zuerst fertig sind.
            await Task.Delay(TimeSpan.FromMinutes(1), zeit, stop);
            using var takt = new PeriodicTimer(Takt, zeit);
            do
            {
                try
                {
                    await using var bereich = bereiche.CreateAsyncScope();
                    var w = await zugang.LesenAsync(bereich.ServiceProvider.GetRequiredService<EinstellungDienst>(), stop);
                    if (w.AbrufBereit) await AbrufenAsync(stop);
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    log.LogError(e, "Postfach: Abruf im Hintergrund fehlgeschlagen.");
                }
            }
            while (await takt.WaitForNextTickAsync(stop));
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
    }

    /// <summary>Jetzt abrufen (Knopf). Rückgabe: Anzahl neu eingelesener Mails; Fehler stehen in <see cref="LetzterFehler"/>.</summary>
    public async Task<int> AbrufenAsync(CancellationToken ct = default)
    {
        if (!await _sperre.WaitAsync(0, ct)) return 0;
        var neu = 0;
        try
        {
            await using var bereich = bereiche.CreateAsyncScope();
            var einstellungen = bereich.ServiceProvider.GetRequiredService<EinstellungDienst>();
            var postfach = bereich.ServiceProvider.GetRequiredService<PostfachDienst>();
            var w = await zugang.LesenAsync(einstellungen, ct);
            if (!w.AbrufBereit) throw new InvalidOperationException("Postfach-Abruf ist nicht eingerichtet (IMAP-Server, Benutzer, Passwort, „Postfach abrufen“).");
            // Nur das Postfach selbst; weitergeleitete Rechnungen von der Firmenadresse sollen ankommen (Geri 07.12.).
            var eigene = new[] { w.Benutzer, w.Absender }.Where(a => !string.IsNullOrWhiteSpace(a))
                .Select(a => a!.Trim().ToLowerInvariant()).Distinct().ToList();
            using var imap = new ImapClient { Timeout = 60_000 };
            await imap.ConnectAsync(w.ImapHost!, w.ImapPort, w.ImapPort == 993 ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTls, ct);
            await imap.AuthenticateAsync(w.Benutzer!, w.Passwort!, ct);
            var ordner = w.ImapOrdner is { } name ? await imap.GetFolderAsync(name, ct) : imap.Inbox;
            await ordner.OpenAsync(FolderAccess.ReadOnly, ct);
            var uids = await ordner.SearchAsync(SearchQuery.DeliveredAfter(zeit.GetUtcNow().UtcDateTime.Date.AddDays(-Tage)), ct);
            if (uids.Count > 0)
            {
                var kurz = await ordner.FetchAsync(uids, MessageSummaryItems.Envelope | MessageSummaryItems.UniqueId | MessageSummaryItems.InternalDate, ct);
                var ids = kurz.ToDictionary(s => s.UniqueId, s => Kennung(s.Envelope?.MessageId, s.Envelope?.From?.ToString(), s.InternalDate, s.Envelope?.Subject));
                var bekannt = await postfach.BekannteAsync([.. ids.Values], eigene, ct);
                foreach (var s in kurz.Where(s => !bekannt.Contains(ids[s.UniqueId])).OrderBy(s => s.InternalDate))
                {
                    var nachricht = await ordner.GetMessageAsync(s.UniqueId, ct);
                    if (await postfach.EinlesenAsync(Umwandeln(nachricht, ids[s.UniqueId], s.InternalDate), eigene, ct)) neu++;
                }
            }
            await imap.DisconnectAsync(true, ct);
            LetzterFehler = null;
            if (neu > 0) log.LogInformation("Postfach: {Anzahl} neue Mails eingelesen", neu);
        }
        catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            LetzterFehler = e.Message;
            log.LogWarning(e, "Postfach: Abruf fehlgeschlagen");
        }
        finally
        {
            ZuletztUtc = zeit.GetUtcNow().UtcDateTime;
            _sperre.Release();
        }
        return neu;
    }

    public async Task<Postfachlage> LageAsync(CancellationToken ct = default)
    {
        await using var bereich = bereiche.CreateAsyncScope();
        var w = await zugang.LesenAsync(bereich.ServiceProvider.GetRequiredService<EinstellungDienst>(), ct);
        return new Postfachlage(w.AbrufBereit, w.Benutzer, ZuletztUtc, w.AbrufBereit ? LetzterFehler : null);
    }

    /// <summary>Message-ID, sonst ein Ersatz aus Absender, Zeit und Betreff (gleiche Mail → gleiche Kennung).</summary>
    public static string Kennung(string? messageId, string? von, DateTimeOffset? zeitpunkt, string? betreff)
    {
        if (!string.IsNullOrWhiteSpace(messageId)) return messageId.Trim('<', '>', ' ');
        var roh = $"{von}|{zeitpunkt?.ToUnixTimeSeconds()}|{betreff}";
        return "ohne-id:" + Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(roh)))[..32];
    }

    public static EingangsMail Umwandeln(MimeMessage m, string kennung, DateTimeOffset? eingang)
    {
        var von = m.From.Mailboxes.FirstOrDefault();
        var text = m.TextBody ?? HtmlZuText(m.HtmlBody) ?? "";
        List<MailAnhang> anhaenge = [];
        foreach (var a in m.Attachments.OfType<MimePart>())
        {
            using var ms = new MemoryStream();
            a.Content?.DecodeTo(ms);
            anhaenge.Add(new MailAnhang(a.FileName ?? "anhang", a.ContentType.MimeType, ms.ToArray()));
        }
        return new EingangsMail(kennung, (eingang ?? m.Date).UtcDateTime, von?.Address ?? m.From.ToString(), von?.Name, m.Subject ?? "", text, anhaenge);
    }

    private static string? HtmlZuText(string? html)
    {
        if (string.IsNullOrWhiteSpace(html)) return null;
        var t = System.Text.RegularExpressions.Regex.Replace(html, @"<(br|/p|/div)[^>]*>", "\n", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        t = System.Text.RegularExpressions.Regex.Replace(t, @"<(style|script)[^>]*>.*?</\1>", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Singleline);
        t = System.Text.RegularExpressions.Regex.Replace(t, "<[^>]+>", "");
        return System.Net.WebUtility.HtmlDecode(t);
    }
}
