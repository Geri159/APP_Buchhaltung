using Buchhaltung.Data;
using Buchhaltung.Data.Dienste;
using Buchhaltung.Data.Vorlagen;
using Buchhaltung.Engine.Grenzwerte;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Buchhaltung.Tests.Data;

public sealed class GrenzwertDienstTests : IDisposable
{
    private readonly SqliteConnection _verbindung = new("DataSource=:memory:");
    private readonly BuchhaltungDb _db;
    private readonly GrenzwertDienst _dienst;

    public GrenzwertDienstTests()
    {
        _verbindung.Open();
        _db = new BuchhaltungDb(new DbContextOptionsBuilder<BuchhaltungDb>().UseSqlite(_verbindung).Options);
        _db.Database.EnsureCreated();
        _dienst = new GrenzwertDienst(_db, TimeProvider.System);
    }

    public void Dispose()
    {
        _db.Dispose();
        _verbindung.Dispose();
    }

    [Fact]
    public void Vorlage_enthaelt_jede_Art_genau_einmal()
    {
        var vorlage = Vorlage.Grenzwerte();
        Assert.Equal(Enum.GetValues<GrenzwertArt>().Order(), vorlage.Where(v => v.Jahr is null).Select(v => v.Art).Order());
        // Werte für ein bestimmtes Jahr höchstens einmal je Art und Jahr.
        Assert.DoesNotContain(vorlage.Where(v => v.Jahr is not null).GroupBy(v => (v.Art, v.Jahr)), g => g.Count() > 1);
    }

    [Fact]
    public async Task Bekannter_Wert_eines_Jahres_aus_der_Vorlage_gilt_statt_des_Vorjahreswerts()
    {
        await _dienst.JahrAnlegenAsync(2026, "Geri");
        await _dienst.JahrAnlegenAsync(2027, "Geri");
        var j2026 = await _dienst.LadenAsync(2026);
        var j2027 = await _dienst.LadenAsync(2027);
        Assert.Equal(13539m, j2026![GrenzwertArt.EstStufe1Bis]);
        Assert.Equal(13846m, j2027![GrenzwertArt.EstStufe1Bis]);
        Assert.False(j2027.IstBestaetigt(GrenzwertArt.EstStufe1Bis));
        var eintrag = (await _dienst.GueltigeAsync(2027)).Single(e => e.Art == GrenzwertArt.EstStufe1Bis);
        Assert.StartsWith("Vorlage:", eintrag.Quelle);
        // Ohne eigenen Jahreswert bleibt es beim Vorjahr.
        Assert.Equal("Vorjahr 2026", (await _dienst.GueltigeAsync(2027)).Single(e => e.Art == GrenzwertArt.GwgGrenze).Quelle);
    }

    [Fact]
    public async Task Erstes_Jahr_wird_aus_der_Vorlage_angelegt_und_ist_unbestaetigt()
    {
        var neu = await _dienst.JahrAnlegenAsync(2027, "Geri");
        var jahr = await _dienst.LadenAsync(2027);

        Assert.Equal(Enum.GetValues<GrenzwertArt>().Length, neu);
        Assert.NotNull(jahr);
        Assert.Equal(55000m, jahr[GrenzwertArt.Kleinunternehmergrenze]);
        Assert.Equal(Enum.GetValues<GrenzwertArt>().Length, jahr.Unbestaetigt.Count);
    }

    [Fact]
    public async Task Jahr_ein_zweites_Mal_anlegen_aendert_nichts()
    {
        await _dienst.JahrAnlegenAsync(2027, "Geri");
        Assert.Equal(0, await _dienst.JahrAnlegenAsync(2027, "Geri"));
        Assert.Equal(Enum.GetValues<GrenzwertArt>().Length, await _db.Grenzwerte.CountAsync());
    }

    [Fact]
    public async Task Bestaetigen_legt_eine_neue_Fassung_an_und_die_alte_bleibt_erhalten()
    {
        await _dienst.JahrAnlegenAsync(2027, "Geri");
        await _dienst.BestaetigenAsync(2027, GrenzwertArt.SvsVersicherungsgrenze, 6750.00m, "Geri", "SVS-Schreiben");

        var jahr = await _dienst.LadenAsync(2027);
        var verlauf = await _dienst.VerlaufAsync(2027, GrenzwertArt.SvsVersicherungsgrenze);

        Assert.Equal(6750.00m, jahr![GrenzwertArt.SvsVersicherungsgrenze]);
        Assert.True(jahr.IstBestaetigt(GrenzwertArt.SvsVersicherungsgrenze));
        Assert.Equal(2, verlauf.Count);
        Assert.Equal(6613.20m, verlauf[0].Wert);
        Assert.Equal(verlauf[1].Id, verlauf[0].ErsetztDurchId);
        Assert.Null(verlauf[1].ErsetztDurchId);
    }

    [Fact]
    public async Task Folgejahr_uebernimmt_bestaetigte_Werte_als_neue_Vorschlaege()
    {
        await _dienst.JahrAnlegenAsync(2027, "Geri");
        await _dienst.BestaetigenAsync(2027, GrenzwertArt.SvsVersicherungsgrenze, 6750.00m, "Geri", null);

        await _dienst.JahrAnlegenAsync(2028, "Geri");
        var jahr2028 = await _dienst.LadenAsync(2028);

        Assert.Equal(6750.00m, jahr2028![GrenzwertArt.SvsVersicherungsgrenze]);
        Assert.False(jahr2028.IstBestaetigt(GrenzwertArt.SvsVersicherungsgrenze));
    }

