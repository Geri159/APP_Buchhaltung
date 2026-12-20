using Buchhaltung.Data.Entities;
using Buchhaltung.Engine.Ampel;
using Buchhaltung.Engine.Arbeitszeit;
using Buchhaltung.Engine.Ea;
using Buchhaltung.Engine.Grenzwerte;
using Microsoft.EntityFrameworkCore;

namespace Buchhaltung.Data.Dienste;

/// <summary>Stand aller Menükacheln, Schlüssel = Adresse der Seite („“ = Übersicht).</summary>
public sealed record Menue(IReadOnlyDictionary<string, Menuekachel> Kacheln)
{
    public Menuekachel this[string seite] => Kacheln.TryGetValue(seite, out var k) ? k : new();
}

/// <summary>
/// Sammelt die Zahlen für die Menükacheln des laufenden Jahres (Kreise und Balken, Regeln in <see cref="Menuestand"/>). Nur lesend bis
/// auf die Vorschläge für fehlende Grenzwerte, die auch die Übersicht anlegt.
/// </summary>
public sealed class MenueDienst(BuchhaltungDb db, TimeProvider zeit, UebersichtDienst uebersicht, EinnahmenDienst einnahmen, ArbeitszeitDienst arbeitszeit,
    GrenzwertDienst grenzwerte, EinstellungDienst einstellungen, IPostfachStand? postfach = null, SteuerDienst? steuer = null)
{
    public async Task<Menue> StandAsync(CancellationToken ct = default)
    {
        var heute = Ortszeit.Heute(zeit);
        var jahr = heute.Year;
        var k = new Dictionary<string, Menuekachel>();

        // Übersicht: Kleinunternehmer- und SVS-Ampel mit Hochrechnung, „Zu erledigen“.
        var u = await uebersicht.JahrAsync(jahr, "System", ct);
        k[""] = Menuestand.Uebersicht(u.Kleinunternehmer.Stand, u.Svs.Stand, u.Aufgaben.Count, u.Aufgaben.Any(a => a.Dringend));

        // Steuer-Vorschau: Rücklage je Monat, Hinweis auf die Überschreitungserklärung.
        if (steuer is not null)
        {
            try
            {
                var s = await steuer.AusUebersichtAsync(u, ct);
                k["steuer"] = Menuestand.Steuer(s.Vorschau.Ruecklage, s.Vorschau.RuecklageJeMonat, s.UeberschreitungMelden, zurueckgelegt: s.Vorschau.Zurueckgelegt);
            }
            catch (InvalidOperationException) { k["steuer"] = Menuestand.Steuer(0, null, false, "Tarif in den Grenzwerten prüfen"); }
        }

        // Rechnungen (eigene) und Einnahmen (alle Quellen).
        var zeilen = await einnahmen.ZeilenAsync(jahr, ct);
        bool Ueberfaellig(Einnahmezeile z) => z.IstOffen && z.Faellig is { } f && f < heute;
        var eigene = zeilen.Where(z => z.Quelle == Einnahmequelle.Eigen).ToList();
        var gestellt = eigene.Where(z => z.Rechnungsdatum.Year == jahr && !z.IstStornoOderGutschrift).ToList();
        var summe = gestellt.Sum(z => z.Betrag);
        var entwuerfe = await db.Rechnungen.CountAsync(r => r.Stand == Rechnungsstand.Entwurf, ct);
        var mahnungen = await MahnDienst.AnzahlFaelligAsync(db, heute, await einstellungen.MahnstufenAsync(ct), ct);
        k["rechnungen"] = Menuestand.Rechnungen(eigene.Sum(z => z.Offen), eigene.Count(Ueberfaellig), entwuerfe,
            summe > 0 ? gestellt.Sum(z => Math.Min(z.Bezahlt, z.Betrag)) / summe : null, mahnungen);
        k["einnahmen"] = Menuestand.Einnahmen(zeilen.Count(Ueberfaellig));

        // Ausgaben des Jahres mit Beleg (wie „Zu erledigen“: ohne Privat, Gegenbuchungen und Aufgehobenes).
        var buchungen = await db.Ausgaben.AsNoTracking().Where(a => a.Bezahlt.Year >= jahr - 1 && a.Bezahlt.Year <= jahr + 1).ToListAsync(ct);
        var aufgehoben = buchungen.Where(a => a.GegenbuchungZuId != null).Select(a => a.GegenbuchungZuId!.Value).ToHashSet();
        var pflicht = buchungen.Where(a => Zufluss.Jahr(a.Bezahlt, a.RegelmaessigWiederkehrend, a.WirtschaftlichesJahr) == jahr
            && a.GegenbuchungZuId == null && !aufgehoben.Contains(a.Id) && a.Zahlungsweg != Zahlungsweg.Privat).ToList();
        // Postfach: neue Mails, Stand des Abrufs (ohne Web-App: nur die Zahl).
        var lage = postfach is null ? null : await postfach.LageAsync(ct);
        var jahresbeginn = new DateTime(jahr, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var mails = await db.Postfach.Where(p => p.EingangUtc >= jahresbeginn || p.Stand == Postfachstand.Neu).GroupBy(p => p.Stand == Postfachstand.Neu)
            .Select(g => new { Neu = g.Key, Anzahl = g.Count() }).ToListAsync(ct);
        k["postfach"] = Menuestand.Postfach(mails.Where(m => m.Neu).Sum(m => m.Anzahl), mails.Sum(m => m.Anzahl), lage?.Eingerichtet ?? true, lage?.Fehler);

        k["ausgaben"] = Menuestand.Ausgaben(pflicht.Count(a => a.BelegId != null), pflicht.Count, await AnteileDienst.AnzahlFaelligAsync(db, heute, ct));

        // Bank: Kreis = alle offenen, Balken = Bewegungen des Jahres.
        var bankOffen = await db.Bankumsaetze.CountAsync(b => b.Stand == Bankstand.Offen, ct);
        var bankJahr = await db.Bankumsaetze.Where(b => b.Buchungsdatum.Year == jahr).GroupBy(b => b.Stand == Bankstand.Offen)
            .Select(g => new { Offen = g.Key, Anzahl = g.Count() }).ToListAsync(ct);
        var jahrOffen = bankJahr.Where(x => x.Offen).Sum(x => x.Anzahl);
        var bank = Menuestand.Bank(jahrOffen, bankJahr.Sum(x => x.Anzahl));
        k["bank"] = bankOffen > 0
            ? bank with { Punkt = new Menuepunkt(bankOffen, Ampelfarbe.Rot, bankOffen == 1 ? "1 ohne Zuordnung" : $"{bankOffen} ohne Zuordnung") }
            : bank;

        // Arbeitszeit: noch nicht verrechnete Stunden (alle Jahre), verrechnete des Jahres für den Balken.
        var posten = await arbeitszeit.PostenAsync(ct);
        var saetze = await arbeitszeit.StundensaetzeAsync(ct);
        var offen = posten.Where(p => p.Stand == Zeitstand.Offen).ToList();
        k["arbeitszeit"] = Menuestand.Arbeitszeit(offen.Sum(p => p.Minuten ?? 0),
            offen.Sum(p => p.KundeId is { } kid && saetze.TryGetValue(kid, out var s) ? s * (p.Minuten ?? 0) / 60m : 0m),
            posten.Where(p => p.Stand == Zeitstand.Verrechnet && p.Datum.Year == jahr).Sum(p => p.Minuten ?? 0),
            posten.Any(p => p.Stand == Zeitstand.Laeuft));

        // Fahrtenbuch: Monate mit offenem Kilometergeld, Kilometer des Jahres.
        var kmJahr = await db.Fahrten.Where(f => !f.Verworfen && f.Datum.Year == jahr).SumAsync(f => (decimal?)f.Km, ct) ?? 0m;
        var gw = await grenzwerte.LadenAsync(jahr, ct);
        var hoechst = gw is not null && gw.Alle.Any(x => x.Art == GrenzwertArt.KilometergeldHoechstKm) ? gw[GrenzwertArt.KilometergeldHoechstKm] : 0m;
        k["fahrten"] = Menuestand.Fahrten(await FahrtenDienst.AnzahlBuchbarAsync(db, heute, ct), kmJahr, hoechst);

        // Fristen: überfällige und im Vorlauf, nächste offene Frist als Text.
        var vorlauf = (await new FristenDienst(db, zeit, einstellungen).ErinnerungAsync(ct)).VorlaufTage;
        var (bald, ueberfaellig) = await FristenDienst.AnzahlAsync(db, heute, vorlauf, ct);
        var naechste = await db.Fristen.AsNoTracking().Where(f => !f.Verworfen && f.Erledigt == null && f.Faellig >= heute).OrderBy(f => f.Faellig)
            .Select(f => new { f.Faellig, f.Bezeichnung }).FirstOrDefaultAsync(ct);
        k["fristen"] = Menuestand.Fristen(bald, ueberfaellig, naechste is null ? null : $"{naechste.Faellig:dd.MM.} {Kurz(naechste.Bezeichnung)}");

        // Artikel & Lager: aktive Artikel unter dem Mindestbestand.
        var lager = await new LagerDienst(db, zeit).UebersichtAsync(jahr, ct);
        k["lager"] = Menuestand.Lager(lager.Nachbestellen, lager.Artikel.Count(a => a.Artikel.Aktiv));

        // Grenzwerte und Einstellungen.
        var g = await grenzwerte.LadenAsync(jahr, ct);
        k["grenzwerte"] = Menuestand.Grenzwerte(g?.Unbestaetigt.Count(a => a is not (GrenzwertArt.AmpelGelbProzent or GrenzwertArt.AmpelRotProzent)) ?? 0);
        var verbindung = await einstellungen.DoubleOutAsync(ct);
        var lauf = verbindung.Art == DoubleOutArt.Keine ? null
            : await db.DoubleOutImporte.AsNoTracking().Where(l => l.Dateiname == DoubleOutAbgleichDienst.Laufname).OrderByDescending(l => l.Id).FirstOrDefaultAsync(ct);
        k["einstellungen"] = Menuestand.Einstellungen(lauf is { StandUtc: null } ? "letztes Abholen fehlgeschlagen" : null);
        return new Menue(k);
    }

    /// <summary>Kurzform für die Kachel: „SVS-Beiträge 4. Quartal 2026“ → „SVS-Beiträge 4. Quartal“.</summary>
    private static string Kurz(string bezeichnung)
    {
        var s = System.Text.RegularExpressions.Regex.Replace(bezeichnung, @"\s+\d{4}$", "");
        return s.Length > 28 ? s[..27] + "…" : s;
    }
}
