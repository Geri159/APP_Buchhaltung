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
        Assert.Equal(Enum.GetValues<GrenzwertArt>().Order(), vorlage.Select(v => v.Art).Order());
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
}
