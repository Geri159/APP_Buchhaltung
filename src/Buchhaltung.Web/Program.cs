using Buchhaltung.Data;
using Buchhaltung.Data.Dienste;
using Buchhaltung.Web.Components;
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
}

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
app.MapRazorComponents<App>().AddInteractiveServerRenderMode();

app.Run();
