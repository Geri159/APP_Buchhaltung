using Buchhaltung.Data;
using Buchhaltung.Data.Dienste;
using Buchhaltung.Web.Components;
using Buchhaltung.Web.Dienste;
using Buchhaltung.Web.Sicherheit;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.Services.AddSingleton(TimeProvider.System);
// Fälschungsschutz-Cookie über HTTPS (Tailscale, nginx) ebenfalls nur „Secure“, wie das Anmelde-Cookie. Über den SSH-Tunnel (http) weiter ohne.
builder.Services.AddAntiforgery(o => o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest);
// Hinter nginx (HTTPS, docs/https.md): Absender und Schema aus X-Forwarded-For/-Proto übernehmen, aber nur von 127.0.0.1/::1
// oder von den Adressen in Proxy__Adressen (Webserver in einer anderen VM, durch Beistrich getrennt).
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    foreach (var a in (builder.Configuration["Proxy:Adressen"] ?? "").Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries))
        if (System.Net.IPAddress.TryParse(a, out var ip)) o.KnownProxies.Add(ip);
});

// Verbindung nur aus Umgebungsvariable (ConnectionStrings__Buchhaltung) oder User-Secrets, nie aus dem Repository.
var verbindung = builder.Configuration.GetConnectionString("Buchhaltung");
if (!string.IsNullOrWhiteSpace(verbindung))
{
    builder.Services.AddDbContext<BuchhaltungDb>(o => DatenbankKonfiguration.MySql(o, verbindung));
    builder.Services.AddScoped<GrenzwertDienst>();
    builder.Services.AddScoped<EinstellungDienst>();
    builder.Services.AddScoped<KundenDienst>();
    builder.Services.AddScoped<RechnungDienst>();
    builder.Services.AddScoped<ArbeitszeitDienst>();
    builder.Services.AddScoped<AusgabenDienst>();
    builder.Services.AddScoped<AnteileDienst>();
    builder.Services.AddScoped<EinnahmenDienst>();
    builder.Services.AddScoped<BankDienst>();
    builder.Services.AddScoped<AnlagenDienst>();
    builder.Services.AddScoped<LagerDienst>();
    builder.Services.AddScoped<AuswertungDienst>();
    builder.Services.AddScoped<KundenauswertungDienst>();
    builder.Services.AddScoped<UebersichtDienst>();
    builder.Services.AddScoped<SteuerDienst>();
    builder.Services.AddScoped<FahrtenDienst>();
    // Fahrten per Standort: Strecke und Anschrift über OpenRouteService (HeiGIT), Schlüssel unter Einstellungen › Fahrtenbuch.
    builder.Services.AddSingleton<OrsZugang>();
    builder.Services.AddHttpClient(OrsRoutendienst.HttpName, c => c.Timeout = TimeSpan.FromSeconds(20));
    builder.Services.AddScoped<IRoutendienst, OrsRoutendienst>();
    builder.Services.AddScoped<LaufendeFahrtDienst>();
    builder.Services.AddScoped<FristenDienst>();
    builder.Services.AddScoped<MenueDienst>();
    builder.Services.AddScoped<WarnDienst>();
    builder.Services.AddScoped<BelegeDienst>();
    Anmeldung.Einrichten(builder.Services);
    builder.Services.AddScoped<Darstellung>();
    builder.Services.AddScoped<DoubleOutAbgleichDienst>();
    builder.Services.AddSingleton<DoubleOutAnbindung>();
    builder.Services.AddSingleton<ProgrammUpdate>();
    builder.Services.AddHttpClient("DoubleOut", c => c.Timeout = TimeSpan.FromSeconds(30));
    builder.Services.AddSingleton<DoubleOutAbholer>();
    builder.Services.AddHostedService(d => d.GetRequiredService<DoubleOutAbholer>());
    // E-Mail: Rechnungen senden (SMTP) und Postfach abrufen (IMAP), Zugangsdaten unter Einstellungen › E-Mail.
    builder.Services.AddSingleton<MailZugang>();
    builder.Services.AddScoped<IMailVersand, MailVersand>();
    builder.Services.AddScoped<RechnungsversandDienst>();
    builder.Services.AddScoped<MahnDienst>();
    builder.Services.AddScoped<PostfachDienst>();
    builder.Services.AddSingleton<PostfachAbruf>();
    builder.Services.AddHostedService(d => d.GetRequiredService<PostfachAbruf>());
    builder.Services.AddSingleton<IPostfachStand>(d => d.GetRequiredService<PostfachAbruf>());
    builder.Services.AddHostedService<FristenErinnerer>();
}
else
{
    // Ohne Datenbank gibt es keine Benutzer: nur die Hinweisseite, keine Daten.
    builder.Services.AddCascadingAuthenticationState();
    builder.Services.AddAuthorization();
    builder.Services.AddScoped<Darstellung>();
}
builder.Services.AddSingleton(new Datenbankstand(!string.IsNullOrWhiteSpace(verbindung)));
builder.Services.AddSingleton<IRechnungsPdf, RechnungPdf>();
// Belege (PDFs) außerhalb des Programmordners; in der Sicherung mitnehmen.
builder.Services.AddSingleton(new Belegablage(builder.Configuration["Belege:Ordner"] ?? "/var/lib/buchhaltung/belege"));

var app = builder.Build();
app.UseForwardedHeaders();

if (!string.IsNullOrWhiteSpace(verbindung))
{
    // Migrationen beim Start einspielen. Deshalb nie lokal gegen die echte Datenbank starten.
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<BuchhaltungDb>().Database.MigrateAsync();
    await Anmeldung.ErstbenutzerAsync(scope.ServiceProvider, builder.Configuration, app.Logger);
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

if (!string.IsNullOrWhiteSpace(verbindung))
{
    app.UseAuthentication();
    app.UseAuthorization();
}
app.UseAntiforgery();
// CSS, Schrift und blazor.web.js braucht schon die Anmeldeseite.
app.MapStaticAssets().AllowAnonymous();
if (!string.IsNullOrWhiteSpace(verbindung))
{
    Endpunkte.Abbilden(app);
    Anmeldung.Abbilden(app);
}
// Installierbare App: Manifest und Symbole, auch ohne Anmeldung und ohne Datenbank.
AppEndpunkte.Abbilden(app);
app.MapRazorComponents<App>().AddInteractiveServerRenderMode();

app.Run();
