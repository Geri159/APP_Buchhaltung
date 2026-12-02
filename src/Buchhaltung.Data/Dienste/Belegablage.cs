using System.Security.Cryptography;

namespace Buchhaltung.Data.Dienste;

/// <summary>
/// Ablage der Belege im Dateisystem (7 Jahre aufzubewahren). Dateien werden nur neu angelegt, nie überschrieben; die SHA-256-Prüfsumme
/// steht in der Datenbank. Ordner aus <c>Belege__Ordner</c> (Vorgabe <c>/var/lib/buchhaltung/belege</c>).
/// </summary>
public sealed class Belegablage(string ordner)
{
    public string Ordner { get; } = ordner;

    /// <summary>Legt die Datei unter <paramref name="relativerPfad"/> an und liefert die Prüfsumme. Gibt es sie schon, ist das ein Fehler.</summary>
    public async Task<string> AblegenAsync(string relativerPfad, byte[] inhalt, CancellationToken ct = default)
    {
        var pfad = Pfad(relativerPfad);
        Directory.CreateDirectory(Path.GetDirectoryName(pfad)!);
        await using (var f = new FileStream(pfad, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            await f.WriteAsync(inhalt, ct);
        return Pruefsumme(inhalt);
    }

    public Task<byte[]> LesenAsync(string relativerPfad, CancellationToken ct = default) => File.ReadAllBytesAsync(Pfad(relativerPfad), ct);

    public static string Pruefsumme(byte[] inhalt) => Convert.ToHexStringLower(SHA256.HashData(inhalt));

    private string Pfad(string relativ)
    {
        var voll = Path.GetFullPath(Path.Combine(Ordner, relativ));
        var basis = Path.GetFullPath(Ordner).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        return voll.StartsWith(basis, StringComparison.Ordinal) ? voll : throw new InvalidOperationException("Ungültiger Belegpfad.");
    }
}
