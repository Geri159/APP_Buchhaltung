using Buchhaltung.Web.Sicherheit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;

namespace Buchhaltung.Web.Components;

/// <summary>
/// Grundlage der Seiten: Jede Aktion läuft in einem eigenen DI-Bereich (frischer DbContext), weil eine Blazor-Verbindung lange lebt
/// und ein gemeinsamer Kontext sonst veraltete oder halb gespeicherte Daten behält. Fehler der Dienste landen in <see cref="Fehler"/>.
/// </summary>
public abstract class Seite : ComponentBase
{
    [Inject] protected IServiceScopeFactory Bereiche { get; set; } = default!;
    [Inject] protected Datenbankstand Datenbank { get; set; } = default!;
    [Inject] protected TimeProvider Zeit { get; set; } = default!;

    [CascadingParameter] private Task<AuthenticationState>? Anmeldestand { get; set; }

    /// <summary>Wer handelt (für das Protokoll): Anzeigename des angemeldeten Benutzers.</summary>
    protected string Benutzer =>
        Anmeldestand is { IsCompletedSuccessfully: true } t ? Anmeldung.Name(t.Result.User) : "?";

    protected string? Fehler { get; set; }

    protected async Task<T> Mit<TDienst, T>(Func<TDienst, Task<T>> aktion) where TDienst : notnull
    {
        await using var bereich = Bereiche.CreateAsyncScope();
        return await aktion(bereich.ServiceProvider.GetRequiredService<TDienst>());
    }

    protected async Task Mit<TDienst>(Func<TDienst, Task> aktion) where TDienst : notnull
    {
        await using var bereich = Bereiche.CreateAsyncScope();
        await aktion(bereich.ServiceProvider.GetRequiredService<TDienst>());
    }

    /// <summary>Führt eine Benutzeraktion aus und zeigt Fehler der Dienste (InvalidOperationException) als Text an.</summary>
    protected async Task<bool> Versuchen(Func<Task> aktion)
    {
        Fehler = null;
        try
        {
            await aktion();
            return true;
        }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException)
        {
            Fehler = e.Message;
            return false;
        }
    }
}

/// <summary>Ob eine Datenbank eingerichtet ist (Verbindung über ConnectionStrings__Buchhaltung).</summary>
public sealed record Datenbankstand(bool Eingerichtet);
