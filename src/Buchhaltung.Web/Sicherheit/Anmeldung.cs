using System.Security.Claims;
using Buchhaltung.Data;
using Buchhaltung.Data.Dienste;
using Buchhaltung.Data.Entities;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace Buchhaltung.Web.Sicherheit;

/// <summary>
/// Anmeldung mit Benutzer + Passwort und Pflicht zum 2. Faktor (Authenticator-App, TOTP).
/// Wer angemeldet ist, aber den 2. Faktor noch nicht eingerichtet hat, kommt nur auf die Seite zum Einrichten.
/// </summary>
public static class Anmeldung
{
    /// <summary>Claim, ob der 2. Faktor eingerichtet ist („ja“). Ohne ihn lässt die Standard-Richtlinie nichts durch.</summary>
    public const string ZweiterFaktorClaim = "buchhaltung:2fa";
    /// <summary>Richtlinie nur „angemeldet“ (für die Seite zum Einrichten des 2. Faktors).</summary>
    public const string NurAngemeldet = "NurAngemeldet";

    public const int Fehlversuche = 5;
    public static readonly TimeSpan Sperre = TimeSpan.FromMinutes(15);
    public const int Mindestlaenge = 12;

    public static void Einrichten(IServiceCollection services)
    {
        services.AddCascadingAuthenticationState();
        services.AddScoped<AuthenticationStateProvider, Neupruefung>();
        services.AddAuthentication(o =>
            {
                o.DefaultScheme = IdentityConstants.ApplicationScheme;
                o.DefaultSignInScheme = IdentityConstants.ExternalScheme;
            })
            .AddIdentityCookies();
        services.AddIdentityCore<Benutzer>(o =>
            {
                // Lange Passwörter statt Sonderzeichen-Regeln (NIST).
                o.Password.RequiredLength = Mindestlaenge;
                o.Password.RequireDigit = false;
                o.Password.RequireLowercase = false;
                o.Password.RequireUppercase = false;
                o.Password.RequireNonAlphanumeric = false;
                o.Password.RequiredUniqueChars = 4;
                o.Lockout.AllowedForNewUsers = true;
                o.Lockout.MaxFailedAccessAttempts = Fehlversuche;
                o.Lockout.DefaultLockoutTimeSpan = Sperre;
                o.User.RequireUniqueEmail = true;
                o.SignIn.RequireConfirmedAccount = false;
            })
            .AddEntityFrameworkStores<BuchhaltungDb>()
            .AddSignInManager()
            .AddDefaultTokenProviders()
            .AddClaimsPrincipalFactory<Claimsfabrik>();
        services.ConfigureApplicationCookie(o =>
        {
            o.Cookie.Name = ".Buchhaltung.Anmeldung";
            o.Cookie.HttpOnly = true;
            o.Cookie.SameSite = SameSiteMode.Strict;
            o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
            o.ExpireTimeSpan = TimeSpan.FromDays(30);
            o.SlidingExpiration = true;
            o.LoginPath = "/anmelden";
            o.LogoutPath = "/abmelden";
            o.AccessDeniedPath = "/konto/zweiter-faktor";
        });
        services.ConfigureExternalCookie(o => o.Cookie.SameSite = SameSiteMode.Strict);
        services.AddAuthorizationBuilder()
            .AddPolicy(NurAngemeldet, p => p.RequireAuthenticatedUser())
            // Alles (Seiten, PDFs, CSV) nur angemeldet und mit 2. Faktor. Freigaben nur per [AllowAnonymous].
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().RequireClaim(ZweiterFaktorClaim, "ja").Build())
            .SetDefaultPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().RequireClaim(ZweiterFaktorClaim, "ja").Build());
        services.AddScoped<Anmeldeprotokoll>();
    }

    /// <summary>Abmelden nur per POST (Formular mit Fälschungsschutz).</summary>
    public static void Abbilden(WebApplication app) =>
        app.MapPost("/abmelden", async (HttpContext http, SignInManager<Benutzer> anmeldung, Anmeldeprotokoll protokoll) =>
        {
            var name = http.User.Identity?.Name;
            await anmeldung.SignOutAsync();
            if (name is not null) await protokoll.SchreibenAsync(name, "abgemeldet", http);
            return Results.LocalRedirect("~/anmelden");
        }).RequireAuthorization(NurAngemeldet);

    /// <summary>
    /// Legt beim ersten Start den ersten Benutzer an (aus <c>Erstbenutzer__Email</c>/<c>Erstbenutzer__Passwort</c>, nur solange es keinen gibt).
    /// <c>Erstbenutzer__Zuruecksetzen=true</c> setzt Passwort und 2. Faktor dieses Benutzers zurück (Notfall, danach wieder entfernen).
    /// </summary>
    public static async Task ErstbenutzerAsync(IServiceProvider dienste, IConfiguration konfiguration, ILogger log)
    {
        var email = konfiguration["Erstbenutzer:Email"];
        var passwort = konfiguration["Erstbenutzer:Passwort"];
        var benutzer = dienste.GetRequiredService<UserManager<Benutzer>>();
        var protokoll = dienste.GetRequiredService<Anmeldeprotokoll>();
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(passwort))
        {
            if (!benutzer.Users.Any())
                log.LogWarning("Noch kein Benutzer. Erstbenutzer__Email und Erstbenutzer__Passwort in der Umgebungsdatei setzen und neu starten.");
            return;
        }

        var vorhanden = await benutzer.FindByEmailAsync(email);
        if (vorhanden is null)
        {
            if (benutzer.Users.Any()) return;
            var neu = new Benutzer { UserName = email, Email = email, EmailConfirmed = true, Anzeigename = konfiguration["Erstbenutzer:Name"] };
            Pruefen(await benutzer.CreateAsync(neu, passwort), "anlegen");
            await protokoll.SchreibenAsync(email, "Erstbenutzer angelegt", null);
            log.LogWarning("Erstbenutzer {Email} angelegt. Erstbenutzer__Passwort jetzt aus der Umgebungsdatei entfernen.", email);
            return;
        }

        if (string.Equals(konfiguration["Erstbenutzer:Zuruecksetzen"], "true", StringComparison.OrdinalIgnoreCase))
        {
            Pruefen(await benutzer.RemovePasswordAsync(vorhanden), "zurücksetzen");
            Pruefen(await benutzer.AddPasswordAsync(vorhanden, passwort), "zurücksetzen");
            await benutzer.SetTwoFactorEnabledAsync(vorhanden, false);
            await benutzer.ResetAuthenticatorKeyAsync(vorhanden);
            await benutzer.SetLockoutEndDateAsync(vorhanden, null);
            await benutzer.ResetAccessFailedCountAsync(vorhanden);
            await benutzer.UpdateSecurityStampAsync(vorhanden);
            await protokoll.SchreibenAsync(email, "Passwort und 2. Faktor am Server zurückgesetzt", null);
            log.LogWarning("Passwort und 2. Faktor von {Email} zurückgesetzt. Erstbenutzer__Zuruecksetzen und Erstbenutzer__Passwort jetzt entfernen.", email);
        }
    }

    private static void Pruefen(IdentityResult r, string was)
    {
        if (!r.Succeeded)
            throw new InvalidOperationException($"Erstbenutzer {was}: " + string.Join(" ", r.Errors.Select(Fehlertexte.Text)));
    }

    /// <summary>Anzeigename für Protokoll und Kopf: Anzeigename, sonst E-Mail.</summary>
    public static string Name(ClaimsPrincipal user) =>
        user.FindFirst("buchhaltung:name")?.Value ?? user.Identity?.Name ?? "?";
}


