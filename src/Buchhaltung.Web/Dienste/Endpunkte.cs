using Buchhaltung.Data.Dienste;
using Buchhaltung.Web.Sicherheit;

namespace Buchhaltung.Web.Dienste;

/// <summary>Downloads: Rechnungs-PDF, Belege, Stundennachweis, CSV der Arbeitszeit und Auswertungen (CSV, Excel, Paket).</summary>
public static class Endpunkte
{
    public static void Abbilden(WebApplication app)
    {
        // Rechnungs-PDF: standardmäßig im Browser anzeigen (inline). Mit „attachment“ öffnete der Knopf (target=_blank) nur kurz
        // einen leeren Tab, der sofort wieder zuging, und das PDF landete unbemerkt im Download-Ordner. ?herunterladen=true lädt herunter.
        app.MapGet("/rechnungen/{id:int}/pdf", async (int id, bool? herunterladen, RechnungDienst dienst, HttpContext http, CancellationToken ct) =>
        {
            try
            {
                var (inhalt, name) = await dienst.PdfAsync(id, ct);
                return Pdf(http, inhalt, name, herunterladen == true);
            }
            catch (InvalidOperationException e)
            {
                return Results.Problem(e.Message, statusCode: StatusCodes.Status409Conflict);
            }
        });

        // Beleg ansehen (PDF/Bild im Browser). Inhalt wird gegen die Prüfsumme geprüft; fremde Inhalte laufen in einer Sandbox.
        app.MapGet("/belege/{id:int}", async (int id, bool? herunterladen, AusgabenDienst ausgaben, HttpContext http, CancellationToken ct) =>
        {
            try
            {
                var (inhalt, beleg) = await ausgaben.BelegLesenAsync(id, ct);
                http.Response.Headers["X-Content-Type-Options"] = "nosniff";
                http.Response.Headers.ContentSecurityPolicy = "sandbox; default-src 'none'; img-src 'self' data:; style-src 'unsafe-inline'; object-src 'self'";
                return herunterladen == true
                    ? Results.File(inhalt, beleg.Typ, beleg.Dateiname)
                    : Results.File(inhalt, beleg.Typ);
            }
            catch (InvalidOperationException e)
            {
                return Results.Problem(e.Message, statusCode: StatusCodes.Status409Conflict);
            }
        });

        // Anhang aus dem Postfach ansehen (noch nicht gebucht). Gleiche Schutzregeln wie bei den Belegen.
        app.MapGet("/postfach/anhang/{id:int}", async (int id, bool? herunterladen, PostfachDienst postfach, HttpContext http, CancellationToken ct) =>
        {
            try
            {
                var (inhalt, anhang) = await postfach.AnhangLesenAsync(id, ct);
                http.Response.Headers["X-Content-Type-Options"] = "nosniff";
                http.Response.Headers.ContentSecurityPolicy = "sandbox; default-src 'none'; img-src 'self' data:; style-src 'unsafe-inline'; object-src 'self'";
                return herunterladen == true ? Results.File(inhalt, anhang.Typ, anhang.Dateiname) : Results.File(inhalt, anhang.Typ);
            }
            catch (InvalidOperationException e)
            {
                return Results.Problem(e.Message, statusCode: StatusCodes.Status409Conflict);
            }
        });

        // Schrift Inter aus dem Programm (dieselbe wie im PDF), damit die Rechnungsvorschau genau wie das PDF umbricht und aussieht.
        app.MapGet("/schriften/{name}", (string name, HttpContext http) =>
        {
            if (name is not ("Inter-Regular.ttf" or "Inter-Bold.ttf")) return Results.NotFound();
            var s = typeof(PdfSatz).Assembly.GetManifestResourceStream(name);
            if (s is null) return Results.NotFound();
            http.Response.Headers.CacheControl = "private, max-age=604800";
            return Results.Stream(s, "font/ttf");
        });

        // Firmenlogo für Kopf und Einstellungen (nur angemeldet). Die Adresse trägt die Prüfsumme, daher lange zwischenspeichern.
        app.MapGet("/einstellungen/logo", async (EinstellungDienst einstellungen, HttpContext http, CancellationToken ct) =>
        {
            if (await einstellungen.LogoAsync(ct) is not { } logo) return Results.NotFound();
            http.Response.Headers.CacheControl = "private, max-age=31536000, immutable";
            http.Response.Headers["X-Content-Type-Options"] = "nosniff";
            return Results.File(logo.Inhalt, logo.Typ);
        });

        app.MapGet("/arbeitszeit/nachweis.pdf", async (string? ab, string? kunde, bool? herunterladen, ArbeitszeitDienst zeit, KundenDienst kunden,
            EinstellungDienst einstellungen, TimeProvider uhr, HttpContext http, CancellationToken ct) =>
        {
            var (zeilen, name, von) = await Auswahl(ab, kunde, zeit, kunden, uhr, ct);
            var pdf = Stundennachweis.Pdf(zeilen, name, von, Ortszeit.Heute(uhr), await einstellungen.BriefkopfAsync(ct));
            return Pdf(http, pdf, $"Stundennachweis {name} ab {von:yyyy-MM-dd}.pdf", herunterladen == true);
        });

        app.MapGet("/arbeitszeit/export.csv", async (string? ab, string? kunde, ArbeitszeitDienst zeit, KundenDienst kunden,
            TimeProvider uhr, CancellationToken ct) =>
        {
            var (zeilen, name, von) = await Auswahl(ab, kunde, zeit, kunden, uhr, ct);
            return Results.File(Stundennachweis.Csv(zeilen), "text/csv; charset=utf-8", $"Arbeitszeit {name} ab {von:yyyy-MM-dd}.csv");
        });
        app.MapGet("/fahrten/{jahr:int}.csv", async (int jahr, FahrtenDienst fahrten, CancellationToken ct) =>
            Results.File(await fahrten.CsvAsync(jahr, ct), "text/csv; charset=utf-8", $"Fahrtenbuch {jahr}.csv"));

        // Vorschau des Eigenbelegs für einen Monat mit offenen Fahrten (beim Buchen wird derselbe Beleg angehängt).
        app.MapGet("/fahrten/{jahr:int}/{monat:int}/eigenbeleg.pdf", async (int jahr, int monat, FahrtenDienst fahrten, EinstellungDienst einstellungen,
            HttpContext http, CancellationToken ct) =>
        {
            var v = (await fahrten.VorschlaegeAsync(Anmeldung.Name(http.User), ct)).SingleOrDefault(x => x.Jahr == jahr && x.Monat == monat);
            if (v is null) return Results.NotFound();
            var pdf = FahrtenbuchPdf.Pdf(await fahrten.MonatAsync(jahr, monat, ct), v, await einstellungen.BriefkopfAsync(ct));
            return Pdf(http, pdf, FahrtenbuchPdf.Dateiname(v), false);
        });

        app.MapGet("/fristen.ics", async (FristenDienst fristen, HttpContext http, CancellationToken ct) =>
            Results.File(System.Text.Encoding.UTF8.GetBytes(await fristen.IcsAsync(Anmeldung.Name(http.User), ct)), "text/calendar; charset=utf-8", "Fristen Buchhaltung.ics"));

        app.MapGet("/auswertungen/{jahr:int}.csv", async (int jahr, AuswertungDienst dienst, HttpContext http, CancellationToken ct) =>
            Results.File(await dienst.CsvAsync(jahr, Anmeldung.Name(http.User), ct), "text/csv; charset=utf-8", $"E-A-Rechnung {jahr}.csv"));

        app.MapGet("/auswertungen/{jahr:int}.xlsx", async (int jahr, AuswertungDienst dienst, HttpContext http, CancellationToken ct) =>
            Results.File(await dienst.ExcelAsync(jahr, Anmeldung.Name(http.User), ct),
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"E-A-Rechnung {jahr}.xlsx"));

        app.MapGet("/auswertungen/{jahr:int}/paket.zip", async (int jahr, AuswertungDienst dienst, HttpContext http, CancellationToken ct) =>
        {
            // Erst in eine Zwischendatei (ZipArchive schreibt beim Schließen synchron), die beim Schließen wieder verschwindet.
            var datei = new FileStream(Path.GetTempFileName(), FileMode.Create, FileAccess.ReadWrite, FileShare.None, 81920,
                FileOptions.DeleteOnClose | FileOptions.Asynchronous);
            await dienst.PaketSchreibenAsync(jahr, datei, Anmeldung.Name(http.User), ct);
            datei.Position = 0;
            return Results.File(datei, "application/zip", $"Buchhaltung-{jahr}.zip");
        });
    }

