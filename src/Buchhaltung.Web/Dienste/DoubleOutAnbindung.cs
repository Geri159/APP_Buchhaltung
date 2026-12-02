using Buchhaltung.Data.Dienste;
using System.Net.Http.Json;
using Buchhaltung.Engine.Import;
using Microsoft.AspNetCore.DataProtection;

namespace Buchhaltung.Web.Dienste;

/// <summary>
/// Schlüssel der DoubleOut-Verbindung verschlüsselt speichern (ASP.NET Data Protection, Schlüsselbund im Heimverzeichnis) und
/// die Verbindung prüfen. Aufrufe der Schnittstelle nach docs/schnittstelle-doubleout.md.
/// </summary>
public sealed class DoubleOutAnbindung(IDataProtectionProvider schutz, IHttpClientFactory http)
{
    public const string StandardLokal = "http://127.0.0.1:5100";
    private readonly IDataProtector _schutz = schutz.CreateProtector("Buchhaltung.DoubleOut.Schluessel");

    public string Verschluesseln(string schluessel) => _schutz.Protect(schluessel);

    public string? Entschluesseln(string? verschluesselt)
    {
        if (string.IsNullOrEmpty(verschluesselt)) return null;
        try { return _schutz.Unprotect(verschluesselt); }
        catch (System.Security.Cryptography.CryptographicException) { return null; }
    }