/// <summary>Schreibt den Stand des 2. Faktors und den Anzeigenamen in die Anmeldung.</summary>
public sealed class Claimsfabrik(UserManager<Benutzer> benutzer, IOptions<IdentityOptions> optionen)
    : UserClaimsPrincipalFactory<Benutzer>(benutzer, optionen)
{
    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(Benutzer user)
    {
        var id = await base.GenerateClaimsAsync(user);
        id.AddClaim(new Claim(Anmeldung.ZweiterFaktorClaim, user.TwoFactorEnabled ? "ja" : "nein"));
        id.AddClaim(new Claim("buchhaltung:name", string.IsNullOrWhiteSpace(user.Anzeigename) ? user.UserName ?? "?" : user.Anzeigename));
        return id;
    }
}

/// <summary>Prüft in offenen Blazor-Verbindungen alle 30 Minuten, ob die Anmeldung noch gilt (Passwort geändert, 2. Faktor neu).</summary>
public sealed class Neupruefung(ILoggerFactory log, IServiceScopeFactory bereiche, IOptions<IdentityOptions> optionen)
    : RevalidatingServerAuthenticationStateProvider(log)
{
    protected override TimeSpan RevalidationInterval => TimeSpan.FromMinutes(30);

    protected override async Task<bool> ValidateAuthenticationStateAsync(AuthenticationState stand, CancellationToken ct)
    {
        await using var bereich = bereiche.CreateAsyncScope();
        var um = bereich.ServiceProvider.GetRequiredService<UserManager<Benutzer>>();
        var user = await um.GetUserAsync(stand.User);
        if (user is null) return false;
        if (!um.SupportsUserSecurityStamp) return true;
        return stand.User.FindFirstValue(optionen.Value.ClaimsIdentity.SecurityStampClaimType) == await um.GetSecurityStampAsync(user);
    }
}

/// <summary>Anmeldungen und Änderungen am Konto ins Protokoll (Bereich „Anmeldung“).</summary>
public sealed class Anmeldeprotokoll(BuchhaltungDb db, TimeProvider zeit)
{
    public async Task SchreibenAsync(string von, string aktion, HttpContext? http, string? text = null)
    {
        var ip = http?.Connection.RemoteIpAddress?.ToString();
        Protokoll.Schreiben(db, zeit, von.Length > 100 ? von[..100] : von, "Anmeldung", null, aktion,
            string.Join(" · ", new[] { text, ip is null ? null : "IP " + ip }.Where(t => !string.IsNullOrEmpty(t))));
        await db.SaveChangesAsync();
    }
}

/// <summary>Fehlertexte von Identity auf Deutsch (nur die, die hier vorkommen können).</summary>
public static class Fehlertexte
{
    public static string Text(IdentityError e) => e.Code switch
    {
        "PasswordTooShort" => $"Das Passwort muss mindestens {Anmeldung.Mindestlaenge} Zeichen haben.",
        "PasswordRequiresUniqueChars" => "Das Passwort braucht mindestens 4 verschiedene Zeichen.",
        "PasswordMismatch" => "Das bisherige Passwort stimmt nicht.",
        "DuplicateEmail" or "DuplicateUserName" => "Diese E-Mail-Adresse ist schon vergeben.",
        "InvalidEmail" => "Die E-Mail-Adresse ist ungültig.",
        _ => e.Description,
    };
}
