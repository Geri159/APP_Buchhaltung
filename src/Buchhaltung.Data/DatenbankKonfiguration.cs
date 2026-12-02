using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Buchhaltung.Data;

/// <summary>Gemeinsame MySQL-Konfiguration für App und Design-Zeit (wie DoubleOut).</summary>
public static class DatenbankKonfiguration
{
    /// <summary>Fest statt AutoDetect: Der Start hängt nicht von einer Verbindung ab, Migrationen entstehen ohne Datenbank.</summary>
    public static readonly ServerVersion ServerVersion = new MySqlServerVersion(new Version(8, 0, 0));

    public static DbContextOptionsBuilder MySql(DbContextOptionsBuilder options, string verbindung) =>
        // Ohne EnableRetryOnFailure: Die Dienste arbeiten mit eigenen Transaktionen (Nummernvergabe, Ausstellen), und die wiederholende
        // Ausführungsstrategie lehnt solche Transaktionen ab. Die Datenbank läuft auf derselben Maschine, Verbindungsabbrüche sind selten.
        options.UseMySql(verbindung, ServerVersion, my => my.MigrationsHistoryTable(BuchhaltungDb.Migrationstabelle));
}

/// <summary>
/// Für <c>dotnet ef migrations add</c>; braucht keine Datenbank. Für <c>dotnet ef database update</c> die Verbindung über
/// <c>ConnectionStrings__Buchhaltung</c> setzen (nie im Repository ablegen).
/// </summary>
public sealed class DesignTimeFactory : IDesignTimeDbContextFactory<BuchhaltungDb>
{
    public BuchhaltungDb CreateDbContext(string[] args)
    {
        var verbindung = Environment.GetEnvironmentVariable("ConnectionStrings__Buchhaltung")
                         ?? "Server=localhost;Database=buchhaltung_design";
        var options = new DbContextOptionsBuilder<BuchhaltungDb>();
        DatenbankKonfiguration.MySql(options, verbindung);
        return new BuchhaltungDb(options.Options);
    }
}
