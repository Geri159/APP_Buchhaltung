using Buchhaltung.Data;
using Buchhaltung.Data.Dienste;
using Buchhaltung.Web.Components;
using Buchhaltung.Web.Dienste;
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
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

app.UseAntiforgery();
app.MapStaticAssets();
if (!string.IsNullOrWhiteSpace(verbindung)) Endpunkte.Abbilden(app);
app.MapRazorComponents<App>().AddInteractiveServerRenderMode();

app.Run();
