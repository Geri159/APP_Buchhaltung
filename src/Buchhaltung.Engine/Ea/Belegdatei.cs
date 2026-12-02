namespace Buchhaltung.Engine.Ea;

/// <summary>Erkennt die Art einer Belegdatei am Inhalt (nicht am Namen). Erlaubt sind PDF, JPG, PNG, HEIC/HEIF und WebP.</summary>
public static class Belegdatei
{
    public const long HoechstGroesse = 15 * 1024 * 1024;

    public sealed record Art(string Typ, string Endung, string Kurz);

    public static Art? Erkennen(ReadOnlySpan<byte> d)
    {
        if (d.StartsWith("%PDF-"u8)) return new("application/pdf", "pdf", "PDF");
        if (d.Length > 3 && d[0] == 0xFF && d[1] == 0xD8 && d[2] == 0xFF) return new("image/jpeg", "jpg", "Bild");
        if (d.StartsWith(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A })) return new("image/png", "png", "Bild");
        if (d.Length > 12 && d[..4].SequenceEqual("RIFF"u8) && d[8..12].SequenceEqual("WEBP"u8)) return new("image/webp", "webp", "Bild");
        if (d.Length > 12 && d[4..8].SequenceEqual("ftyp"u8))
        {
            var marke = System.Text.Encoding.ASCII.GetString(d[8..12]);
            if (marke is "heic" or "heix" or "mif1" or "msf1" or "heim" or "heis") return new("image/heic", "heic", "Bild");
        }
        return null;
    }
}
