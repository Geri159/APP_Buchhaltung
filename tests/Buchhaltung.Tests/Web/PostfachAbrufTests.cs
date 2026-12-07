using Microsoft.Extensions.Configuration;
using Buchhaltung.Web.Dienste;
using MimeKit;

namespace Buchhaltung.Tests.Web;

public sealed class PostfachAbrufTests
{
    [Fact]
    public void Mail_mit_PDF_Anhang_und_HTML_Text_wird_umgewandelt()
    {
        var m = new MimeMessage { Subject = "Ihre Rechnung" };
        m.From.Add(new MailboxAddress("Hoster GmbH", "rechnung@hoster.at"));
        m.To.Add(MailboxAddress.Parse("buchhaltung@double-out.at"));
        var b = new BodyBuilder { HtmlBody = "<style>p{}</style><p>Sehr geehrter Kunde,</p><p>anbei die Rechnung &amp; AGB.</p>" };
        b.Attachments.Add("Rechnung.pdf", "%PDF-1.7 x"u8.ToArray(), new ContentType("application", "pdf"));
        m.Body = b.ToMessageBody();

        var e = PostfachAbruf.Umwandeln(m, "id-1", new DateTimeOffset(2027, 9, 14, 10, 0, 0, TimeSpan.FromHours(2)));
        Assert.Equal(("rechnung@hoster.at", "Hoster GmbH", "Ihre Rechnung"), (e.Von, e.VonName, e.Betreff));
        Assert.Equal(new DateTime(2027, 9, 14, 8, 0, 0, DateTimeKind.Utc), e.EingangUtc);
        Assert.Contains("anbei die Rechnung & AGB.", e.Text);
        Assert.DoesNotContain("p{}", e.Text);
        var a = Assert.Single(e.Anhaenge);
        Assert.Equal("Rechnung.pdf", a.Dateiname);
        Assert.Equal("%PDF-1.7 x"u8.ToArray(), a.Daten);
    }

    [Fact]
    public void Kennung_ist_die_Message_ID_oder_ein_fester_Ersatz()
    {
        Assert.Equal("abc@x.at", PostfachAbruf.Kennung("<abc@x.at>", null, null, null));
        var zeit = new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var k = PostfachAbruf.Kennung(null, "a@b.at", zeit, "Betreff");
        Assert.StartsWith("ohne-id:", k);
        Assert.Equal(k, PostfachAbruf.Kennung("", "a@b.at", zeit, "Betreff"));
        Assert.NotEqual(k, PostfachAbruf.Kennung(null, "a@b.at", zeit, "Anderer Betreff"));
    }

    [Theory]
    [InlineData("Server=127.0.0.1;Database=buchhaltung_test;User=buchhaltung;Password=x", true)]
    [InlineData("Server=127.0.0.1;Database=buchhaltung;User=test;Password=test", false)]
    public void Test_Datenbank_sperrt_den_Versand_an_echte_Empfaenger(string verbindung, bool test)
    {
        var konfiguration = new Microsoft.Extensions.Configuration.ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:Buchhaltung"] = verbindung }).Build();
        var zugang = new MailZugang(new Microsoft.AspNetCore.DataProtection.EphemeralDataProtectionProvider(), konfiguration);
        Assert.Equal(test, zugang.Testdaten);
        var w = new MailWerte("smtp.x", 465, "b@x.at", "p", "b@x.at", null, null, Echt: true, Testdaten: test, false, null, 993, null);
        Assert.Equal(!test, w.Bereit);
        Assert.True((w with { Umleiten = "geri@x.at" }).Bereit);
    }

    [Fact]
    public void Passwort_wird_verschluesselt_gespeichert()
    {
        var konfiguration = new Microsoft.Extensions.Configuration.ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Mail:Host"] = "smtp.env.at", ["Mail:Passwort"] = "aus-env" }).Build();
        var zugang = new MailZugang(new Microsoft.AspNetCore.DataProtection.EphemeralDataProtectionProvider(), konfiguration);
        var geheim = zugang.Verschluesseln("geheim");
        Assert.NotEqual("geheim", geheim);
        Assert.Equal("geheim", zugang.Entschluesseln(geheim));
        Assert.Null(zugang.Entschluesseln("kaputt"));
    }
}
