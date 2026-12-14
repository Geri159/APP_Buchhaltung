using System.Text.Json;
using System.Text.Json.Serialization;
using Buchhaltung.Engine.Fristen;
using Buchhaltung.Engine.Grenzwerte;

namespace Buchhaltung.Data.Vorlagen;

/// <summary>Liest die mitgelieferten Vorlagen (eingebettete Dateien Vorlagen/grenzwerte.json und Vorlagen/fristen.json).</summary>
public static class Vorlage
{
    /// <param name="Jahr">Nur für dieses Jahr (schon bekannter neuer Wert); null = allgemeiner Vorschlag.</param>
    public sealed record Eintrag(GrenzwertArt Art, decimal Wert, string? Quelle, int? Jahr = null);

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

    private sealed record Fristdatei(string? Hinweis, List<Fristvorlage> Fristen);

    public static IReadOnlyList<Fristvorlage> Fristen()
    {
        using var strom = typeof(Vorlage).Assembly.GetManifestResourceStream("Buchhaltung.Data.Vorlagen.fristen.json")
                          ?? throw new InvalidOperationException("Vorlage fristen.json fehlt im Programm.");
        return (JsonSerializer.Deserialize<Fristdatei>(strom, Optionen) ?? throw new InvalidOperationException("Vorlage fristen.json ist leer.")).Fristen;
    }
}
