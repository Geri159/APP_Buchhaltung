namespace Buchhaltung.Web.Dienste;

/// <summary>Dieselben Farbschemata wie DoubleOut (nur ganze Schemata wählbar). Die CSS-Klassen stehen in app.css.</summary>
public static class Farbschemata
{
    public sealed record Schema(string Schluessel, string Name, string Akzent, string Hell);

    public static readonly IReadOnlyList<Schema> Alle =
    [
        new("rot", "Rot", "#c8102e", "#e23a52"),
        new("blau", "Blau", "#1a5fd0", "#4f8ff0"),
        new("gruen", "Grün", "#1f8a4c", "#3cb66b"),
        new("orange", "Orange", "#d9590f", "#ff8a3d"),
        new("violett", "Violett", "#7a3fe0", "#a477ff"),
        new("petrol", "Petrol", "#0e8587", "#2cbcbc"),
        new("bordeaux", "Bordeaux", "#8e1838", "#c2405f"),
    ];

    public static Schema Fuer(string? schluessel) => Alle.FirstOrDefault(s => s.Schluessel == schluessel) ?? Alle[0];
}
