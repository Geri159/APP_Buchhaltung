namespace Buchhaltung.Web.Sicherheit;

/// <summary>Rücksprung nach der Anmeldung nur auf Seiten dieser App (kein offener Redirect).</summary>
public static class Ruecksprung
{
    public static string Sicher(string? adresse)
    {
        if (string.IsNullOrWhiteSpace(adresse)) return "/";
        var a = adresse.Trim();
        if (!a.StartsWith('/')) a = "/" + a;
        // „//host“ und „/\host“ wären fremde Seiten; Steuerzeichen nie.
        if (a.StartsWith("//") || a.StartsWith("/\\") || a.Any(char.IsControl)) return "/";
        if (a.StartsWith("/anmelden", StringComparison.OrdinalIgnoreCase) || a.StartsWith("/abmelden", StringComparison.OrdinalIgnoreCase)) return "/";
        return a;
    }
}
