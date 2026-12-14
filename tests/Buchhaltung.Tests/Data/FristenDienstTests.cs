using Buchhaltung.Data;
using Buchhaltung.Data.Dienste;
using Buchhaltung.Engine.Fristen;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Buchhaltung.Tests.Data;

public sealed class FristenDienstTests : IDisposable
{
    private sealed class Uhr(DateTimeOffset jetzt) : TimeProvider
    {
        public DateTimeOffset Jetzt { get; set; } = jetzt;
        public override DateTimeOffset GetUtcNow() => Jetzt;
    }

    private sealed class Postausgang : IMailVersand
    {
        public List<MailNachricht> Gesendet { get; } = [];
        public Task<Versandergebnis> SendenAsync(MailNachricht nachricht, CancellationToken ct = default)
        {
            Gesendet.Add(nachricht);
            return Task.FromResult(new Versandergebnis(null));
        }
    }

    private readonly SqliteConnection _verbindung = new("DataSource=:memory:");
    private readonly BuchhaltungDb _db;
    private readonly Uhr _uhr = new(new DateTimeOffset(2026, 8, 22, 10, 0, 0, TimeSpan.Zero));
    private readonly FristenDienst _fristen;

    public FristenDienstTests()
    {
        _verbindung.Open();
        _db = new BuchhaltungDb(new DbContextOptionsBuilder<BuchhaltungDb>().UseSqlite(_verbindung).Options);
        _db.Database.EnsureCreated();
        _fristen = new FristenDienst(_db, _uhr, new EinstellungDienst(_db, _uhr));
    }

    /// <summary>Jahr am 2. Jänner anlegen, damit keine Frist „vor Beginn“ liegt; danach wieder 22.08.2026.</summary>
    private async Task AmJahresanfangAnlegen(int jahr = 2026)
    {
        var jetzt = _uhr.Jetzt;
        _uhr.Jetzt = new DateTimeOffset(jahr, 1, 2, 10, 0, 0, TimeSpan.Zero);
        await _fristen.JahrAnlegenAsync(jahr, "Geri");
        _uhr.Jetzt = jetzt;
    }

    public void Dispose()
    {
        _db.Dispose();
        _verbindung.Dispose();
    }

    [Fact]
    public async Task Jahr_bekommt_die_Vorschlaege_aus_der_Vorlage_nur_einmal()
    {
        await AmJahresanfangAnlegen();
        var z = await _fristen.JahrAsync(2026, "Geri");
        Assert.Equal(10, z.Count);
        Assert.Equal(0, await _fristen.JahrAnlegenAsync(2026, "Geri"));
        Assert.Contains(z, x => x.Frist.Bezeichnung == "Einkommensteuererklärung 2025 über FinanzOnline" && x.Frist.Faellig == new DateOnly(2026, 6, 30));
        // 15.02.2026 ist Sonntag → Montag 16.02.
        var vz1 = z.Single(x => x.Frist.Art == "EstVz1");
        Assert.Equal(new DateOnly(2026, 2, 16), vz1.Frist.Faellig);
        Assert.NotNull(vz1.Verschiebung);
        Assert.Equal(Fristlage.Ueberfaellig, z.Single(x => x.Frist.Art == "EstVz3").Lage); // 17.08.
        Assert.Equal(Fristlage.Bald, z.Single(x => x.Frist.Art == "SvsQ3").Lage);       // 31.08.
    }

