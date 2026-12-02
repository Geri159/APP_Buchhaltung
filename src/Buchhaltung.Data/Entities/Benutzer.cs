using Microsoft.AspNetCore.Identity;

namespace Buchhaltung.Data.Entities;

/// <summary>Benutzer der Buchhaltung (ASP.NET Identity). Anmeldung immer mit Passwort und 2. Faktor (Authenticator-App).</summary>
public sealed class Benutzer : IdentityUser
{
    /// <summary>Name im Protokoll und in der Kopfzeile, z. B. „Geri“.</summary>
    public string? Anzeigename { get; set; }
}
