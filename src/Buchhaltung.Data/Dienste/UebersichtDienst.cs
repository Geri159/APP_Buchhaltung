using Buchhaltung.Data.Entities;
using Buchhaltung.Engine;
using Buchhaltung.Engine.Ampel;
using Buchhaltung.Engine.Ea;
using Buchhaltung.Engine.Grenzwerte;
using Microsoft.EntityFrameworkCore;

namespace Buchhaltung.Data.Dienste;

/// <summary>Eine Aufgabe in „Zu erledigen“. <see cref="Seite"/> ist die Adresse in der App, <see cref="Dringend"/> färbt rot.</summary>
public sealed record Aufgabe(string Text, string Bereich, string Seite, bool Dringend = false);

/// <summary>Eine Zeile in „Letzte Buchungen“. <see cref="Betrag"/> null = Anlage (zählt über die AfA).</summary>
public sealed record LetzteBuchung(DateOnly Datum, string Text, decimal? Betrag);

/// <summary>Eine Ampel mit Hochrechnung bis 31.12.</summary>
/// <param name="Bestaetigt">Die Grenze ist in „Grenzwerte je Jahr“ bestätigt (sonst „[prüfen]“).</param>
public sealed record Ampelkarte(Ampelstand Stand, Hochrechnungsergebnis Hochrechnung, decimal Toleranz, bool Bestaetigt)
{
    public decimal ProzentBisher => Geld.Prozent(Hochrechnung.Bisher, Stand.Grenze);
}

/// <summary>Alles für die Startseite eines Jahres.</summary>
/// <param name="Laufend">Das Jahr ist das aktuelle (nur dann gibt es eine Hochrechnung).</param>
public sealed record Uebersicht(
    int Jahr, DateOnly Stichtag, bool Laufend, Ampelkarte Svs, Ampelkarte Kleinunternehmer,
    decimal Einnahmen, int Zahlungen, decimal Ausgaben, int Ausgabebuchungen, decimal Afa, int Anlagen, decimal Gewinn,
    IReadOnlyList<WiederkehrendeAusgabe> Wiederkehrend, IReadOnlyList<Aufgabe> Aufgaben, IReadOnlyList<LetzteBuchung> Letzte,
    decimal GelbAb, decimal RotAb);

