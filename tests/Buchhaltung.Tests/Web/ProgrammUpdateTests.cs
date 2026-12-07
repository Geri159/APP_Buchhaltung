using Buchhaltung.Web.Dienste;
using Microsoft.Extensions.Configuration;

namespace Buchhaltung.Tests.Web;

public sealed class ProgrammUpdateTests : IDisposable
{
    private readonly string _wurzel = Directory.CreateTempSubdirectory("buchhaltung-update-").FullName;
    private string Bereit => Path.Combine(_wurzel, "bereit");
    private string Auftraege => Path.Combine(_wurzel, "update-auftrag");
    private string Stand => Path.Combine(_wurzel, "stand");

    public void Dispose() => Directory.Delete(_wurzel, recursive: true);

    private sealed class Uhr(DateTimeOffset jetzt) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => jetzt;
    }

    private ProgrammUpdate Dienst() => new(
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Update:Bereit"] = Bereit, ["Update:Auftraege"] = Auftraege, ["Update:Stand"] = Stand,
        }).Build(),
        new Uhr(new DateTimeOffset(2026, 12, 7, 10, 0, 0, TimeSpan.Zero)));

    private void VersionBereitlegen(string version)
    {
        Directory.CreateDirectory(Bereit);
        File.WriteAllText(Path.Combine(Bereit, "Buchhaltung.Web.dll"), "x");
        File.WriteAllText(Path.Combine(Bereit, ProgrammUpdate.Versionsdatei), version + "\n");
    }

    [Fact]
    public void Ohne_Auftragsordner_ist_das_Update_nicht_eingerichtet()
    {
        var lage = Dienst().Lesen();
        Assert.False(lage.Eingerichtet);
        Assert.Null(lage.Bereit);
        Assert.False(lage.NeuBereit);
        Assert.Throws<InvalidOperationException>(() => Dienst().Anstossen("Geri"));
    }

    [Fact]
    public void Bereitliegende_Version_wird_erkannt_und_Auftrag_abgelegt()
    {
        Directory.CreateDirectory(Auftraege);
        VersionBereitlegen("9.9.9+abcdef1234567");
        var dienst = Dienst();

        var lage = dienst.Lesen();
        Assert.True(lage.Eingerichtet);
        Assert.Equal("9.9.9+abcdef1234567", lage.Bereit?.Version);
        Assert.True(lage.NeuBereit);
        Assert.False(lage.Unterwegs);

        dienst.Anstossen("Geri");
        var auftrag = Assert.Single(Directory.GetFiles(Auftraege, "*.auftrag"));
        Assert.EndsWith("20261207-100000.auftrag", auftrag);
        Assert.True(dienst.Lesen().Unterwegs);
        // Zweiter Auftrag, solange der erste nicht abgeholt ist: abgelehnt.
        Assert.Throws<InvalidOperationException>(() => dienst.Anstossen("Geri"));
    }

    [Fact]
    public void Ohne_bereite_Version_kein_Auftrag()
    {
        Directory.CreateDirectory(Auftraege);
        Assert.Throws<InvalidOperationException>(() => Dienst().Anstossen("Geri"));
        Assert.Empty(Directory.GetFiles(Auftraege));
    }

    [Fact]
    public void Stand_und_Protokoll_des_Skripts_werden_gelesen()
    {
        Directory.CreateDirectory(Auftraege);
        Directory.CreateDirectory(Stand);
        File.WriteAllText(Path.Combine(Stand, "status.json"),
            """{"zustand":"fehler","version":"0.3.0","vorher":"0.2.0+abc","beginn":"2026-12-07T10:39:44Z","ende":"2026-12-07T10:39:50Z","meldung":"Die neue Version startet nicht."}""");
        File.WriteAllText(Path.Combine(Stand, "protokoll.txt"), "== Sicherung ==\nok\n");

        var lage = Dienst().Lesen();
        Assert.NotNull(lage.Letzter);
        Assert.True(lage.Letzter.Fehler);
        Assert.False(lage.Letzter.Laeuft);
        Assert.Equal(new DateTime(2026, 12, 7, 10, 39, 44, DateTimeKind.Utc), lage.Letzter.BeginnUtc);
        Assert.Equal(new DateTime(2026, 12, 7, 10, 39, 50), lage.Letzter.EndeUtc);
        Assert.Equal("Die neue Version startet nicht.", lage.Letzter.Meldung);
        Assert.Contains("Sicherung", lage.Protokoll);
    }

    [Fact]
    public void Laufendes_Update_gilt_als_unterwegs_und_kaputter_Stand_stoert_nicht()
    {
        Directory.CreateDirectory(Auftraege);
        Directory.CreateDirectory(Stand);
        File.WriteAllText(Path.Combine(Stand, "status.json"), """{"zustand":"laeuft","version":"1","vorher":"0","beginn":"2026-12-07T10:00:00Z","ende":"","meldung":"Update läuft."}""");
        Assert.True(Dienst().Lesen().Unterwegs);

        // Seit über 70 Minuten „läuft“: Skript wurde abgebrochen, Knopf wieder frei.
        File.WriteAllText(Path.Combine(Stand, "status.json"), """{"zustand":"laeuft","version":"1","vorher":"0","beginn":"2026-12-07T08:00:00Z","ende":"","meldung":"Update läuft."}""");
        var alt = Dienst().Lesen();
        Assert.False(alt.Unterwegs);
        Assert.True(alt.Letzter?.Fehler);

        File.WriteAllText(Path.Combine(Stand, "status.json"), "{kaputt");
        Assert.Null(Dienst().Lesen().Letzter);
    }

    [Theory]
    [InlineData("0.1.0+1a2b3c4d5e6f", "0.1.0 · 1a2b3c4")]
    [InlineData("0.1.0", "0.1.0")]
    [InlineData(null, "?")]
    public void Kurzform_der_Version(string? version, string erwartet) => Assert.Equal(erwartet, ProgrammUpdate.Kurz(version));

    [Theory]
    [InlineData("0.1.0+abc123", "0.2.0+ABC123", true)]
    [InlineData("0.1.0+abc123", "0.1.0+def456", false)]
    [InlineData("0.1.0", "0.1.0", true)]
    [InlineData("0.1.0", "0.1.0+abc", false)]
    [InlineData(null, "0.1.0", false)]
    public void Gleiche_Version_nach_Commit(string? a, string? b, bool gleich) => Assert.Equal(gleich, ProgrammUpdate.Gleich(a, b));
}
