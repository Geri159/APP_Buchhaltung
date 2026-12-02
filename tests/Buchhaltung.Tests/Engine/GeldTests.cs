using Buchhaltung.Engine;

namespace Buchhaltung.Tests.Engine;

public class GeldTests
{
    [Theory]
    [InlineData("0.005", "0.01")]
    [InlineData("0.004", "0.00")]
    [InlineData("-0.005", "-0.01")]
    [InlineData("249.8333", "249.83")]
    [InlineData("499.6667", "499.67")]
    public void Rundet_kaufmaennisch_auf_zwei_Stellen(string ein, string aus) =>
        Assert.Equal(decimal.Parse(aus, System.Globalization.CultureInfo.InvariantCulture),
            Geld.Runden(decimal.Parse(ein, System.Globalization.CultureInfo.InvariantCulture)));

    [Fact]
    public void Prozent_mit_einer_Stelle_und_Grenze_null_ergibt_null()
    {
        Assert.Equal(84.5m, Geld.Prozent(5590.57m, 6613.20m));
        Assert.Equal(0m, Geld.Prozent(100m, 0m));
    }
}
