using Buchhaltung.Engine.Ea;

namespace Buchhaltung.Tests.Engine;

public class ZuflussTests
{
    [Fact]
    public void Es_zaehlt_das_Zahlungsdatum_nicht_das_Rechnungsdatum()
    {
        var e = new Einnahme("2027-0012", new DateOnly(2027, 12, 20), new DateOnly(2028, 1, 3), new DateOnly(2028, 1, 8), 380m);
        Assert.Equal(2028, Zufluss.Jahr(e));
    }

    [Fact]
    public void Offene_Rechnung_hat_kein_Zuflussjahr()
    {
        var e = new Einnahme("2027-0011", new DateOnly(2027, 9, 5), new DateOnly(2027, 9, 19), null, 380m);
        Assert.Null(Zufluss.Jahr(e));
    }

    [Theory]
    [InlineData(2028, 1, 15, 2027, 2027)]   // bis 15. Jänner: zählt zum alten Jahr
    [InlineData(2028, 1, 16, 2027, 2028)]   // 16. Jänner: zu spät
    [InlineData(2027, 12, 17, 2028, 2028)]  // ab 17. Dezember vorausbezahlt: zählt zum neuen Jahr
    [InlineData(2027, 12, 16, 2028, 2027)]  // 16. Dezember: zu früh
    public void Fuenfzehn_Tage_Regel_nur_fuer_regelmaessig_wiederkehrende_Zahlungen(int j, int m, int t, int wirtschaftlich, int erwartet)
    {
        var tag = new DateOnly(j, m, t);
        Assert.Equal(erwartet, Zufluss.Jahr(tag, regelmaessigWiederkehrend: true, wirtschaftlich));
        Assert.Equal(j, Zufluss.Jahr(tag, regelmaessigWiederkehrend: false, wirtschaftlich));
    }

    [Fact]
    public void Ausgabe_zaehlt_im_Jahr_der_Zahlung()
    {
        var a = new Ausgabe("Hetzner", "Server/Hosting", new DateOnly(2028, 1, 2), 18.90m);
        Assert.Equal(2028, Zufluss.Jahr(a));
    }
}
