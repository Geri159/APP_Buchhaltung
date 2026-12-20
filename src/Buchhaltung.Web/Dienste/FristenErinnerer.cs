using Buchhaltung.Data.Dienste;

namespace Buchhaltung.Web.Dienste;

/// <summary>
/// Erinnert stündlich geprüft per Mail an Fristen im Vorlauf (Einstellung auf der Seite „Fristen“) und warnt vor der Kleinunternehmergrenze
/// (<see cref="WarnDienst"/>, je Stufe einmal) und an fehlende Belege (<see cref="BelegeDienst"/>, höchstens im eingestellten Abstand). Je Frist nur einmal; ohne Adresse
/// oder ohne eingerichteten Mailversand passiert nichts. Testbetrieb (Umleiten) gilt wie bei allen Mails.
/// </summary>
public sealed class FristenErinnerer(IServiceScopeFactory bereiche, TimeProvider zeit, ILogger<FristenErinnerer> log) : BackgroundService
{
    private static readonly TimeSpan Takt = TimeSpan.FromHours(1);

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        try
        {
            // Nach dem Start warten, damit Migrationen und Anmeldung zuerst fertig sind.
            await Task.Delay(TimeSpan.FromMinutes(2), zeit, stop);
            using var takt = new PeriodicTimer(Takt, zeit);
            do
            {
                try
                {
                    await using var bereich = bereiche.CreateAsyncScope();
                    var fristen = bereich.ServiceProvider.GetRequiredService<FristenDienst>();
                    await fristen.DemnaechstAsync("System", stop); // legt das Jahr an, falls noch nicht geschehen
                    var n = await fristen.ErinnernAsync(bereich.ServiceProvider.GetRequiredService<IMailVersand>(), stop);
                    if (n > 0) log.LogInformation("Fristen: Erinnerung für {Anzahl} Fristen gesendet.", n);
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    log.LogWarning("Fristen: Erinnerung nicht gesendet: {Text}", e.Message);
                }
                try
                {
                    await using var bereich = bereiche.CreateAsyncScope();
                    var warn = bereich.ServiceProvider.GetRequiredService<WarnDienst>();
                    if (await warn.KleinunternehmerWarnenAsync(bereich.ServiceProvider.GetRequiredService<IMailVersand>(), stop) is { } stufe)
                        log.LogInformation("Kleinunternehmergrenze: Warnung „{Stufe}“ gesendet.", stufe);
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    log.LogWarning("Kleinunternehmergrenze: Warnung nicht gesendet: {Text}", e.Message);
                }
                try
                {
                    await using var bereich = bereiche.CreateAsyncScope();
                    var belege = bereich.ServiceProvider.GetRequiredService<BelegeDienst>();
                    var n = await belege.ErinnernAsync(bereich.ServiceProvider.GetRequiredService<IMailVersand>(), stop);
                    if (n > 0) log.LogInformation("Belege: Erinnerung für {Anzahl} fehlende Belege gesendet.", n);
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    log.LogWarning("Belege: Erinnerung nicht gesendet: {Text}", e.Message);
                }
            }
            while (await takt.WaitForNextTickAsync(stop));
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
    }
}
