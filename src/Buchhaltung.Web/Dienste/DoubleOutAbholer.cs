using Buchhaltung.Data.Dienste;
using Buchhaltung.Engine.Import;

namespace Buchhaltung.Web.Dienste;

/// <summary>Bericht eines Abholens für die Oberfläche.</summary>
public sealed record Abholbericht(bool Ok, string Text);

/// <summary>
/// Holt Rechnungen und Zahlungen aus DoubleOut: im Takt der Einstellung (stündlich/täglich) im Hintergrund oder von Hand („Jetzt abholen“).
/// Bei „Gleicher Server“ meldet er vorher Zahlungen aus dem Bankabgleich an DoubleOut. Nie zwei Läufe gleichzeitig.
/// </summary>
public sealed class DoubleOutAbholer(IServiceScopeFactory bereiche, DoubleOutAnbindung anbindung, TimeProvider zeit, ILogger<DoubleOutAbholer> log)
    : BackgroundService
{
    public const string Automatisch = "DoubleOut (automatisch)";
    private readonly SemaphoreSlim _lauf = new(1, 1);
    private readonly SemaphoreSlim _signal = new(0, 1);

    /// <summary>Weckt den Hintergrund (z. B. nach einer Bankzuordnung), damit eine Zahlung bald an DoubleOut geht. Wirkt nur bei „Gleicher Server“.</summary>
    public void Anstossen()
    {
        if (_signal.CurrentCount == 0) _signal.Release();
    }

    public async Task<Abholbericht> JetztAsync(string von, CancellationToken ct = default)
    {
        await _lauf.WaitAsync(ct);
        try
        {
            return await AbholenAsync(von, ct);
        }
        finally
        {
            _lauf.Release();
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        // Nach dem Start kurz warten, damit Migrationen und Anmeldung zuerst fertig sind.
        try { await Task.Delay(TimeSpan.FromMinutes(1), zeit, stop); } catch (OperationCanceledException) { return; }
        while (!stop.IsCancellationRequested)
        {
            var angestossen = false;
            try
            {
                angestossen = await _signal.WaitAsync(TimeSpan.FromMinutes(5), stop);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            try
            {
                await using var bereich = bereiche.CreateAsyncScope();
                var verbindung = await bereich.ServiceProvider.GetRequiredService<EinstellungDienst>().DoubleOutAsync(stop);
                var faellig = verbindung.Art != Data.Dienste.DoubleOutArt.Keine && (angestossen && verbindung.Art == Data.Dienste.DoubleOutArt.GleicherServer
                    || await TaktFaelligAsync(bereich.ServiceProvider.GetRequiredService<DoubleOutAbgleichDienst>(), verbindung.Takt, stop));
                if (!faellig || !await _lauf.WaitAsync(0, stop)) continue;
                try
                {
                    var bericht = await AbholenAsync(Automatisch, stop);
                    if (!bericht.Ok) log.LogWarning("DoubleOut abholen: {Text}", bericht.Text);
                }
                finally
                {
                    _lauf.Release();
                }
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested)
            {
                return;
            }
            catch (Exception e)
            {
                log.LogError(e, "DoubleOut abholen im Hintergrund fehlgeschlagen.");
            }
        }
    }

    private async Task<bool> TaktFaelligAsync(DoubleOutAbgleichDienst abgleich, Data.Dienste.DoubleOutTakt takt, CancellationToken ct)
    {
        var abstand = takt switch
        {
            Data.Dienste.DoubleOutTakt.Stuendlich => TimeSpan.FromHours(1),
            Data.Dienste.DoubleOutTakt.Taeglich => TimeSpan.FromDays(1),
            _ => (TimeSpan?)null,
        };
        if (abstand is null) return false;
        var letzter = await abgleich.LetzterLaufAsync(ct);
        return letzter is null || zeit.GetUtcNow().UtcDateTime - letzter.ZeitUtc >= abstand.Value - TimeSpan.FromMinutes(2);
    }

    private async Task<Abholbericht> AbholenAsync(string von, CancellationToken ct)
    {
        await using var bereich = bereiche.CreateAsyncScope();
        var einstellungen = bereich.ServiceProvider.GetRequiredService<EinstellungDienst>();
        var abgleich = bereich.ServiceProvider.GetRequiredService<DoubleOutAbgleichDienst>();
        var verbindung = await einstellungen.DoubleOutAsync(ct);
        if (verbindung.Art == Data.Dienste.DoubleOutArt.Keine || string.IsNullOrWhiteSpace(verbindung.Adresse))
            return new(false, "Keine Verbindung zu DoubleOut eingestellt.");
        if (DoubleOutAnbindung.AdresseFehler(verbindung.Art, verbindung.Adresse) is { } adressfehler) return new(false, adressfehler);
        var schluessel = anbindung.Entschluesseln(await einstellungen.LesenAsync(EinstellungDienst.DoubleOutSchluessel, ct));
        if (string.IsNullOrWhiteSpace(schluessel)) return new(false, "Kein Schlüssel für DoubleOut gespeichert (oder nach einer Wiederherstellung nicht mehr lesbar). Bitte neu eingeben.");
        var adresse = verbindung.Adresse;

        try
        {
            // 1. Gleicher Server: Zahlungen aus dem Bankabgleich zurückmelden (idempotent über die Referenz).
            var gemeldet = 0;
            var abgelehnt = new List<string>();
            if (verbindung.Art == Data.Dienste.DoubleOutArt.GleicherServer)
            {
                foreach (var z in await abgleich.ZurueckzumeldenAsync(ct))
                {
                    var (antwort, grund) = await anbindung.ZahlungMeldenAsync(adresse, schluessel, z.Nummer,
                        new SsZahlungMelden(z.Datum, z.Betrag, z.Quelle, "aus dem Bankabgleich der Buchhaltung"), ct);
                    await abgleich.RueckmeldungVermerkenAsync(z.Id, antwort, grund, von, ct);
                    if (grund is null) gemeldet++;
                    else abgelehnt.Add($"{z.Nummer}: {grund}");
                }
            }

            // 2. Rechnungen und Zahlungen abholen.
            var liste = await anbindung.RechnungenAsync(adresse, schluessel, await abgleich.SeitAsync(ct), ct);
            var ergebnis = await abgleich.UebernehmenAsync(liste, von, ct);

            // 2b. Vertragskunden, auch ohne Rechnung (ältere DoubleOut-Versionen kennen den Aufruf nicht: dann nur die Kunden der Rechnungen).
            var kundenliste = await anbindung.KundenAsync(adresse, schluessel, ct);
            var (kundenNeu, kundenErgaenzt) = kundenliste is null ? (0, 0) : await abgleich.KundenUebernehmenAsync(kundenliste.Kunden, von, ct);

            // 3. Belege neuer Rechnungen ablegen.
            var belege = 0;
            var belegfehler = new List<string>();
            foreach (var nummer in ergebnis.BelegeFehlen)
            {
                try
                {
                    var einzeln = await anbindung.RechnungAsync(adresse, schluessel, nummer, ct);
                    if (string.IsNullOrEmpty(einzeln.InhaltRoh))
                    {
                        belegfehler.Add($"{nummer}: DoubleOut liefert keinen eingefrorenen Inhalt.");
                        continue;
                    }
                    var html = await anbindung.BelegAsync(adresse, schluessel, nummer, ct);
                    if (await abgleich.BelegAblegenAsync(nummer, einzeln.InhaltRoh, html, von, ct) is { } fehler) belegfehler.Add(fehler);
                    else belege++;
                }
                catch (DoubleOutFehler f)
                {
                    belegfehler.Add($"{nummer}: Beleg nicht abgeholt ({f.Message})");
                }
            }

            await abgleich.MeldungenErgaenzenAsync(ergebnis.Lauf.Id, abgelehnt.Concat(belegfehler).ToList(), ct);
            var l = ergebnis.Lauf;
            var teile = new List<string> { $"{l.Gelesen} {(l.Gelesen == 1 ? "Rechnung" : "Rechnungen")} geprüft, {l.Neu} neu, {l.ZahlungErgaenzt} mit neuer Zahlung" };
            if (kundenNeu > 0) teile.Add($"{kundenNeu} {(kundenNeu == 1 ? "Kunde" : "Kunden")} neu");
            if (kundenErgaenzt > 0) teile.Add($"{kundenErgaenzt} {(kundenErgaenzt == 1 ? "Kunde" : "Kunden")} ergänzt");
            if (belege > 0) teile.Add($"{belege} {(belege == 1 ? "Beleg" : "Belege")} abgelegt");
            if (gemeldet > 0) teile.Add($"{gemeldet} {(gemeldet == 1 ? "Zahlung" : "Zahlungen")} an DoubleOut gemeldet");
            var hinweise = abgelehnt.Concat(belegfehler).ToList();
            if (l.Meldungen is { } m) hinweise.InsertRange(0, m.Split('\n'));
            return new(true, string.Join(", ", teile) + "." + (hinweise.Count > 0 ? " Hinweise: " + string.Join(" · ", hinweise.Take(5)) + (hinweise.Count > 5 ? $" (+{hinweise.Count - 5})" : "") : ""));
        }
        catch (DoubleOutFehler f)
        {
            await abgleich.FehlerVermerkenAsync(f.Message, von, ct);
            return new(false, f.Message);
        }
    }
}
