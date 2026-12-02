using Buchhaltung.Data.Dienste;
using Microsoft.AspNetCore.DataProtection;

namespace Buchhaltung.Web.Dienste;

/// <summary>
/// Schlüssel der DoubleOut-Verbindung verschlüsselt speichern (ASP.NET Data Protection, Schlüsselbund im Heimverzeichnis) und
/// die Verbindung prüfen. Das Abholen selbst folgt, sobald DoubleOut die Schnittstelle dafür hat; bis dahin CSV-Import.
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

    /// <summary>Ruft <c>/gesund</c> der Service-Instanz auf (ohne Schlüssel, liefert keine Daten).</summary>
    public async Task<(bool Ok, string Text)> TestenAsync(string adresse, CancellationToken ct = default)
    {
        try
        {
            using var client = http.CreateClient("DoubleOut");
            using var antwort = await client.GetAsync(new Uri(new Uri(adresse.TrimEnd('/') + "/"), "gesund"), ct);
            return antwort.IsSuccessStatusCode
                ? (true, "DoubleOut antwortet.")
                : (false, $"DoubleOut antwortet mit Fehler {(int)antwort.StatusCode}.");
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or UriFormatException)
        {
            return (false, "Keine Verbindung: " + e.Message);
        }
    }
}
