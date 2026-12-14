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
    public DbSet<Kontoauszug> Kontoauszuege => Set<Kontoauszug>();
    public DbSet<Bankumsatz> Bankumsaetze => Set<Bankumsatz>();
    public DbSet<DoubleOutRechnungseintrag> DoubleOutRechnungen => Set<DoubleOutRechnungseintrag>();
    public DbSet<DoubleOutZahlung> DoubleOutZahlungen => Set<DoubleOutZahlung>();
    public DbSet<DoubleOutImportlauf> DoubleOutImporte => Set<DoubleOutImportlauf>();
    public DbSet<Artikel> Artikel => Set<Artikel>();
    public DbSet<Lagerbewegung> Lagerbewegungen => Set<Lagerbewegung>();
    public DbSet<Anteilsvorlage> Anteilsvorlagen => Set<Anteilsvorlage>();
    public DbSet<Anteilsstichtag> Anteilsstichtage => Set<Anteilsstichtag>();
    public DbSet<Rechnungsversand> Rechnungsversand => Set<Rechnungsversand>();
    public DbSet<Postfachmail> Postfach => Set<Postfachmail>();
    public DbSet<Postfachanhang> Postfachanhaenge => Set<Postfachanhang>();
    public DbSet<Mahnung> Mahnungen => Set<Mahnung>();
    public DbSet<Fahrt> Fahrten => Set<Fahrt>();
    public DbSet<LaufendeFahrt> LaufendeFahrten => Set<LaufendeFahrt>();
    public DbSet<Frist> Fristen => Set<Frist>();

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
            e.HasOne<Rechnung>().WithMany().HasForeignKey(x => x.PauschalRechnungId).OnDelete(DeleteBehavior.Restrict);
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

        b.Entity<Anteilsvorlage>(e =>
        {
            e.ToTable("Anteilsvorlagen");
            e.Property(x => x.Bezeichnung).HasMaxLength(200);
            e.Property(x => x.Kategorie).HasMaxLength(60);
            e.Property(x => x.Art).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Prozent).HasPrecision(7, 4);
            e.Property(x => x.Gesamtkosten).HasPrecision(18, 2);
            e.Property(x => x.Fixbetrag).HasPrecision(18, 2);
            e.Property(x => x.Begruendung).HasMaxLength(500);
            e.Property(x => x.Zahlungsweg).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.AngelegtVon).HasMaxLength(100);
        });

        b.Entity<Anteilsstichtag>(e =>
        {
            e.ToTable("Anteilsstichtage");
            e.HasIndex(x => new { x.VorlageId, x.Stichtag }).IsUnique();
            e.Property(x => x.Grund).HasMaxLength(300);
            e.Property(x => x.Von).HasMaxLength(100);
            e.HasOne<Anteilsvorlage>().WithMany().HasForeignKey(x => x.VorlageId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Ausgabebuchung>().WithMany().HasForeignKey(x => x.AusgabeId).OnDelete(DeleteBehavior.Restrict);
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

        b.Entity<Kontoauszug>(e =>
        {
            e.ToTable("Kontoauszuege");
            e.Property(x => x.Dateiname).HasMaxLength(255);
            e.Property(x => x.Iban).HasMaxLength(34);
            e.Property(x => x.Anfangssaldo).HasPrecision(18, 2);
            e.Property(x => x.Endsaldo).HasPrecision(18, 2);
            e.Property(x => x.EingelesenVon).HasMaxLength(100);
            e.HasOne<Beleg>().WithMany().HasForeignKey(x => x.BelegId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Bankumsatz>(e =>
        {
            e.ToTable("Bankumsaetze");
            e.Property(x => x.Schluessel).HasMaxLength(100);
            e.HasIndex(x => x.Schluessel).IsUnique();
            e.Property(x => x.Iban).HasMaxLength(34);
            e.Property(x => x.Betrag).HasPrecision(18, 2);
            e.Property(x => x.Waehrung).HasMaxLength(3);
            e.Property(x => x.Gegenpartei).HasMaxLength(200);
            e.Property(x => x.GegenIban).HasMaxLength(34);
            e.Property(x => x.Verwendungszweck).HasMaxLength(1000);
            e.Property(x => x.Referenz).HasMaxLength(200);
            e.Property(x => x.Stand).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Zuordnung).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Bezug).HasMaxLength(300);
            e.Property(x => x.BestaetigtVon).HasMaxLength(100);
            e.HasIndex(x => x.Buchungsdatum);
            e.HasOne<Kontoauszug>().WithMany().HasForeignKey(x => x.KontoauszugId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Ausgabebuchung>().WithMany().HasForeignKey(x => x.AusgabeId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<DoubleOutRechnungseintrag>(e =>
        {
            e.ToTable("DoubleOutRechnungen");
            e.Property(x => x.Nummer).HasMaxLength(30);
            e.HasIndex(x => x.Nummer).IsUnique();
            e.Property(x => x.Art).HasMaxLength(40);
            e.Property(x => x.Kunde).HasMaxLength(200);
            e.Property(x => x.Land).HasMaxLength(2);
            e.Property(x => x.Uid).HasMaxLength(30);
            e.Property(x => x.Leistung).HasMaxLength(300);
            e.Property(x => x.Netto).HasPrecision(18, 2);
            e.Property(x => x.Umsatzsteuer).HasPrecision(18, 2);
            e.Property(x => x.Brutto).HasPrecision(18, 2);
            e.Property(x => x.Steuerfall).HasMaxLength(60);
            e.Property(x => x.Stand).HasMaxLength(40);
            e.Property(x => x.Pruefsumme).HasMaxLength(64);
            e.HasOne<Kunde>().WithMany().HasForeignKey(x => x.KundeId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Beleg>().WithMany().HasForeignKey(x => x.BelegId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Beleg>().WithMany().HasForeignKey(x => x.InhaltBelegId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<DoubleOutZahlung>(e =>
        {
            e.ToTable("DoubleOutZahlungen");
            e.Property(x => x.Nummer).HasMaxLength(30);
            e.HasIndex(x => x.Nummer);
            e.Property(x => x.Betrag).HasPrecision(18, 2);
            e.Property(x => x.Quelle).HasMaxLength(200);
            e.Property(x => x.AngelegtVon).HasMaxLength(100);
            e.Property(x => x.DoubleOutId).HasMaxLength(64);
            e.HasIndex(x => x.DoubleOutId);
        });

        b.Entity<DoubleOutImportlauf>(e =>
        {
            e.ToTable("DoubleOutImporte");
            e.Property(x => x.Dateiname).HasMaxLength(255);
            e.Property(x => x.Von).HasMaxLength(100);
            e.Property(x => x.Meldungen).HasMaxLength(8000);
        });

        b.Entity<Artikel>(e =>
        {
            e.ToTable("Artikel");
            e.Property(x => x.Nummer).HasMaxLength(20);
            e.HasIndex(x => x.Nummer).IsUnique();
            e.Property(x => x.Name).HasMaxLength(200);
            e.Property(x => x.Text).HasMaxLength(300);
            e.Property(x => x.Einheit).HasMaxLength(30);
            e.Property(x => x.Verkaufspreis).HasPrecision(18, 2);
            e.Property(x => x.Mindestbestand).HasPrecision(18, 2);
            e.Property(x => x.AngelegtVon).HasMaxLength(100);
        });

        b.Entity<Lagerbewegung>(e =>
        {
            e.ToTable("Lagerbewegungen");
            e.Property(x => x.Art).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Menge).HasPrecision(18, 2);
            e.Property(x => x.Einkaufswert).HasPrecision(18, 2);
            e.Property(x => x.Verkaufswert).HasPrecision(18, 2);
            e.Property(x => x.Text).HasMaxLength(300);
            e.Property(x => x.AngelegtVon).HasMaxLength(100);
            e.HasIndex(x => new { x.ArtikelId, x.Id });
            e.HasIndex(x => x.Datum);
            e.HasOne<Artikel>().WithMany().HasForeignKey(x => x.ArtikelId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Rechnung>().WithMany().HasForeignKey(x => x.RechnungId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Ausgabebuchung>().WithMany().HasForeignKey(x => x.AusgabeId).OnDelete(DeleteBehavior.Restrict);
        });
    

        b.Entity<Fahrt>(e =>
        {
            e.ToTable("Fahrten");
            e.Property(x => x.Von).HasMaxLength(200);
            e.Property(x => x.Nach).HasMaxLength(200);
            e.Property(x => x.Zweck).HasMaxLength(300);
            e.Property(x => x.Km).HasPrecision(8, 1);
            e.Property(x => x.KmBerechnet).HasPrecision(8, 1);
            e.Property(x => x.AngelegtVon).HasMaxLength(100);
            e.HasIndex(x => x.Datum);
            e.HasOne<Kunde>().WithMany().HasForeignKey(x => x.KundeId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Ausgabebuchung>().WithMany().HasForeignKey(x => x.AusgabeId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<LaufendeFahrt>(e =>
        {
            e.ToTable("LaufendeFahrten");
            e.Property(x => x.Benutzer).HasMaxLength(100);
            e.Property(x => x.StartAnschrift).HasMaxLength(200);
            e.Property(x => x.ZielAnschrift).HasMaxLength(200);
            e.Property(x => x.KmBerechnet).HasPrecision(8, 1);
            e.Property(x => x.Route).HasMaxLength(20);
            e.Property(x => x.Hinweis).HasMaxLength(500);
            e.HasIndex(x => x.Benutzer).IsUnique();
            e.Ignore(x => x.Angekommen);
        });

        b.Entity<Frist>(e =>
        {
            e.ToTable("Fristen");
            e.Property(x => x.Art).HasMaxLength(40);
            e.Property(x => x.Bezeichnung).HasMaxLength(200);
            e.Property(x => x.Betrag).HasPrecision(18, 2);
            e.Property(x => x.Notiz).HasMaxLength(500);
            e.Property(x => x.ErledigtVon).HasMaxLength(100);
            e.Property(x => x.AngelegtVon).HasMaxLength(100);
            e.HasIndex(x => x.Faellig);
            e.HasIndex(x => new { x.Jahr, x.Art });
        });

        b.Entity<Mahnung>(e =>
        {
            e.ToTable("Mahnungen");
            e.Property(x => x.StufeName).HasMaxLength(60);
            e.Property(x => x.Offen).HasPrecision(18, 2);
            e.Property(x => x.Weg).HasMaxLength(20);
            e.Property(x => x.An).HasMaxLength(254);
            e.Property(x => x.UmgeleitetAn).HasMaxLength(254);
            e.Property(x => x.Betreff).HasMaxLength(300);
            e.Property(x => x.Text).HasMaxLength(5000);
            e.Property(x => x.Fehler).HasMaxLength(1000);
            e.Property(x => x.Von).HasMaxLength(100);
            e.HasIndex(x => x.RechnungId);
            e.HasOne<Rechnung>().WithMany().HasForeignKey(x => x.RechnungId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Rechnungsversand>(e =>
        {
            e.ToTable("Rechnungsversand");
            e.Property(x => x.An).HasMaxLength(254);
            e.Property(x => x.UmgeleitetAn).HasMaxLength(254);
            e.Property(x => x.Betreff).HasMaxLength(300);
            e.Property(x => x.Text).HasMaxLength(5000);
            e.Property(x => x.PdfPruefsumme).HasMaxLength(64);
            e.Property(x => x.Fehler).HasMaxLength(1000);
            e.Property(x => x.Von).HasMaxLength(100);
            e.HasIndex(x => x.RechnungId);
            e.HasOne<Rechnung>().WithMany().HasForeignKey(x => x.RechnungId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Postfachmail>(e =>
        {
            e.ToTable("Postfach");
            e.Property(x => x.MessageId).HasMaxLength(300);
            e.HasIndex(x => x.MessageId).IsUnique();
            e.Property(x => x.Von).HasMaxLength(254);
            e.Property(x => x.VonName).HasMaxLength(200);
            e.Property(x => x.Betreff).HasMaxLength(300);
            e.Property(x => x.Auszug).HasMaxLength(500);
            e.Property(x => x.AndereAnhaenge).HasMaxLength(500);
            e.Property(x => x.Stand).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Notiz).HasMaxLength(300);
            e.Property(x => x.ErledigtVon).HasMaxLength(100);
            e.HasIndex(x => new { x.Stand, x.EingangUtc });
            e.HasMany(x => x.Anhaenge).WithOne().HasForeignKey(x => x.PostfachmailId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Postfachanhang>(e =>
        {
            e.ToTable("Postfachanhaenge");
            e.Property(x => x.Dateiname).HasMaxLength(255);
            e.Property(x => x.Typ).HasMaxLength(60);
            e.Property(x => x.Datei).HasMaxLength(300);
            e.HasIndex(x => x.Datei).IsUnique();
            e.Property(x => x.Pruefsumme).HasMaxLength(64);
            e.HasIndex(x => x.Pruefsumme);
            e.HasOne<Ausgabebuchung>().WithMany().HasForeignKey(x => x.AusgabeId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