    private static async Task<(List<Zeitzeile> Zeilen, string Name, DateOnly Von)> Auswahl(string? ab, string? kunde, ArbeitszeitDienst zeit,
        KundenDienst kunden, TimeProvider uhr, CancellationToken ct)
    {
        var heute = Ortszeit.Heute(uhr);
        var von = Eingabe.Datum(ab) ?? new DateOnly(heute.Year, heute.Month, 1);
        int? kundeId = int.TryParse(kunde, out var k) ? k : null;
        var intern = kunde == "intern";
        var zeilen = (await zeit.ZeilenAsync(von, kundeId, intern, ct)).Where(z => z.Posten.Minuten is not null).ToList();
        var name = intern ? "Intern" : kundeId is { } id ? (await kunden.LadenAsync(id, ct))?.Name ?? "?" : "alle Kunden";
        return (zeilen, name, von);
    }

    /// <summary>
    /// Liefert ein selbst erzeugtes PDF aus. Ohne <paramref name="herunterladen"/> „inline“ (Anzeige im PDF-Betrachter des Browsers),
    /// der Dateiname wird trotzdem mitgegeben, damit „Speichern“ im Betrachter den richtigen Namen vorschlägt.
    /// </summary>
    internal static IResult Pdf(HttpContext http, byte[] inhalt, string dateiname, bool herunterladen)
    {
        if (herunterladen) return Results.File(inhalt, "application/pdf", dateiname, enableRangeProcessing: false);
        var kopf = new Microsoft.Net.Http.Headers.ContentDispositionHeaderValue("inline");
        kopf.SetHttpFileName(dateiname);
        http.Response.Headers.ContentDisposition = kopf.ToString();
        http.Response.Headers["X-Content-Type-Options"] = "nosniff";
        return Results.File(inhalt, "application/pdf", enableRangeProcessing: false);
    }
}
