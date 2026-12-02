using Buchhaltung.Data.Entities;
using Buchhaltung.Engine.Rechnungen;
using Microsoft.EntityFrameworkCore;

namespace Buchhaltung.Data.Dienste;

/// <summary>Kundenstamm für Rechnungen und Arbeitszeit. Kunden werden nie gelöscht, nur inaktiv gesetzt.</summary>
public sealed class KundenDienst(BuchhaltungDb db, TimeProvider zeit)
{
    public Task<List<Kunde>> ListeAsync(bool auchInaktive = false, CancellationToken ct = default) =>
        db.Kunden.AsNoTracking().Where(k => auchInaktive || k.Aktiv).OrderBy(k => k.Name).ToListAsync(ct);

    public Task<Kunde?> LadenAsync(int id, CancellationToken ct = default) =>
        db.Kunden.AsNoTracking().SingleOrDefaultAsync(k => k.Id == id, ct);

    /// <summary>Legt einen Kunden an oder ändert ihn (Id 0 = neu). Liefert die Id.</summary>
    public async Task<int> SpeichernAsync(Kunde k, string von, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(k.Name)) throw new InvalidOperationException("Der Kunde braucht einen Namen.");
        k.Name = k.Name.Trim();
        if (k.Id == 0)
        {
            k.AngelegtAmUtc = zeit.GetUtcNow().UtcDateTime;
            db.Kunden.Add(k);
            await db.SaveChangesAsync(ct);
            Protokoll.Schreiben(db, zeit, von, "Kunde", k.Id, "angelegt", k.Name);
        }
        else
        {
            var alt = await db.Kunden.SingleAsync(x => x.Id == k.Id, ct);
            var aenderungen = Unterschiede(alt, k);
            if (aenderungen.Length == 0) return k.Id;
            db.Entry(alt).CurrentValues.SetValues(k);
            alt.AngelegtAmUtc = db.Entry(alt).OriginalValues.GetValue<DateTime>(nameof(Kunde.AngelegtAmUtc));
            Protokoll.Schreiben(db, zeit, von, "Kunde", k.Id, "geändert", aenderungen);
        }
        await db.SaveChangesAsync(ct);
        return k.Id;
    }

    public static Rechnungsempfaenger Empfaenger(Kunde k) => new(k.Name, k.Strasse, k.Plz, k.Ort, k.Land, k.Uid);

    private static string Unterschiede(Kunde a, Kunde b)
    {
        var teile = new List<string>();
        void Pruefen(string feld, object? x, object? y) { if (!Equals(x, y)) teile.Add($"{feld}: {x ?? "(leer)"} → {y ?? "(leer)"}"); }
        Pruefen("Name", a.Name, b.Name); Pruefen("Straße", a.Strasse, b.Strasse); Pruefen("PLZ", a.Plz, b.Plz); Pruefen("Ort", a.Ort, b.Ort);
        Pruefen("Land", a.Land, b.Land); Pruefen("UID", a.Uid, b.Uid); Pruefen("E-Mail", a.Email, b.Email);
        Pruefen("Stundensatz", a.Stundensatz, b.Stundensatz); Pruefen("Aktiv", a.Aktiv, b.Aktiv);
        return string.Join("; ", teile);
    }
}
