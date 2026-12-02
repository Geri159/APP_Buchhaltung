using QRCoder;

namespace Buchhaltung.Web.Sicherheit;

/// <summary>Adresse und QR-Code für Authenticator-Apps (TOTP, 6 Ziffern, 30 s).</summary>
public static class Authenticator
{
    public const string Aussteller = "Buchhaltung";

    public static string Adresse(string konto, string schluessel) =>
        $"otpauth://totp/{Uri.EscapeDataString(Aussteller)}:{Uri.EscapeDataString(konto)}?secret={schluessel}&issuer={Uri.EscapeDataString(Aussteller)}&digits=6";

    /// <summary>
    /// QR-Code als SVG, schwarz auf weiß (scannt am sichersten), mit Ruhezone. Nur mit viewBox statt fester Breite/Höhe, damit ihn das
    /// CSS ganz verkleinern kann; mit festen Maßen schnitt der Browser ihn rechts und unten ab.
    /// </summary>
    public static string QrSvg(string text)
    {
        using var erzeuger = new QRCodeGenerator();
        using var daten = erzeuger.CreateQrCode(text, QRCodeGenerator.ECCLevel.Q);
        return new SvgQRCode(daten).GetGraphic(5, "#000000", "#ffffff", drawQuietZones: true, sizingMode: SvgQRCode.SizingMode.ViewBoxAttribute);
    }
}
