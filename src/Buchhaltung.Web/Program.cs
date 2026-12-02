using Buchhaltung.Data;
using Buchhaltung.Data.Dienste;
using Buchhaltung.Web.Components;
using Buchhaltung.Web.Dienste;
using Buchhaltung.Web.Sicherheit;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.Services.AddSingleton(TimeProvider.System);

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
    builder.Services.AddScoped<EinnahmenDienst>();
    builder.Services.AddScoped<BankDienst>();
    builder.Services.AddScoped<AnlagenDienst>();
    builder.Services.AddScoped<AuswertungDienst>();
    builder.Services.AddScoped<UebersichtDienst>();
    builder.Services.AddScoped<MenueDienst>();
    Anmeldung.Einrichten(builder.Services);
    builder.Services.AddScoped<Darstellung>();
    builder.Services.AddScoped<DoubleOutAbgleichDienst>();
    builder.Services.AddSingleton<DoubleOutAnbindung>();
    builder.Services.AddHttpClient("DoubleOut", c => c.Timeout = TimeSpan.FromSeconds(30));
    builder.Services.AddSingleton<DoubleOutAbholer>();
    builder.Services.AddHostedService(d => d.GetRequiredService<DoubleOutAbholer>());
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
app.MapRazorComponents<App>().AddInteractiveServerRenderMode();

app.Run();