    /// <summary>Prüft die Adresse: anderer Server nur über HTTPS, gleicher Server nur 127.0.0.1/localhost, internes VM-Netz nur private IPv4.</summary>
    public static string? AdresseFehler(DoubleOutArt art, string? adresse)
    {
        if (art == DoubleOutArt.Keine) return null;
        if (!Uri.TryCreate(adresse?.Trim(), UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https") || !string.IsNullOrEmpty(u.UserInfo))
            return "Die Adresse muss mit http:// oder https:// beginnen, z. B. https://service.double-out.at.";
        if (art == DoubleOutArt.Https && u.Scheme != "https") return "Zu einem anderen Server nur über HTTPS verbinden.";
        if (art == DoubleOutArt.GleicherServer && !u.IsLoopback) return "„Gleicher Server“ heißt 127.0.0.1 oder localhost.";
        if (art == DoubleOutArt.InternesNetz && !Privat(u)) return "Im internen Netz nur eine private Adresse (10.…, 172.16–31.…, 192.168.…), z. B. http://192.168.100.10:5100.";
        return null;
    }

    private static bool Privat(Uri u)
    {
        if (!System.Net.IPAddress.TryParse(u.Host, out var ip) || ip.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork) return false;
        var b = ip.GetAddressBytes();
        return b[0] == 10 || (b[0] == 172 && b[1] is >= 16 and <= 31) || (b[0] == 192 && b[1] == 168);
    }

    /// <summary>
    /// Prüft Weg und Schlüssel über <c>/api/buchhaltung/ping</c>. Antwortet die Schnittstelle nicht, sagt <c>/gesund</c> (ohne Schlüssel), ob
    /// DoubleOut wenigstens läuft.
    /// </summary>
    public async Task<(bool Ok, string Text)> TestenAsync(string adresse, string? schluessel, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(schluessel)) return (false, "Kein Schlüssel gespeichert. Erst den Schlüssel eingeben und speichern.");
        try
        {
            var ping = await LesenAsync<SsPing>(adresse, schluessel, "api/buchhaltung/ping", ct);
            return (true, $"Verbindung und Schlüssel in Ordnung{(ping.Version is { } v ? $" (DoubleOut {v})" : "")}.");
        }
        catch (DoubleOutFehler f) when (f.Status == 404)
        {
            using var client = http.CreateClient("DoubleOut");
            try
            {
                using var antwort = await client.GetAsync(Adresse(adresse, "gesund"), ct);
                if (antwort.IsSuccessStatusCode)
                    return (false, "DoubleOut läuft, aber die Schnittstelle für die Buchhaltung antwortet nicht: in DoubleOut noch nicht eingebaut, "
                        + "Buchhaltung__Schluessel fehlt, oder dieser Weg ist nicht erlaubt (Buchhaltung__Zugriff).");
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { }
            return (false, f.Message);
        }
        catch (DoubleOutFehler f)
        {
            return (false, f.Message);
        }
    }

    /// <summary>Rechnungen seit dem Zeitpunkt (alle Seiten).</summary>
    public async Task<SsListe> RechnungenAsync(string adresse, string schluessel, DateTime? seit, CancellationToken ct = default)
    {
        var alle = new List<SsRechnung>();
        DateTime? stand = null;
        var ab = seit;
        for (var seite = 0; seite < 100; seite++)
        {
            var pfad = "api/buchhaltung/rechnungen" + (ab is { } s ? "?seit=" + Uri.EscapeDataString(s.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ")) : "");
            var liste = await LesenAsync<SsListe>(adresse, schluessel, pfad, ct);
            stand ??= liste.Stand;
            alle.AddRange(liste.Rechnungen);
            if (!liste.Weitere || liste.Rechnungen.Count == 0) break;
            var letzte = liste.Rechnungen[^1].GeaendertAm;
            if (letzte is null || letzte == ab) break;
            ab = letzte;
        }
        return new SsListe(stand ?? DateTime.UtcNow, alle);
    }

    /// <summary>Alle Vertragskunden; null, wenn DoubleOut den Aufruf noch nicht kennt (ältere Version).</summary>
    public async Task<SsKundenliste?> KundenAsync(string adresse, string schluessel, CancellationToken ct = default)
    {
        try
        {
            return await LesenAsync<SsKundenliste>(adresse, schluessel, "api/buchhaltung/kunden", ct);
        }
        catch (DoubleOutFehler f) when (f.Status == 404)
        {
            return null;
        }
    }

    public Task<SsEinzeln> RechnungAsync(string adresse, string schluessel, string nummer, CancellationToken ct = default) =>
        LesenAsync<SsEinzeln>(adresse, schluessel, "api/buchhaltung/rechnungen/" + Uri.EscapeDataString(nummer), ct);

    public async Task<byte[]> BelegAsync(string adresse, string schluessel, string nummer, CancellationToken ct = default)
    {
        using var antwort = await SendenAsync(adresse, schluessel, HttpMethod.Get, "api/buchhaltung/rechnungen/" + Uri.EscapeDataString(nummer) + "/beleg", null, ct);
        return await antwort.Content.ReadAsByteArrayAsync(ct);
    }

    /// <summary>Meldet eine Zahlung (nur gleicher Server). Abgelehnt (409/422): Ablehnungstext statt Antwort; andere Fehler werfen.</summary>
    public async Task<(SsRechnung? Antwort, string? Abgelehnt)> ZahlungMeldenAsync(string adresse, string schluessel, string nummer, SsZahlungMelden zahlung,
        CancellationToken ct = default)
    {
        try
        {
            using var antwort = await SendenAsync(adresse, schluessel, HttpMethod.Post, "api/buchhaltung/rechnungen/" + Uri.EscapeDataString(nummer) + "/zahlungen",
                JsonContent.Create(zahlung, options: DoubleOutSchnittstelle.Json), ct);
            return (await antwort.Content.ReadFromJsonAsync<SsRechnung>(DoubleOutSchnittstelle.Json, ct), null);
        }
        catch (DoubleOutFehler f) when (f.Status is 409 or 422)
        {
            return (null, f.Message);
        }
    }

    private async Task<T> LesenAsync<T>(string adresse, string schluessel, string pfad, CancellationToken ct)
    {
        using var antwort = await SendenAsync(adresse, schluessel, HttpMethod.Get, pfad, null, ct);
        try
        {
            return await antwort.Content.ReadFromJsonAsync<T>(DoubleOutSchnittstelle.Json, ct) ?? throw new DoubleOutFehler(0, "DoubleOut hat eine leere Antwort geschickt.");
        }
        catch (System.Text.Json.JsonException e)
        {
            throw new DoubleOutFehler(0, "Antwort von DoubleOut nicht lesbar: " + e.Message);
        }
    }

    private async Task<HttpResponseMessage> SendenAsync(string adresse, string schluessel, HttpMethod methode, string pfad, HttpContent? inhalt, CancellationToken ct)
    {
        var client = http.CreateClient("DoubleOut");
        using var anfrage = new HttpRequestMessage(methode, Adresse(adresse, pfad)) { Content = inhalt };
        anfrage.Headers.Add(DoubleOutSchnittstelle.Header, schluessel);
        HttpResponseMessage antwort;
        try
        {
            antwort = await client.SendAsync(anfrage, ct);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            throw new DoubleOutFehler(0, "Keine Verbindung zu DoubleOut: " + e.Message);
        }
        if (antwort.IsSuccessStatusCode) return antwort;
        var status = (int)antwort.StatusCode;
        string? text = null;
        try { text = (await antwort.Content.ReadFromJsonAsync<Fehlerantwort>(DoubleOutSchnittstelle.Json, ct))?.Fehler; }
        catch (Exception e) when (e is System.Text.Json.JsonException or NotSupportedException or InvalidOperationException) { }
        antwort.Dispose();
        throw new DoubleOutFehler(status, status switch
        {
            401 => "DoubleOut lehnt den Schlüssel ab. Er muss gleich sein wie Buchhaltung__Schluessel in DoubleOut.",
            404 => text ?? "Nicht gefunden: Schnittstelle in DoubleOut aus, falsche Instanz oder dieser Weg ist nicht erlaubt (Buchhaltung__Zugriff).",
            429 => "Zu viele falsche Schlüssel: DoubleOut sperrt diese Adresse für 15 Minuten.",
            503 => "DoubleOut erreicht seine Datenbank nicht.",
            _ => $"DoubleOut antwortet mit Fehler {status}{(text is null ? "" : ": " + text)}.",
        });
    }

    private static Uri Adresse(string basis, string pfad) => new(new Uri(basis.Trim().TrimEnd('/') + "/"), pfad);

    private sealed record Fehlerantwort(string? Fehler);
}

/// <summary>Fehler beim Aufruf der DoubleOut-Schnittstelle, mit verständlichem Text. Status 0 = keine Verbindung bzw. unlesbare Antwort.</summary>
public sealed class DoubleOutFehler(int status, string text) : Exception(text)
{
    public int Status { get; } = status;
}
