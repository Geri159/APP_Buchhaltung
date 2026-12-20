using Buchhaltung.Data;
using Buchhaltung.Data.Dienste;
using Buchhaltung.Data.Entities;
using Buchhaltung.Engine.Rechnungen;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Buchhaltung.Tests.Data;

public sealed class KundenauswertungDienstTests : IDisposable
{
    private sealed class Uhr(DateTimeOffset jetzt) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => jetzt;
    }

    private readonly SqliteConnection _verbindung = new("DataSource=:memory:");
    private readonly BuchhaltungDb _db;
    private readonly KundenauswertungDienst _dienst;

    public KundenauswertungDienstTests()
    {
        _verbindung.Open();
        _db = new BuchhaltungDb(new DbContextOptionsBuilder<BuchhaltungDb>().UseSqlite(_verbindung).Options);
        _db.Database.EnsureCreated();
        var uhr = new Uhr(new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero));
        var einst = new EinstellungDienst(_db, uhr);
        _dienst = new KundenauswertungDienst(_db, new EinnahmenDienst(_db, uhr, einst), new ArbeitszeitDienst(_db, uhr, einst));
    }

    public void Dispose()
    {
        _db.Dispose();
        _verbindung.Dispose();
    }

    [Fact]
    public async Task Fuehrt_eigene_und_DoubleOut_Rechnungen_beim_Kunden_zusammen()
    {
        var t = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var verein = new Kunde { Name = "Dartclub Gmunden", Stundensatz = 60m, AusDoubleOut = true, AngelegtAmUtc = t };
        _db.Kunden.Add(verein);
        await _db.SaveChangesAsync();
        var eigene = new Rechnung { Art = Rechnungsart.Rechnung, Stand = Rechnungsstand.Ausgestellt, Nummer = "RE-2026-0001", KundeId = verein.Id,
            Rechnungsdatum = new DateOnly(2026, 3, 1), Faellig = new DateOnly(2026, 3, 15), Betrag = 600m, Inhalt = "{}", AngelegtAmUtc = t };
        _db.Rechnungen.Add(eigene);
        // Alte DoubleOut-Rechnung ohne gemerkte Kunden-Nummer: Zuordnung über den Namen.
        _db.DoubleOutRechnungen.Add(new DoubleOutRechnungseintrag { Nummer = "DO-1", Art = "Rechnung", Datum = new DateOnly(2026, 6, 1), Kunde = "DARTCLUB GMUNDEN",
            Land = "AT", Leistung = "Abo", Brutto = 7200m, Netto = 7200m, Steuerfall = "Kleinunternehmer", Stand = "bezahlt", ImportiertAmUtc = t, AktualisiertAmUtc = t });
        _db.DoubleOutZahlungen.Add(new DoubleOutZahlung { Nummer = "DO-1", Datum = new DateOnly(2026, 6, 10), Betrag = 7200m, Quelle = "Bank", AngelegtAmUtc = t, AngelegtVon = "Geri" });
        await _db.SaveChangesAsync();
        _db.Rechnungszahlungen.Add(new Rechnungszahlung { RechnungId = eigene.Id, Datum = new DateOnly(2026, 3, 10), Betrag = 600m, Quelle = "Bank", AngelegtAmUtc = t, AngelegtVon = "Geri" });
        _db.Zeiteintraege.Add(new Zeiteintrag { KundeId = verein.Id, Taetigkeit = "Liga", Datum = new DateOnly(2026, 2, 1), StartUtc = t, EndeUtc = t.AddHours(10),
            Minuten = 600, RechnungId = eigene.Id, AngelegtAmUtc = t });
        await _db.SaveChangesAsync();

        var r = await _dienst.JahrAsync(2026);
        var z = Assert.Single(r.Zeilen);
        Assert.Equal(("Dartclub Gmunden", 7800m, 2, 7800m), (z.Kunde, z.Gestellt, z.Rechnungen, z.Zugeflossen));
        Assert.Equal(780m, z.EffektiverStundensatz);
        Assert.Equal(60m, z.Stundensatz);
    }
}
