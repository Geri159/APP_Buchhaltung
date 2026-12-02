using System.Text.Json;
using System.Text.Json.Serialization;
using Buchhaltung.Engine.Grenzwerte;

namespace Buchhaltung.Data.Vorlagen;

/// <summary>Liest die mitgelieferte Vorlage der Grenzwerte (eingebettete Datei Vorlagen/grenzwerte.json).</summary>
public static class Vorlage
{
    public sealed record Eintrag(GrenzwertArt Art, decimal Wert, string? Quelle);

    private sealed record Datei(string? Hinweis, List<Eintrag> Werte);

    private static readonly JsonSerializerOptions Optionen = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    public static IReadOnlyList<Eintrag> Grenzwerte()
    {
        using var strom = typeof(Vorlage).Assembly.GetManifestResourceStream("Buchhaltung.Data.Vorlagen.grenzwerte.json")
                          ?? throw new InvalidOperationException("Vorlage grenzwerte.json fehlt im Programm.");
        var datei = JsonSerializer.Deserialize<Datei>(strom, Optionen)
                    ?? throw new InvalidOperationException("Vorlage grenzwerte.json ist leer.");
        return datei.Werte;
    }
}
