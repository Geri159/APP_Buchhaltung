using System.Globalization;
using System.Text.Json;
using Buchhaltung.Engine;
using Buchhaltung.Engine.Ea;
using Buchhaltung.Engine.Grenzwerte;
using Buchhaltung.Engine.Steuer;
using Microsoft.EntityFrameworkCore;

namespace Buchhaltung.Data.Dienste;

/// <summary>Alles für die Seite „Steuer-Vorschau“.</summary>
/// <param name="GewinnBisher">Gewinn bis zum Stichtag (Einnahmen − Ausgaben − AfA).</param>
/// <param name="Gewinn">Hochgerechnet bis 31.12. (wie die SVS-Ampel der Übersicht).</param>
/// <param name="Unbestaetigt">Grenzwerte der Vorschau, die noch Vorschläge sind (Anzeige „[prüfen]“).</param>
public sealed record Steuerlage(int Jahr, DateOnly Stichtag, bool Laufend, decimal GewinnBisher, decimal Gewinn, Steuereingaben Eingaben,
    Steuersaetze Saetze, Vorschau Vorschau, Ampelkarte Kleinunternehmer, decimal GelbAb, decimal RotAb, IReadOnlyList<GrenzwertArt> Unbestaetigt,
    Pauschalsaetze Pauschalsaetze, Pauschalergebnis Vergleich)
{
    /// <summary>Die gewählte Gewinnermittlung des Jahres (Vorschau rechnet mit ihr).</summary>
    public Variante Gewaehlt => Vergleich[Eingaben.Methode];

    /// <summary>Hochrechnung über der SVS-Versicherungsgrenze, aber noch keine Überschreitungserklärung.</summary>
    public bool UeberschreitungMelden => Laufend && Vorschau.Svs.Pflicht && !Eingaben.Ueberschreitungserklaerung;
}

