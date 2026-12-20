using Buchhaltung.Engine.Ea;

namespace Buchhaltung.Tests.Engine;

public sealed class BelegerinnerungTests
{
    private static readonly DateOnly Heute = new(2026, 12, 20);

    [Fact]
    public void Faellig_sind_nur_Zahlungen_die_lange_genug_her_sind()
    {
        var liste = new[]
        {
            new FehlenderBeleg(1, new DateOnly(2026, 12, 15), "Domain", "Software", 18m),
            new FehlenderBeleg(2, new DateOnly(2026, 12, 6), "Rider", "Software", 149m),
            new FehlenderBeleg(3, new DateOnly(2026, 1, 5), "Hetzner", "Server", 45.90m),
        };
        var f = Belegerinnerung.Faellig(liste, Heute, 14);
        Assert.Equal([3, 2], f.Select(x => x.Id));
        Assert.Equal(5, Belegerinnerung.Alter(new DateOnly(2026, 12, 15), Heute));
        Assert.Equal(0, Belegerinnerung.Alter(new DateOnly(2026, 12, 31), Heute));
    }

    [Theory]
    [InlineData(true, 2, null, true)]
    [InlineData(true, 0, null, false)]
    [InlineData(false, 2, null, false)]
    [InlineData(true, 2, "2026-12-14", false)] // vor 6 Tagen
    [InlineData(true, 2, "2026-12-13", true)]  // vor 7 Tagen
    public void Sammel_Mail_hoechstens_im_eingestellten_Abstand(bool aktiv, int anzahl, string? zuletzt, bool erwartet) =>
        Assert.Equal(erwartet, Belegerinnerung.SollErinnern(new Belegerinnerungseinstellung(aktiv, 14, 7), anzahl, Heute,
            zuletzt is null ? null : DateOnly.Parse(zuletzt)));

    [Fact]
    public void Ungueltige_Einstellung_wird_abgelehnt()
    {
        Assert.Throws<InvalidOperationException>(() => Belegerinnerung.Pruefen(new(true, -1, 7)));
        Assert.Throws<InvalidOperationException>(() => Belegerinnerung.Pruefen(new(true, 14, 0)));
        Belegerinnerung.Pruefen(new());
    }
}
