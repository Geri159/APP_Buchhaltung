using SkiaSharp;

namespace Buchhaltung.Web.Dienste;

/// <summary>
/// Fläche, auf die ein Dokument gesetzt wird: das echte PDF (<see cref="PdfSatz"/>) oder die Aufzeichnung für die Vorschau im Browser
/// (<see cref="SatzAufzeichnung"/>). So stehen in der Vorschau dieselben Texte an denselben Stellen wie im PDF. Maße in Punkt.
/// </summary>
public interface ISatzflaeche
{
    int Seite { get; }
    void NeueSeite();
    void Schreiben(string text, float x, float y, float groesse, SKColor farbe, bool fett = false, SKTextAlign ausrichtung = SKTextAlign.Left);
    void Strich(float x1, float y, float x2, SKColor farbe, float staerke = 0.6f);
    void Logo(Buchhaltung.Data.Dienste.Briefkopf kopf, SKColor akzent, SKRect feld);
}

/// <summary>Ein gesetztes Element einer Seite (für die Vorschau).</summary>
public abstract record Satzelement;

/// <summary>Textzeile; <see cref="Y"/> ist die Grundlinie wie im PDF.</summary>
public sealed record Satztext(string Text, float X, float Y, float Groesse, SKColor Farbe, bool Fett, SKTextAlign Ausrichtung) : Satzelement;

public sealed record Satzstrich(float X1, float Y, float X2, SKColor Farbe, float Staerke) : Satzelement;

/// <summary>Feld für das Firmenlogo (ohne Logo: Anfangsbuchstabe auf der Akzentfarbe).</summary>
public sealed record Satzlogo(SKRect Feld, SKColor Akzent, string Zeichen) : Satzelement;

/// <summary>Zeichnet nichts, sondern merkt sich alle Elemente je Seite. Grundlage der maßstabsgetreuen Vorschau.</summary>
public sealed class SatzAufzeichnung : ISatzflaeche
{
    private readonly List<List<Satzelement>> _seiten = [[]];
    public IReadOnlyList<IReadOnlyList<Satzelement>> Seiten => _seiten;
    public int Seite => _seiten.Count;

    public void NeueSeite() => _seiten.Add([]);

    public void Schreiben(string text, float x, float y, float groesse, SKColor farbe, bool fett = false, SKTextAlign ausrichtung = SKTextAlign.Left) =>
        _seiten[^1].Add(new Satztext(text, x, y, groesse, farbe, fett, ausrichtung));

    public void Strich(float x1, float y, float x2, SKColor farbe, float staerke = 0.6f) =>
        _seiten[^1].Add(new Satzstrich(x1, y, x2, farbe, staerke));

    public void Logo(Buchhaltung.Data.Dienste.Briefkopf kopf, SKColor akzent, SKRect feld) =>
        _seiten[^1].Add(new Satzlogo(feld, akzent, PdfSatz.Anfangszeichen(kopf.Firma.Name)));
}