/// <summary>
/// Steuer-Vorschau: Hochrechnung von SVS-Nachzahlung und Einkommensteuer fürs Jahr und Warnung vor der Kleinunternehmergrenze. Sätze und
/// Grenzen nur aus „Grenzwerte je Jahr“; eigene Angaben (Lohn, Vorauszahlungen) je Jahr in den Einstellungen. Nur lesend bis auf diese
/// Angaben; keine Steuerberatung [prüfen].
/// </summary>
public sealed class SteuerDienst(BuchhaltungDb db, TimeProvider zeit, UebersichtDienst uebersicht, GrenzwertDienst grenzwerte, EinstellungDienst einstellungen,
    EinnahmenDienst einnahmen)
{
    public static string Schluessel(int jahr) => $"Steuer.Eingaben.{jahr.ToString(CultureInfo.InvariantCulture)}";

    /// <summary>Grenzwerte, die die Vorschau verwendet.</summary>
    public static readonly IReadOnlyList<GrenzwertArt> Arten =
    [
        GrenzwertArt.EstStufe1Bis, GrenzwertArt.EstStufe2Bis, GrenzwertArt.EstStufe3Bis, GrenzwertArt.EstStufe4Bis, GrenzwertArt.EstStufe5Bis,
        GrenzwertArt.EstStufe6Bis, GrenzwertArt.EstSatz1, GrenzwertArt.EstSatz2, GrenzwertArt.EstSatz3, GrenzwertArt.EstSatz4, GrenzwertArt.EstSatz5,
        GrenzwertArt.EstSatz6, GrenzwertArt.EstSatz7, GrenzwertArt.GewinnfreibetragGrenze, GrenzwertArt.GewinnfreibetragSatz, GrenzwertArt.Veranlagungsfreibetrag,
        GrenzwertArt.SvsVersicherungsgrenze, GrenzwertArt.SvsAusnahmeUmsatzgrenze, GrenzwertArt.SvsSatzKv, GrenzwertArt.SvsSatzPv, GrenzwertArt.SvsSatzVorsorge, GrenzwertArt.SvsUnfallMonat,
        GrenzwertArt.SvsHoechstbeitragsgrundlage, GrenzwertArt.SvsZuschlagProzent, .. Pauschalsaetze.Arten,
    ];

    public async Task<Steuerlage> JahrAsync(int jahr, string von, CancellationToken ct = default) =>
        await AusUebersichtAsync(await uebersicht.JahrAsync(jahr, von, ct), ct);

    /// <summary>Vorschau aus einer schon berechneten Übersicht (Menü rechnet sie ohnehin).</summary>
    public async Task<Steuerlage> AusUebersichtAsync(Uebersicht u, CancellationToken ct = default)
    {
        var jahr = u.Jahr;
        var g = await grenzwerte.LadenAsync(jahr, ct) ?? throw new InvalidOperationException($"Grenzwerte {jahr} fehlen.");
        var saetze = Steuersaetze.Aus(g);
        var eingaben = await EingabenAsync(jahr, ct);
        var svsBezahlt = await SvsBezahltAsync(jahr, ct);
        var firma = await einstellungen.FirmaAsync(ct);
        var heute = Ortszeit.Heute(zeit);
        var rest = u.Laufend ? 13 - heute.Month : 0;
        var gewinn = u.Svs.Hochrechnung.Jahresende;
        var monate = Steuervorschau.Monate(jahr, firma.Beginn);
        var pauschal = Pauschalsaetze.Aus(g);
        var basis = new Vergleichsbasis(u.Kleinunternehmer.Hochrechnung.Jahresende, gewinn, svsBezahlt,
            await KategorieAsync(jahr, Ausgabekategorien.Wareneinkauf, ct), await KategorieAsync(jahr, "Fahrt", ct), await UmsatzAsync(jahr - 1, ct));
        var vergleich = Pauschalvergleich.Rechnen(basis, eingaben.Dienstleistungsbetrieb, pauschal, eingaben, saetze, monate, rest);
        return new Steuerlage(jahr, u.Stichtag, u.Laufend, u.Svs.Hochrechnung.Bisher, gewinn, eingaben, saetze, vergleich[eingaben.Methode].Vorschau,
            u.Kleinunternehmer, u.GelbAb, u.RotAb, Arten.Distinct().Where(a => !g.IstBestaetigt(a)).ToList(), pauschal, vergleich);
    }

    public async Task<Steuereingaben> EingabenAsync(int jahr, CancellationToken ct = default)
    {
        if (await einstellungen.LesenAsync(Schluessel(jahr), ct) is not { } json) return new();
        try { return JsonSerializer.Deserialize<Steuereingaben>(json) ?? new(); }
        catch (JsonException) { return new(); }
    }

    public Task EingabenSetzenAsync(int jahr, Steuereingaben e, string von, CancellationToken ct = default)
    {
        if (e.Lohn < 0 || e.EstVorauszahlungen < 0 || e.Zurueckgelegt < 0)
            throw new InvalidOperationException("Lohn, Vorauszahlungen und Zurückgelegtes dürfen nicht negativ sein.");
        if (e.Lohn != Geld.Runden(e.Lohn) || e.EstVorauszahlungen != Geld.Runden(e.EstVorauszahlungen) || e.Zurueckgelegt != Geld.Runden(e.Zurueckgelegt))
            throw new InvalidOperationException("Beträge bitte mit höchstens 2 Nachkommastellen.");
        return einstellungen.SetzenAsync(Schluessel(jahr), JsonSerializer.Serialize(e), von, ct);
    }

    /// <summary>Nur den schon zurückgelegten Betrag ändern (Karte „Steuer-Rücklage“ der Startseite); die übrigen Angaben bleiben.</summary>
    public async Task ZurueckgelegtSetzenAsync(int jahr, decimal betrag, string von, CancellationToken ct = default) =>
        await EingabenSetzenAsync(jahr, await EingabenAsync(jahr, ct) with { Zurueckgelegt = betrag }, von, ct);

    /// <summary>Im Jahr bezahlte SVS-Beiträge (Ausgaben der Kategorie „SVS“, Abflussprinzip).</summary>
    private Task<decimal> SvsBezahltAsync(int jahr, CancellationToken ct) => KategorieAsync(jahr, "SVS", ct);

    /// <summary>Ausgaben einer Kategorie im Jahr (Abflussprinzip, Gegenbuchungen eingerechnet, ohne Anlagenkäufe).</summary>
    private async Task<decimal> KategorieAsync(int jahr, string kategorie, CancellationToken ct)
    {
        var aus = await db.Ausgaben.AsNoTracking()
            .Where(a => a.Kategorie == kategorie && a.AnlageId == null && a.Bezahlt.Year >= jahr - 1 && a.Bezahlt.Year <= jahr + 1).ToListAsync(ct);
        return Geld.Runden(aus.Where(a => Zufluss.Jahr(a.Bezahlt, a.RegelmaessigWiederkehrend, a.WirtschaftlichesJahr) == jahr).Sum(a => a.Betrag));
    }

    /// <summary>Zugeflossene Einnahmen eines Jahres (Vorjahresumsatz für die Basispauschalierung).</summary>
    private async Task<decimal> UmsatzAsync(int jahr, CancellationToken ct) =>
        Geld.Runden((await einnahmen.EinnahmenAsync(ct)).Where(e => !e.IstOffen && Zufluss.Jahr(e) == jahr).Sum(e => e.Betrag));
}
