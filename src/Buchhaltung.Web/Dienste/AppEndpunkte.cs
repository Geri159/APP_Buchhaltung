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
            var a = await AuftrittAsync(http, ct);
            http.Response.Headers.CacheControl = "no-cache";
            return Results.Text(AppSymbol.Manifest(a.Firma, a.Version), "application/manifest+json; charset=utf-8");
        }).AllowAnonymous();

        app.MapGet("/app/symbol-{groesse:int}.png", async (int groesse, HttpContext http, CancellationToken ct) =>
        {
            if (!AppSymbol.GroesseErlaubt(groesse)) return Results.NotFound();
            var a = await AuftrittAsync(http, ct);
            // Mit ?v= (aus dem Manifest) ändert sich die Adresse bei neuem Logo, ohne (apple-touch-icon) nur einen Tag merken.
            http.Response.Headers.CacheControl = http.Request.Query.ContainsKey("v") ? "public, max-age=31536000, immutable" : "public, max-age=86400";
            http.Response.Headers["X-Content-Type-Options"] = "nosniff";
            return Results.File(AppSymbol.Png(groesse, a.Logo, a.Schema, a.LogoDunkel, a.Banderole), "image/png");
        }).AllowAnonymous();
    }

    private sealed record Auftritt(string? Firma, byte[]? Logo, byte[]? LogoDunkel, string? Schema, string? Banderole, string Version);

    private static async Task<Auftritt> AuftrittAsync(HttpContext http, CancellationToken ct)
    {
        // Text der Banderole je App (Vorgabe „Buchhaltung“), über App__Banderole änderbar.
        var banderole = http.RequestServices.GetRequiredService<IConfiguration>()["App:Banderole"];
        if (http.RequestServices.GetService<EinstellungDienst>() is not { } einstellungen)
            return new(null, null, null, null, banderole, Version($"ohne|{banderole}"));
        var firma = (await einstellungen.FirmaAsync(ct)).Name;
        var schema = await einstellungen.FarbschemaAsync(ct);
        var logo = await einstellungen.LogoAsync(ct);
        var dunkel = await einstellungen.LogoAsync(EinstellungDienst.LogoDunkel, ct);
        // Die Version ändert sich mit Farbschema, Banderole und beiden Logos, damit Browser das neue Symbol holen.
        return new(firma, logo?.Inhalt, dunkel?.Inhalt, schema, banderole,
            Version($"{schema}|{banderole}|{logo?.Pruefsumme}|{dunkel?.Pruefsumme}"));
    }

    /// <summary>Kurzer Fingerabdruck für die Adresse der Symbole (?v=…).</summary>
    public static string Version(string merkmale) => Belegablage.Pruefsumme(System.Text.Encoding.UTF8.GetBytes(merkmale))[..12];
}