    [Fact]
    public async Task Erledigen_aendern_und_verwerfen_stehen_im_Protokoll()
    {
        await AmJahresanfangAnlegen();
        var z = await _fristen.JahrAsync(2026, "Geri");
        var svs = z.Single(x => x.Frist.Art == "SvsQ3").Frist.Id;
        await _fristen.AendernAsync(svs, new DateOnly(2026, 8, 31), 155.40m, "laut Vorschreibung", "Geri");
        await _fristen.ErledigtSetzenAsync(svs, true, "Geri");
        var vz = z.Single(x => x.Frist.Art == "EstVz3").Frist.Id;
        await _fristen.VerwerfenAsync(vz, "Geri");
        var neu = await _fristen.JahrAsync(2026, "Geri");
        Assert.Equal(9, neu.Count);
        var s = neu.Single(x => x.Frist.Id == svs);
        Assert.Equal((Fristlage.Erledigt, 155.40m, "Geri"), (s.Lage, s.Frist.Betrag!.Value, s.Frist.ErledigtVon!));
        var p = await _db.Protokoll.Where(x => x.Bereich == "Frist").Select(x => x.Aktion).ToListAsync();
        Assert.Contains("geändert", p);
        Assert.Contains("erledigt", p);
        Assert.Contains("verworfen", p);
        Assert.Equal((0, 6), await FristenDienst.AnzahlAsync(_db, new DateOnly(2026, 8, 22), 14)); // Feb–Jun nicht erledigt, VZ 3 verworfen
    }

    [Fact]
    public async Task Eigene_Frist_und_Demnaechst()
    {
        await AmJahresanfangAnlegen();
        foreach (var f in await _db.Fristen.Where(f => f.Faellig < new DateOnly(2026, 8, 1)).ToListAsync()) await _fristen.ErledigtSetzenAsync(f.Id, true, "Geri");
        await _fristen.EigeneAnlegenAsync("Kfz-Versicherung", new DateOnly(2026, 9, 1), 320m, null, "Geri");
        var d = await _fristen.DemnaechstAsync("Geri");
        Assert.Equal(["EstVz3", "SvsQ3", FristenDienst.Eigene], d.Select(x => x.Frist.Art));
        Assert.Equal((2, 1), await FristenDienst.AnzahlAsync(_db, new DateOnly(2026, 8, 22), 14));
        await Assert.ThrowsAsync<InvalidOperationException>(() => _fristen.EigeneAnlegenAsync(" ", new DateOnly(2026, 9, 1), null, null, "Geri"));
    }

    [Fact]
    public async Task Erinnerung_per_Mail_nur_mit_Adresse_und_je_Frist_einmal()
    {
        var post = new Postausgang();
        await AmJahresanfangAnlegen();
        Assert.Equal(0, await _fristen.ErinnernAsync(post));
        await _fristen.ErinnerungSetzenAsync(new Fristerinnerung(14, "geri@example.at"), "Geri");
        Assert.Equal(2, await _fristen.ErinnernAsync(post)); // EstVz3 (17.08., eine Woche zurück) und SvsQ3
        var m = Assert.Single(post.Gesendet);
        Assert.Equal("geri@example.at", m.An);
        Assert.Contains("SVS-Beiträge 3. Quartal 2026", m.Text);
        Assert.Equal(0, await _fristen.ErinnernAsync(post));
        await Assert.ThrowsAsync<InvalidOperationException>(() => _fristen.ErinnerungSetzenAsync(new Fristerinnerung(14, "kein-mail"), "Geri"));
    }

    [Fact]
    public async Task Fristen_vor_dem_Anlegen_werden_nicht_angemahnt()
    {
        var z = await _fristen.JahrAsync(2026, "Geri"); // angelegt am 22.08.2026
        Assert.Equal(Fristlage.Vergangen, z.Single(x => x.Frist.Art == "EstVz3").Lage);
        Assert.Equal(Fristlage.Bald, z.Single(x => x.Frist.Art == "SvsQ3").Lage);
        Assert.Equal((1, 0), await FristenDienst.AnzahlAsync(_db, new DateOnly(2026, 8, 22), 14));
    }

    [Fact]
    public async Task Ics_enthaelt_offene_Fristen()
    {
        var ics = await _fristen.IcsAsync("Geri");
        Assert.Contains("SUMMARY:SVS-Beiträge 4. Quartal 2026", ics);
        Assert.Contains("SUMMARY:SVS-Beiträge 1. Quartal 2027", ics);
    }
}