/// <summary>
/// Startseite: SVS- und Kleinunternehmer-Ampel mit Hochrechnung (nicht linear: offene Rechnungen + erkannte wiederkehrende Ausgaben),
/// Kennzahlen, „Zu erledigen“ und die letzten Buchungen. Nur lesend; fehlende Grenzwerte des Jahres werden als Vorschlag angelegt.
/// </summary>
public sealed class UebersichtDienst(BuchhaltungDb db, TimeProvider zeit, EinnahmenDienst einnahmen, AnlagenDienst anlagen, GrenzwertDienst grenzwerte)
{
    public async Task<Uebersicht> JahrAsync(int jahr, string von, CancellationToken ct = default)
    {
        var heute = Ortszeit.Heute(zeit);
        var laufend = jahr == heute.Year;
        var stichtag = laufend ? heute : jahr < heute.Year ? new DateOnly(jahr, 12, 31) : new DateOnly(jahr, 1, 1);

        var g = await grenzwerte.LadenAsync(jahr, ct);
        if (g is null || g.Alle.Count < Enum.GetValues<GrenzwertArt>().Length)
        {
            await grenzwerte.JahrAnlegenAsync(jahr, von, ct);
            g = await grenzwerte.LadenAsync(jahr, ct) ?? throw new InvalidOperationException($"Grenzwerte {jahr} fehlen.");
        }

        // Einnahmen
        var alleEinnahmen = await einnahmen.EinnahmenAsync(ct);
        var zugeflossen = alleEinnahmen.Where(e => !e.IstOffen && Zufluss.Jahr(e) == jahr).ToList();
        var einnahmenSumme = Geld.Runden(zugeflossen.Sum(e => e.Betrag));

        // Ausgaben (ohne Anlagenkäufe)
        var buchungen = await db.Ausgaben.AsNoTracking().Where(a => a.Bezahlt.Year >= jahr - 2 && a.Bezahlt.Year <= jahr + 1).ToListAsync(ct);
        var imJahr = buchungen.Where(a => Zufluss.Jahr(a.Bezahlt, a.RegelmaessigWiederkehrend, a.WirtschaftlichesJahr) == jahr).ToList();
        var ausgabenSumme = Geld.Runden(imJahr.Where(a => a.AnlageId == null).Sum(a => a.Betrag));
        var (afa, abgang) = await anlagen.JahrAsync(jahr, ct);
        var anlagenZahl = (await anlagen.VerzeichnisAsync(jahr, ct)).Count;
        var gewinn = Geld.Runden(einnahmenSumme - ausgabenSumme - afa - abgang);

        // Hochrechnung nur im laufenden Jahr
        var aufgehoben = buchungen.Where(a => a.GegenbuchungZuId != null).Select(a => a.GegenbuchungZuId!.Value).ToHashSet();
        var fuerErkennung = buchungen.Where(a => a.AnlageId == null && a.GegenbuchungZuId == null && !aufgehoben.Contains(a.Id))
            .Select(a => new Ausgabe(a.Text, a.Kategorie, a.Bezahlt, a.Betrag));
        var wiederkehrend = laufend ? Wiederkehrend.Erkennen(fuerErkennung, stichtag) : [];
        var offene = laufend ? alleEinnahmen.Where(e => e.IstOffen).ToList() : [];
        var hrGewinn = Hochrechnung.Gewinn(stichtag, gewinn, offene, wiederkehrend);
        var hrUmsatz = Hochrechnung.Umsatz(stichtag, einnahmenSumme, offene);

        var gelb = g[GrenzwertArt.AmpelGelbProzent];
        var rot = g[GrenzwertArt.AmpelRotProzent];
        var svs = new Ampelkarte(Ampel.Bewerte(hrGewinn.Jahresende, g[GrenzwertArt.SvsVersicherungsgrenze], gelb, rot), hrGewinn, 0m,
            g.IstBestaetigt(GrenzwertArt.SvsVersicherungsgrenze));
        var ku = new Ampelkarte(Ampel.Bewerte(hrUmsatz.Jahresende, g[GrenzwertArt.Kleinunternehmergrenze], gelb, rot), hrUmsatz,
            g[GrenzwertArt.KleinunternehmerToleranz], g.IstBestaetigt(GrenzwertArt.Kleinunternehmergrenze));

        // Zu erledigen
        var aufgaben = new List<Aufgabe>();
        var bankOffen = await db.Bankumsaetze.CountAsync(u => u.Stand == Bankstand.Offen, ct);
        if (bankOffen > 0) aufgaben.Add(new($"{bankOffen} {(bankOffen == 1 ? "Bankbuchung" : "Bankbuchungen")} ohne Zuordnung", "Bank", "bank", true));
        var ohneBeleg = imJahr.Count(a => a.BelegId == null && a.GegenbuchungZuId == null && !aufgehoben.Contains(a.Id) && a.Zahlungsweg != Zahlungsweg.Privat);
        if (ohneBeleg > 0) aufgaben.Add(new($"{ohneBeleg} {(ohneBeleg == 1 ? "Ausgabe" : "Ausgaben")} ohne Beleg", "Ausgaben", $"ausgaben?jahr={jahr}"));
        var anteile = await AnteileDienst.AnzahlFaelligAsync(db, heute, ct);
        if (anteile > 0) aufgaben.Add(new($"{anteile} {(anteile == 1 ? "wiederkehrender Anteil" : "wiederkehrende Anteile")} zu bestätigen", "Ausgaben", "ausgaben/anteile"));
        var fristen = await FristenDienst.AnzahlAsync(db, heute, (await new FristenDienst(db, zeit, new EinstellungDienst(db, zeit)).ErinnerungAsync(ct)).VorlaufTage, ct);
        if (fristen.Ueberfaellig > 0)
            aufgaben.Add(new($"{fristen.Ueberfaellig} {(fristen.Ueberfaellig == 1 ? "Frist" : "Fristen")} überfällig", "Fristen", "fristen", true));
        if (fristen.Bald > 0) aufgaben.Add(new($"{fristen.Bald} {(fristen.Bald == 1 ? "Frist steht" : "Fristen stehen")} demnächst an", "Fristen", "fristen"));
        var fahrtmonate = await FahrtenDienst.AnzahlBuchbarAsync(db, heute, ct);
        if (fahrtmonate > 0) aufgaben.Add(new($"Kilometergeld für {fahrtmonate} {(fahrtmonate == 1 ? "Monat" : "Monate")} buchen", "Fahrtenbuch", "fahrten"));
        var zeilen = await einnahmen.ZeilenAsync(heute.Year, ct);
        var mahnstand = (await MahnDienst.UeberfaelligAsync(db, heute, await new EinstellungDienst(db, zeit).MahnstufenAsync(ct), ct))
            .ToDictionary(m => m.Nummer);
        foreach (var z in zeilen.Where(z => z.IstOffen && z.Faellig is { } f && f < heute).OrderBy(z => z.Faellig).Take(5))
        {
            var tage = heute.DayNumber - z.Faellig!.Value.DayNumber;
            var text = $"Rechnung {z.Nummer} ({z.Kunde}) seit {tage} {(tage == 1 ? "Tag" : "Tagen")} überfällig";
            // Eigene Rechnungen: Mahnstufe nennen und zur Rechnung führen.
            if (mahnstand.TryGetValue(z.Nummer, out var m))
                aufgaben.Add(new(m.Naechste is { Faellig: true } n ? $"{text} · {n.Vorlage.Name} fällig" : m.Bisher is { } b ? $"{text} · {b.StufeName} am {b.Datum:dd.MM.}" : text,
                    "Einnahmen", $"rechnungen?mahnen={m.RechnungId}", true));
            else
                aufgaben.Add(new(text, "Einnahmen", "einnahmen", true));
        }
        var offenGw = g.Unbestaetigt.Count(a => a is not (GrenzwertArt.AmpelGelbProzent or GrenzwertArt.AmpelRotProzent));
        if (offenGw > 0) aufgaben.Add(new($"{offenGw} Grenzwerte {jahr} noch nicht bestätigt", "Grenzwerte", $"grenzwerte?jahr={jahr}"));

        // Letzte Buchungen (Zahlungen und Ausgaben)
        var kunden = zeilen.Concat(jahr == heute.Year ? [] : await einnahmen.ZeilenAsync(jahr, ct))
            .GroupBy(z => z.Nummer).ToDictionary(x => x.Key, x => x.First().Kunde);
        var letzte = zugeflossen.Select(e => new LetzteBuchung(e.Bezahlt!.Value,
                kunden.TryGetValue(e.Beleg, out var k) ? $"{e.Beleg} · {k}" : e.Beleg, e.Betrag))
            .Concat(imJahr.Select(a => new LetzteBuchung(a.Bezahlt, a.AnlageId is null ? a.Text : $"{a.Text} → Anlage", a.AnlageId is null ? -a.Betrag : null)))
            .OrderByDescending(b => b.Datum).Take(6).ToList();

        return new Uebersicht(jahr, stichtag, laufend, svs, ku, einnahmenSumme, zugeflossen.Count, ausgabenSumme,
            imJahr.Count(a => a.AnlageId == null), afa + abgang, anlagenZahl, gewinn, wiederkehrend, aufgaben, letzte, gelb, rot);
    }
}
