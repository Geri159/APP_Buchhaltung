using Buchhaltung.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace Buchhaltung.Data;

/// <summary>Datenbank der Buchhaltung. Zugriff nur über EF Core.</summary>
public sealed class BuchhaltungDb(DbContextOptions<BuchhaltungDb> options) : DbContext(options)
{
    public const string Migrationstabelle = "__Migrationen";

    public DbSet<GrenzwertEintrag> Grenzwerte => Set<GrenzwertEintrag>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<GrenzwertEintrag>(e =>
        {
            e.ToTable("Grenzwerte");
            e.Property(x => x.Art).HasConversion<string>().HasMaxLength(60);
            e.Property(x => x.Wert).HasPrecision(18, 4);
            e.Property(x => x.Quelle).HasMaxLength(300);
            e.Property(x => x.AngelegtVon).HasMaxLength(100);
            e.HasIndex(x => new { x.Jahr, x.Art });
            e.HasOne<GrenzwertEintrag>().WithMany().HasForeignKey(x => x.ErsetztDurchId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
