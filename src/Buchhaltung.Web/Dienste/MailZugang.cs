using Buchhaltung.Data.Dienste;
using Microsoft.AspNetCore.DataProtection;

namespace Buchhaltung.Web.Dienste;

/// <summary>Was für Versand und Abruf gilt: Einstellung aus der App, leere Felder aus der Umgebung (<c>Mail__Host</c> …), wie bei DoubleOut.</summary>
public sealed record MailWerte(string? SmtpHost, int SmtpPort, string? Benutzer, string? Passwort, string? Absender, string? AbsenderName,
    string? Umleiten, bool Echt, bool Testdaten, bool Abruf, string? ImapHost, int ImapPort, string? ImapOrdner)
{
    /// <summary>SMTP-Server und Absender eingetragen.</summary>
    public bool Eingerichtet => SmtpHost is not null && Absender is not null;

    /// <summary>Senden möglich: eingerichtet und entweder umgeleitet (Testbetrieb) oder ausdrücklich an echte Empfänger.</summary>
    public bool Bereit => Eingerichtet && (Umleiten is not null || (Echt && !Testdaten));

    /// <summary>Abruf des Postfachs möglich.</summary>
    public bool AbrufBereit => Abruf && ImapHost is not null && Benutzer is not null && Passwort is not null;

    /// <summary>Kurzer Stand für die Oberfläche; null = sendet an die echten Empfänger.</summary>
    public string? Hinweis =>
        !Eingerichtet ? "E-Mail-Versand ist nicht eingerichtet (Einstellungen › E-Mail: SMTP-Server und Absender)."
        : Umleiten is { } u ? $"Testbetrieb: Alle E-Mails gehen an {u} statt an die Kunden."
        : Testdaten ? "E-Mail-Versand gesperrt: Test-Datenbank, nur mit „Umleiten an“."
        : !Echt ? "E-Mail-Versand gesperrt: Weder „Umleiten an“ noch „An echte Empfänger senden“ ist gesetzt."
        : null;
}

/// <summary>Liest die Zugangsdaten für SMTP/IMAP und ver- bzw. entschlüsselt das Passwort (ASP.NET Data Protection, wie der DoubleOut-Schlüssel).</summary>
public sealed class MailZugang(IDataProtectionProvider schutz, IConfiguration konfiguration)
{
    private readonly IDataProtector _schutz = schutz.CreateProtector("Buchhaltung.Mail.Passwort");

    public string Verschluesseln(string passwort) => _schutz.Protect(passwort);

    public string? Entschluesseln(string? verschluesselt)
    {
        if (string.IsNullOrEmpty(verschluesselt)) return null;
        try { return _schutz.Unprotect(verschluesselt); }
        catch (System.Security.Cryptography.CryptographicException) { return null; }
    }

    /// <summary>Test-Datenbank (Name enthält „test“, z. B. buchhaltung_test): an echte Adressen wird nie gesendet, nur umgeleitet.</summary>
    public bool Testdaten => konfiguration.GetConnectionString("Buchhaltung") is { } v
        && System.Text.RegularExpressions.Regex.IsMatch(v, @"(?i)(database|initial catalog)\s*=\s*[^;]*test");

    private string? Env(string name)
    {
        var w = konfiguration[$"Mail:{name}"]?.Trim().Trim('"', '\'').Trim();
        return string.IsNullOrEmpty(w) ? null : w;
    }

    private static string? L(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    public async Task<MailWerte> LesenAsync(EinstellungDienst einstellungen, CancellationToken ct = default)
    {
        var m = await einstellungen.MailAsync(ct);
        var passwort = Entschluesseln(await einstellungen.LesenAsync(EinstellungDienst.MailPasswort, ct)) ?? Env("Passwort");
        var smtpPort = m.SmtpPort ?? (int.TryParse(Env("Port"), out var p) ? p : 465);
        var imapPort = m.ImapPort ?? (int.TryParse(Env("ImapPort"), out var ip) ? ip : 993);
        return new MailWerte(L(m.SmtpHost) ?? Env("Host"), smtpPort, L(m.Benutzer) ?? Env("Benutzer"), passwort, L(m.Absender) ?? Env("Absender"),
            L(m.AbsenderName) ?? Env("AbsenderName"), L(m.Umleiten) ?? Env("Umleiten"),
            m.Echt || string.Equals(Env("Echt"), "true", StringComparison.OrdinalIgnoreCase), Testdaten,
            m.Abruf || string.Equals(Env("Abruf"), "true", StringComparison.OrdinalIgnoreCase), L(m.ImapHost) ?? Env("ImapHost") ?? L(m.SmtpHost) ?? Env("Host"), imapPort,
            L(m.ImapOrdner) ?? Env("ImapOrdner"));
    }
}
