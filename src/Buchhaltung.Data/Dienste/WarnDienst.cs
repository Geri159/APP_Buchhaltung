using System.Globalization;
using System.Text;
using Buchhaltung.Engine;
using Buchhaltung.Engine.Ampel;

namespace Buchhaltung.Data.Dienste;

/// <summary>
/// Warnungen per Mail an die Adresse der Fristen-Erinnerung: Kleinunternehmergrenze, sobald die Ampel des laufenden Jahres auf eine ernstere
/// Stufe wechselt (je Stufe und Jahr einmal). Grundlage für die Prüfung neuer Rechnungen. Ohne Adresse passiert nichts.
/// </summary>
public sealed class WarnDienst(TimeProvider zeit, UebersichtDienst uebersicht, EinstellungDienst einstellungen, FristenDienst fristen)
{
    private static readonly NumberFormatInfo De = new() { NumberDecimalSeparator = ",", NumberGroupSeparator = "." };

    public static string KuSchluessel(int jahr) => $"Warnung.Kleinunternehmer.{jahr.ToString(CultureInfo.InvariantCulture)}";

    /// <summary>Hochrechnung und Grenzen des Jahres für die Prüfung einer neuen Rechnung.</summary>
    public async Task<KuBasis> KuBasisAsync(int jahr, string von, CancellationToken ct = default) =>
        Basis(await uebersicht.JahrAsync(jahr, von, ct));

    public static KuBasis Basis(Uebersicht u) =>
        new(u.Jahr, u.Kleinunternehmer.Hochrechnung.Jahresende, u.Kleinunternehmer.Stand.Grenze, u.Kleinunternehmer.Toleranz, u.GelbAb, u.RotAb);

    /// <summary>Adresse, an die Warnungen gehen (die der Fristen-Erinnerung), oder null.</summary>
    public async Task<string?> AdresseAsync(CancellationToken ct = default) => (await fristen.ErinnerungAsync(ct)).Email;

    /// <summary>
    /// Schickt eine Mail, wenn die Kleinunternehmer-Ampel des laufenden Jahres mindestens gelb ist und ernster als bei der letzten Warnung.
    /// Sinkt die Stufe (z. B. nach einem Storno), wird das vermerkt, damit ein späterer Anstieg wieder warnt. Liefert die gemeldete Stufe oder null.
    /// Ein Fehler beim Senden wirft; die Stufe gilt dann als nicht gemeldet.
    /// </summary>
    public async Task<KuStufe?> KleinunternehmerWarnenAsync(IMailVersand versand, CancellationToken ct = default)
    {
        var an = await AdresseAsync(ct);
        if (an is null) return null;
        var jahr = Ortszeit.Heute(zeit).Year;
        var u = await uebersicht.JahrAsync(jahr, "System", ct);
        var ku = u.Kleinunternehmer;
        var stufe = Kleinunternehmer.Stufe(ku.Stand, ku.Toleranz, u.GelbAb, u.RotAb);
        var gemeldet = int.TryParse(await einstellungen.LesenAsync(KuSchluessel(jahr), ct), out var g) ? (KuStufe)g : KuStufe.Gruen;
        if (stufe < gemeldet)
        {
            await einstellungen.SetzenAsync(KuSchluessel(jahr), ((int)stufe).ToString(CultureInfo.InvariantCulture), "System", ct);
            return null;
        }
        if (stufe <= gemeldet || stufe < KuStufe.Gelb) return null;

        var hr = ku.Hochrechnung;
        var text = new StringBuilder($"Kleinunternehmergrenze {jahr}: {Kleinunternehmer.Name(stufe)}.\n\n")
            .Append($"Umsatz bisher (zugeflossen):        {Betrag(hr.Bisher)} €\n")
            .Append($"+ offene Rechnungen bis 31.12.:      {Betrag(hr.OffeneEinnahmen)} €\n")
            .Append($"= Hochrechnung 31.12.{jahr}:          {Betrag(hr.Jahresende)} € ({ku.Stand.Prozent.ToString("0.#", De)} % von {Betrag(ku.Stand.Grenze)} €)\n\n")
            .Append(Kleinunternehmer.Bedeutung(stufe, jahr, ku.Stand.Grenze, ku.Toleranz)).Append('\n')
            .Append("\nDas ist ein Vorschlag aus der Buchhaltung, keine Steuerberatung [prüfen]. Details auf der Übersicht.\n");
        await versand.SendenAsync(new MailNachricht(an, $"Kleinunternehmergrenze {jahr}: {Kleinunternehmer.Name(stufe)} · {ku.Stand.Prozent.ToString("0", De)} %",
            text.ToString(), []), ct);
        await einstellungen.SetzenAsync(KuSchluessel(jahr), ((int)stufe).ToString(CultureInfo.InvariantCulture), "System", ct);
        return stufe;
    }

    private static string Betrag(decimal b) => Geld.Runden(b).ToString("#,##0.00", De);
}
