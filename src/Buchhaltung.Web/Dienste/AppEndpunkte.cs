using Buchhaltung.Data.Dienste;

namespace Buchhaltung.Web.Dienste;

/// <summary>
/// Manifest und Symbole der installierbaren App. Ohne Anmeldung erreichbar, weil Browser sie ohne Anmelde-Cookie laden
/// (Installation, Startbildschirm). Sie verraten nur, was ohnehin auf jeder Rechnung steht: Firmenname und Logo.
/// Funktioniert auch ohne Datenbank (dann Standardsymbol).
/// </summary>
public static class AppEndpunkte
{
    public static void Abbilden(WebApplication app)
    {
        app.MapGet("/app.webmanifest", async (HttpContext http, CancellationToken ct) =>
        {
            var (firma, _, _, version) = await AuftrittAsync(http, ct);
            http.Response.Headers.CacheControl = "no-cache";
            return Results.Text(AppSymbol.Manifest(firma, version), "application/manifest+json; charset=utf-8");
        }).AllowAnonymous();

        app.MapGet("/app/symbol-{groesse:int}.png", async (int groesse, HttpContext http, CancellationToken ct) =>
        {
            if (!AppSymbol.GroesseErlaubt(groesse)) return Results.NotFound();
            var (_, logo, schema, _) = await AuftrittAsync(http, ct);
            // Mit ?v= (aus dem Manifest) ändert sich die Adresse bei neuem Logo, ohne (apple-touch-icon) nur einen Tag merken.
            http.Response.Headers.CacheControl = http.Request.Query.ContainsKey("v") ? "public, max-age=31536000, immutable" : "public, max-age=86400";
            http.Response.Headers["X-Content-Type-Options"] = "nosniff";
            return Results.File(AppSymbol.Png(groesse, logo, schema), "image/png");
        }).AllowAnonymous();
    }

    private static async Task<(string? Firma, byte[]? Logo, string? Schema, string Version)> AuftrittAsync(HttpContext http, CancellationToken ct)
    {
        if (http.RequestServices.GetService<EinstellungDienst>() is not { } einstellungen) return (null, null, null, "ohne");
        var firma = (await einstellungen.FirmaAsync(ct)).Name;
        var schema = await einstellungen.FarbschemaAsync(ct);
        var logo = await einstellungen.LogoAsync(ct);
        var version = logo is null ? schema : logo.Pruefsumme[..Math.Min(12, logo.Pruefsumme.Length)];
        return (firma, logo?.Inhalt, schema, version);
    }
}
