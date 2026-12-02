using Buchhaltung.Engine.Bank;

namespace Buchhaltung.Tests.Engine;

public sealed class IbanTests
{
    [Theory]
    [InlineData("AT61 1904 3002 3457 3201", true)]
    [InlineData("at611904300234573201", true)]
    [InlineData("DE89 3704 0044 0532 0130 00", true)]
    [InlineData("AT61 1904 3002 3457 3202", false)]   // Prüfziffer falsch
    [InlineData("AT61 1904 3002 3457 320", false)]    // zu kurz für AT
    [InlineData("", false)]
    [InlineData("1234", false)]
    public void IBAN_wird_nach_Pruefziffer_und_Laenge_geprueft(string iban, bool gueltig) => Assert.Equal(gueltig, Iban.Gueltig(iban));

    [Fact]
    public void IBAN_wird_in_Vierergruppen_geschrieben() =>
        Assert.Equal("AT61 1904 3002 3457 3201", Iban.Formatieren("at61-1904 30023457 3201"));
}
