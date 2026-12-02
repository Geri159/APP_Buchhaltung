using Buchhaltung.Data.Entities;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Buchhaltung.Data;

/// <summary>Datenbank der Buchhaltung. Zugriff nur über EF Core. Die Benutzer (Identity) liegen in den Tabellen <c>Benutzer*</c>.</summary>
public sealed class BuchhaltungDb(DbContextOptions<BuchhaltungDb> options) : IdentityDbContext<Benutzer>(options)
{
    public const string Migrationstabelle = "__Migrationen";

    public DbSet<GrenzwertEintrag> Grenzwerte => Set<GrenzwertEintrag>();
    public DbSet<Kunde> Kunden => Set<Kunde>();
    public DbSet<Rechnung> Rechnungen => Set<Rechnung>();
    public DbSet<Rechnungszahlung> Rechnungszahlungen => Set<Rechnungszahlung>();
    public DbSet<Zeiteintrag> Zeiteintraege => Set<Zeiteintrag>();
    public DbSet<Protokolleintrag> Protokoll => Set<Protokolleintrag>();
    public DbSet<Einstellung> Einstellungen => Set<Einstellung>();
    public DbSet<Bild> Bilder => Set<Bild>();
    public DbSet<Beleg> Belege => Set<Beleg>();
    public DbSet<Ausgabebuchung> Ausgaben => Set<Ausgabebuchung>();
    public DbSet<Anlagegut> Anlagen => Set<Anlagegut>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);
        b.Entity<Benutzer>(e =>
        {
            e.ToTable("Benutzer");
            e.Property(x => x.Anzeigename).HasMaxLength(100);
        });
        b.Entity<Microsoft.AspNetCore.Identity.IdentityRole>().ToTable("BenutzerRollen");
        b.Entity<Microsoft.AspNetCore.Identity.IdentityUserRole<string>>().ToTable("BenutzerRollenZuordnung");
        b.Entity<Microsoft.AspNetCore.Identity.IdentityUserClaim<string>>().ToTable("BenutzerClaims");
        b.Entity<Microsoft.AspNetCore.Identity.IdentityRoleClaim<string>>().ToTable("BenutzerRollenClaims");
        b.Entity<Microsoft.AspNetCore.Identity.IdentityUserLogin<string>>().ToTable("BenutzerLogins");
        // Hier liegen Authenticator-Schlüssel und Wiederherstellungscodes.
        b.Entity<Microsoft.AspNetCore.Identity.IdentityUserToken<string>>().ToTable("BenutzerTokens");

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

        b.Entity<Kunde>(e =>
        {
            e.ToTable("Kunden");
            e.Property(x => x.Name).HasMaxLength(200);
            e.Property(x => x.Strasse).HasMaxLength(200);
            e.Property(x => x.Plz).HasMaxLength(20);
            e.Property(x => x.Ort).HasMaxLength(100);
            e.Property(x => x.Land).HasMaxLength(2);
            e.Property(x => x.Uid).HasMaxLength(30);
            e.Property(x => x.Email).HasMaxLength(200);
            e.Property(x => x.Stundensatz).HasPrecision(18, 2);
            e.HasIndex(x => x.Name);
        });

        b.Entity<Rechnung>(e =>
        {
            e.ToTable("Rechnungen");
            e.Property(x => x.Art).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Stand).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Nummer).HasMaxLength(30);
            e.HasIndex(x => x.Nummer).IsUnique();
            e.Property(x => x.Betrag).HasPrecision(18, 2);
            e.Property(x => x.Pruefsumme).HasMaxLength(64);
            e.Property(x => x.PdfDatei).HasMaxLength(300);
            e.Property(x => x.PdfPruefsumme).HasMaxLength(64);
            e.Property(x => x.AusgestelltVon).HasMaxLength(100);
            e.HasOne<Kunde>().WithMany().HasForeignKey(x => x.KundeId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Rechnung>().WithMany().HasForeignKey(x => x.BezugId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Zahlungen).WithOne().HasForeignKey(x => x.RechnungId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Rechnungszahlung>(e =>
        {
            e.ToTable("Rechnungszahlungen");
            e.Property(x => x.Betrag).HasPrecision(18, 2);
            e.Property(x => x.Quelle).HasMaxLength(200);
            e.Property(x => x.AngelegtVon).HasMaxLength(100);
        });

        b.Entity<Zeiteintrag>(e =>
        {
            e.ToTable("Zeiteintraege");
            e.Property(x => x.Taetigkeit).HasMaxLength(300);
            e.Property(x => x.DoubleOutRechnung).HasMaxLength(30);
            e.HasIndex(x => x.Datum);
            e.HasOne<Kunde>().WithMany().HasForeignKey(x => x.KundeId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Rechnung>().WithMany().HasForeignKey(x => x.RechnungId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Protokolleintrag>(e =>
        {
            e.ToTable("Protokoll");
            e.Property(x => x.Von).HasMaxLength(100);
            e.Property(x => x.Bereich).HasMaxLength(40);
            e.Property(x => x.Schluessel).HasMaxLength(60);
            e.Property(x => x.Aktion).HasMaxLength(60);
            e.Property(x => x.Text).HasMaxLength(2000);
            e.HasIndex(x => new { x.Bereich, x.Schluessel });
        });

        b.Entity<Einstellung>(e =>
        {
            e.ToTable("Einstellungen");
            e.HasKey(x => x.Schluessel);
            e.Property(x => x.Schluessel).HasMaxLength(60);
            e.Property(x => x.Wert).HasMaxLength(8000);
        });

        b.Entity<Bild>(e =>
        {
            e.ToTable("Bilder");
            e.HasKey(x => x.Schluessel);
            e.Property(x => x.Schluessel).HasMaxLength(60);
            e.Property(x => x.Typ).HasMaxLength(40);
            e.Property(x => x.Pruefsumme).HasMaxLength(64);
        });

        b.Entity<Beleg>(e =>
        {
            e.ToTable("Belege");
            e.Property(x => x.Datei).HasMaxLength(300);
            e.HasIndex(x => x.Datei).IsUnique();
            e.Property(x => x.Dateiname).HasMaxLength(255);
            e.Property(x => x.Typ).HasMaxLength(60);
            e.Property(x => x.Pruefsumme).HasMaxLength(64);
            e.HasIndex(x => x.Pruefsumme);
            e.Property(x => x.HochgeladenVon).HasMaxLength(100);
        });

        b.Entity<Ausgabebuchung>(e =>
        {
            e.ToTable("Ausgaben");
            e.Property(x => x.Text).HasMaxLength(300);
            e.Property(x => x.Kategorie).HasMaxLength(60);
            e.Property(x => x.Betrag).HasPrecision(18, 2);
            e.Property(x => x.Zahlungsweg).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Bankschluessel).HasMaxLength(100);
            e.Property(x => x.Notiz).HasMaxLength(1000);
            e.Property(x => x.AngelegtVon).HasMaxLength(100);
            e.HasIndex(x => x.Bezahlt);
            e.HasOne<Beleg>().WithMany().HasForeignKey(x => x.BelegId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Anlagegut>().WithMany().HasForeignKey(x => x.AnlageId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Ausgabebuchung>().WithMany().HasForeignKey(x => x.GegenbuchungZuId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Anlagegut>(e =>
        {
            e.ToTable("Anlagen");
            e.Property(x => x.Nummer).HasMaxLength(20);
            e.HasIndex(x => x.Nummer).IsUnique();
            e.Property(x => x.Bezeichnung).HasMaxLength(300);
            e.Property(x => x.Anschaffungskosten).HasPrecision(18, 2);
            e.Property(x => x.AusscheidenGrund).HasMaxLength(300);
            e.Property(x => x.AngelegtVon).HasMaxLength(100);
            e.HasOne<Beleg>().WithMany().HasForeignKey(x => x.BelegId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