    [Fact]
    public async Task Bestaetigen_ohne_angelegtes_Jahr_ist_ein_Fehler() =>
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _dienst.BestaetigenAsync(2030, GrenzwertArt.GwgGrenze, 1000m, "Geri", null));

    [Fact]
    public async Task Protokoll_zeigt_Anlegen_Bestaetigen_und_Aendern()
    {
        await _dienst.JahrAnlegenAsync(2027, "Geri");
        await _dienst.BestaetigenAsync(2027, GrenzwertArt.GwgGrenze, 1000m, "Geri", null);
        await _dienst.BestaetigenAsync(2027, GrenzwertArt.SvsVersicherungsgrenze, 6800m, "Geri", "SVS-Schreiben");

        var p = await _dienst.ProtokollAsync(2027);

        Assert.Contains(p, a => a.Art == GrenzwertArt.GwgGrenze && a.Aenderung == Grenzwertaenderungsart.Bestaetigt);
        Assert.Contains(p, a => a.Art == GrenzwertArt.SvsVersicherungsgrenze && a.Aenderung == Grenzwertaenderungsart.Geaendert && a.Alt == 6613.20m && a.Neu == 6800m);
        Assert.Equal(Enum.GetValues<GrenzwertArt>().Length, p.Count(a => a.Aenderung == Grenzwertaenderungsart.Angelegt));
        Assert.Equal([2027], await _dienst.JahreAsync());
        Assert.Contains(await _db.Protokoll.ToListAsync(), e => e.Bereich == "Grenzwert" && e.Aktion == "geändert");
    }

    [Fact]
    public async Task Unsinnige_Werte_und_gelb_ueber_rot_werden_abgelehnt()
    {
        await _dienst.JahrAnlegenAsync(2027, "Geri");

        await Assert.ThrowsAsync<InvalidOperationException>(() => _dienst.BestaetigenAsync(2027, GrenzwertArt.GwgGrenze, 0m, "Geri", null));
        await Assert.ThrowsAsync<InvalidOperationException>(() => _dienst.BestaetigenAsync(2027, GrenzwertArt.Basispauschalierung, 120m, "Geri", null));
        await Assert.ThrowsAsync<InvalidOperationException>(() => _dienst.BestaetigenAsync(2027, GrenzwertArt.AmpelGelbProzent, 95m, "Geri", null));
        await _dienst.BestaetigenAsync(2027, GrenzwertArt.AmpelGelbProzent, 80m, "Geri", null);
        Assert.Equal(80m, (await _dienst.LadenAsync(2027))![GrenzwertArt.AmpelGelbProzent]);
    }

    [Fact]
    public async Task Doppelt_angelegtes_Jahr_wird_beim_Laden_zusammengefuehrt()
    {
        // Früher konnten Menü und Seite ein Jahr gleichzeitig anlegen; dann gab es jeden Wert zweimal.
        await _dienst.JahrAnlegenAsync(2026, "System");
        foreach (var e in await _db.Grenzwerte.AsNoTracking().ToListAsync())
            _db.Grenzwerte.Add(new Buchhaltung.Data.Entities.GrenzwertEintrag
            {
                Jahr = e.Jahr, Art = e.Art, Wert = e.Wert, Quelle = e.Quelle, AngelegtAmUtc = e.AngelegtAmUtc, AngelegtVon = e.AngelegtVon,
            });
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();

        var jahr = await _dienst.LadenAsync(2026);
        Assert.NotNull(jahr);
        Assert.Equal(Enum.GetValues<GrenzwertArt>().Length, (await _dienst.GueltigeAsync(2026)).Count);
        await _dienst.BestaetigenAsync(2026, GrenzwertArt.GwgGrenze, 1000m, "Geri", null);
        Assert.NotEmpty(await _dienst.ProtokollAsync(2026));
        Assert.Equal(0, await _dienst.JahrAnlegenAsync(2026, "System"));
    }

    [Fact]
    public async Task Gleichzeitiges_Anlegen_legt_jedes_Jahr_nur_einmal_an()
    {
        var pfad = Path.Combine(Path.GetTempPath(), $"grenzwerte-{Guid.NewGuid():N}.db");
        try
        {
            BuchhaltungDb Neu() => new(new DbContextOptionsBuilder<BuchhaltungDb>().UseSqlite($"Data Source={pfad};Pooling=False").Options);
            await using (var db = Neu()) await db.Database.EnsureCreatedAsync();
            await Task.WhenAll(Enumerable.Range(0, 4).Select(async _ =>
            {
                await using var db = Neu();
                await new GrenzwertDienst(db, TimeProvider.System).JahrAnlegenAsync(2028, "System");
            }));
            await using var pruef = Neu();
            Assert.Equal(Enum.GetValues<GrenzwertArt>().Length, await pruef.Grenzwerte.CountAsync(e => e.Jahr == 2028));
        }
        finally { File.Delete(pfad); }
    }
}
