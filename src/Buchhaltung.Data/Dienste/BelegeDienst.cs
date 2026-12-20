using System.Globalization;
using System.Text;
using System.Text.Json;
using Buchhaltung.Data.Entities;
using Buchhaltung.Engine.Ea;
using Microsoft.EntityFrameworkCore;

namespace Buchhaltung.Data.Dienste;

/// <summary>Eine Zeile der Liste „Fehlende Belege“.</summary>
public sealed record FehlenderBelegZeile(FehlenderBeleg Ausgabe, int AlterTage, bool Faellig);

/// <summary>
/// Fehlende Belege: Ausgaben der letzten 7 Jahre ohne Beleg (ohne privat bezahlte, Eigenbelege, Gegenbuchungen und Aufgehobenes) und eine
/// Sammel-Mail als Erinnerung an die Adresse der Fristen-Erinnerung. Nachgereicht wird über <see cref="AusgabenDienst.BelegNachreichenAsync"/>.
/// </summary>
public sealed class BelegeDienst(BuchhaltungDb db, TimeProvider zeit, EinstellungDienst einstellungen, FristenDienst fristen)
{
    public const string Erinnerung = "Belege.Erinnerung";
    public const string ErinnertAm = "Belege.ErinnertAm";

    /// <summary>
    /// Braucht die Ausgabe noch einen Beleg? Nein bei privat bezahlten (Eigenbeleg/Kilometergeld), bei Eigenbelegen mit Berechnung in der
    /// Notiz (wiederkehrende Anteile), bei Gegenbuchungen und bei aufgehobenen Buchungen.
    /// </summary>
    public static bool BrauchtBeleg(Ausgabebuchung a, IReadOnlySet<int> aufgehoben) =>
        a.GegenbuchungZuId == null && !aufgehoben.Contains(a.Id) && a.Zahlungsweg != Zahlungsweg.Privat
        && !(a.Notiz?.StartsWith("Eigenbeleg", StringComparison.Ordinal) ?? false);

    /// <summary>Alle fehlenden Belege der letzten 7 Jahre, älteste zuerst.</summary>
    public async Task<List<FehlenderBelegZeile>> ListeAsync(CancellationToken ct = default)
    {
        var heute = Ortszeit.Heute(zeit);
        var e = await ErinnerungAsync(ct);
        var ab = new DateOnly(heute.Year - 7, 1, 1);
        var buchungen = await db.Ausgaben.AsNoTracking().Where(a => a.Bezahlt >= ab).ToListAsync(ct);
        var aufgehoben = buchungen.Where(a => a.GegenbuchungZuId != null).Select(a => a.GegenbuchungZuId!.Value).ToHashSet();
        return buchungen.Where(a => a.BelegId == null && BrauchtBeleg(a, aufgehoben))
            .OrderBy(a => a.Bezahlt).ThenBy(a => a.Id)
            .Select(a =>
            {
                var alter = Belegerinnerung.Alter(a.Bezahlt, heute);
                return new FehlenderBelegZeile(new FehlenderBeleg(a.Id, a.Bezahlt, a.Text, a.Kategorie, a.Betrag), alter, alter >= e.NachTagen);
            })
            .ToList();
    }

    public async Task<Belegerinnerungseinstellung> ErinnerungAsync(CancellationToken ct = default)
    {
        if (await einstellungen.LesenAsync(Erinnerung, ct) is not { } json) return new();
        try { return JsonSerializer.Deserialize<Belegerinnerungseinstellung>(json) ?? new(); }
        catch (JsonException) { return new(); }
    }

    public async Task ErinnerungSetzenAsync(Belegerinnerungseinstellung e, string von, CancellationToken ct = default)
    {
        Belegerinnerung.Pruefen(e);
        await einstellungen.SetzenAsync(Erinnerung, JsonSerializer.Serialize(e), von, ct);
    }

    /// <summary>Datum der letzten Erinnerungs-Mail oder null.</summary>
    public async Task<DateOnly?> ZuletztAsync(CancellationToken ct = default) =>
        DateOnly.TryParseExact(await einstellungen.LesenAsync(ErinnertAm, ct), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    /// <summary>
    /// Schickt eine Sammel-Mail mit den fälligen fehlenden Belegen, wenn eingeschaltet, eine Adresse eingestellt ist und die letzte Mail lang
    /// genug her ist. Liefert die Zahl der genannten Ausgaben (0 = nichts gesendet). Ein Fehler beim Senden wirft.
    /// </summary>
    public async Task<int> ErinnernAsync(IMailVersand versand, CancellationToken ct = default)
    {
        var an = (await fristen.ErinnerungAsync(ct)).Email;
        if (an is null) return 0;
        var e = await ErinnerungAsync(ct);
        var heute = Ortszeit.Heute(zeit);
        var faellig = (await ListeAsync(ct)).Where(z => z.Faellig).ToList();
        if (!Belegerinnerung.SollErinnern(e, faellig.Count, heute, await ZuletztAsync(ct))) return 0;

        var de = CultureInfo.GetCultureInfo("de-AT");
        var text = new StringBuilder(faellig.Count == 1 ? "Zu dieser Ausgabe fehlt noch der Beleg:\n\n" : $"Zu diesen {faellig.Count} Ausgaben fehlen noch die Belege:\n\n");
        foreach (var z in faellig.Take(30))
            text.Append($"- {z.Ausgabe.Bezahlt:dd.MM.yyyy} {z.Ausgabe.Text} ({z.Ausgabe.Kategorie}), {z.Ausgabe.Betrag.ToString("0.00", de)} €, seit {z.AlterTage} Tagen\n");
        if (faellig.Count > 30) text.Append($"- … und {faellig.Count - 30} weitere\n");
        text.Append("\nNachreichen unter „Ausgaben → Fehlende Belege“ in der Buchhaltung (PDF oder Foto). Belege 7 Jahre aufbewahren (BAO § 132).\n");
        var betreff = faellig.Count == 1 ? $"Beleg fehlt: {faellig[0].Ausgabe.Text}" : $"{faellig.Count} Belege fehlen";
        await versand.SendenAsync(new MailNachricht(an, betreff, text.ToString(), []), ct);
        await einstellungen.SetzenAsync(ErinnertAm, heute.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), "System", ct);
        return faellig.Count;
    }
}
