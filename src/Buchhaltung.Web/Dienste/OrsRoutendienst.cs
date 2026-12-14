using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Buchhaltung.Data.Dienste;
using Buchhaltung.Engine.Fahrten;
using Microsoft.AspNetCore.DataProtection;

namespace Buchhaltung.Web.Dienste;

/// <summary>
/// Schlüssel für OpenRouteService (HeiGIT): verschlüsselt in der Einstellung (ASP.NET Data Protection, wie Mail-Passwort und
/// DoubleOut-Schlüssel), sonst aus der Umgebung <c>Routen__OrsSchluessel</c> (gleicher Name wie bei DoubleOut). Adressen wie DoubleOut,
/// umstellbar über <c>Routen__OrsBasisUrl</c> und <c>Routen__OrsOrtssucheUrl</c>.
/// </summary>
public sealed class OrsZugang(IDataProtectionProvider schutz, IConfiguration konfiguration)
{
    /// <summary>OpenRouteService bei HeiGIT; api.openrouteservice.org ist seit November 2026 abgeschaltet.</summary>
    public const string BasisStandard = "https://api.heigit.org/openrouteservice";
    /// <summary>Ortssuche (Pelias) bei HeiGIT, für die Anschrift zum Standort.</summary>
    public const string OrtssucheStandard = "https://api.heigit.org/pelias/v1";

    private readonly IDataProtector _schutz = schutz.CreateProtector("Buchhaltung.Ors.Schluessel");

    public string Verschluesseln(string schluessel) => _schutz.Protect(schluessel.Trim());

    public string? Entschluesseln(string? verschluesselt)
    {
        if (string.IsNullOrEmpty(verschluesselt)) return null;
        try { return _schutz.Unprotect(verschluesselt); }
        catch (System.Security.Cryptography.CryptographicException) { return null; }
    }

    private static string? L(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim().Trim('"', '\'').Trim();

    /// <summary>Schlüssel aus der Umgebung (nur ob gesetzt, für die Anzeige).</summary>
    public bool UmgebungGesetzt => L(konfiguration["Routen:OrsSchluessel"]) is not null;

    public string Basis => (L(konfiguration["Routen:OrsBasisUrl"]) ?? BasisStandard).TrimEnd('/');
    public string Ortssuche => (L(konfiguration["Routen:OrsOrtssucheUrl"]) ?? OrtssucheStandard).TrimEnd('/');

    public async Task<string?> SchluesselAsync(EinstellungDienst einstellungen, CancellationToken ct = default) =>
        Entschluesseln(await einstellungen.LesenAsync(EinstellungDienst.OrsSchluessel, ct)) ?? L(konfiguration["Routen:OrsSchluessel"]);
}

/// <summary>
/// Strecke und Anschrift über OpenRouteService (wie DoubleOut: Schlüssel im Header <c>Authorization</c>, nie in der Adresse, sonst stünde
/// er im Protokoll). Es gehen nur die beiden Koordinaten hinaus.
/// </summary>
public sealed class OrsRoutendienst(IHttpClientFactory http, OrsZugang zugang, EinstellungDienst einstellungen) : IRoutendienst
{
    public const string HttpName = "Routendienst";

    private string? _schluessel;
    private bool _gelesen;

    private async Task<string?> SchluesselAsync(CancellationToken ct)
    {
        if (!_gelesen) { _schluessel = await zugang.SchluesselAsync(einstellungen, ct); _gelesen = true; }
        return _schluessel;
    }

    public async Task<bool> EingerichtetAsync(CancellationToken ct = default) => await SchluesselAsync(ct) is not null;

    private static string Z(double d) => d.ToString("0.000000", CultureInfo.InvariantCulture);

    public async Task<Routenergebnis> StreckeAsync(Punkt von, Punkt nach, CancellationToken ct = default)
    {
        var schluessel = await SchluesselAsync(ct) ?? throw new InvalidOperationException("Kein Schlüssel für den Routendienst eingetragen");
        var wahl = (await einstellungen.RoutendienstAsync(ct)).Wahl;
        using var anfrage = new HttpRequestMessage(HttpMethod.Post, $"{zugang.Basis}/v2/directions/driving-car")
        {
            // Als fertiger Text mit Länge (nicht gestreamt/chunked), das nehmen alle Gegenstellen an.
            Content = new StringContent(System.Text.Json.JsonSerializer.Serialize(new
            {
                coordinates = new[] { new[] { von.Laenge, von.Breite }, new[] { nach.Laenge, nach.Breite } },
                preference = wahl == Routenwahl.Kuerzeste ? "shortest" : "fastest",
                units = "km",
                instructions = false,
                // Standort vom Handy liegt oft auf einem Parkplatz/Hof: bis 1 km zur nächsten Straße suchen.
                radiuses = new[] { 1000, 1000 },
            }), System.Text.Encoding.UTF8, "application/json"),
        };
        anfrage.Headers.TryAddWithoutValidation("Authorization", schluessel);
        var json = await SendenAsync(anfrage, ct);
        var summe = json["routes"]?.AsArray().FirstOrDefault()?["summary"];
        if (summe?["distance"] is not JsonValue d) throw new InvalidOperationException("Routendienst ohne Strecke (keine Straße in der Nähe?)");
        var minuten = summe["duration"] is JsonValue s ? s.GetValue<double>() / 60 : 0;
        return new Routenergebnis(Standort.Km(d.GetValue<double>()), minuten, wahl);
    }

    public async Task<string?> AnschriftAsync(Punkt ort, CancellationToken ct = default)
    {
        var schluessel = await SchluesselAsync(ct) ?? throw new InvalidOperationException("Kein Schlüssel für den Routendienst eingetragen");
        var url = $"{zugang.Ortssuche}/reverse?point.lat={Z(ort.Breite)}&point.lon={Z(ort.Laenge)}&size=1&layers=address,venue,street,locality";
        using var anfrage = new HttpRequestMessage(HttpMethod.Get, url);
        anfrage.Headers.TryAddWithoutValidation("Authorization", schluessel);
        anfrage.Headers.AcceptLanguage.ParseAdd("de-AT,de;q=0.9");
        var json = await SendenAsync(anfrage, ct);
        var p = json["features"]?.AsArray().FirstOrDefault()?["properties"];
        if (p is null) return null;
        static string? T(JsonNode? n) => n is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
        return Standort.Anschrift(new Anschriftteile(T(p["name"]), T(p["street"]), T(p["housenumber"]), T(p["postalcode"]),
            T(p["locality"]) ?? T(p["localadmin"]) ?? T(p["county"]), T(p["label"])));
    }

    private async Task<JsonObject> SendenAsync(HttpRequestMessage anfrage, CancellationToken ct)
    {
        using var antwort = await http.CreateClient(HttpName).SendAsync(anfrage, ct);
        if (!antwort.IsSuccessStatusCode)
            throw new HttpRequestException((int)antwort.StatusCode switch
            {
                401 or 403 => "Routendienst lehnt den Schlüssel ab",
                429 => "Tageskontingent des Routendienstes aufgebraucht",
                404 => "keine Route gefunden",
                var c => $"Routendienst antwortet {c}",
            });
        return await antwort.Content.ReadFromJsonAsync<JsonObject>(ct) ?? throw new System.Text.Json.JsonException("leere Antwort");
    }
}
