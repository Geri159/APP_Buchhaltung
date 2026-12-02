# Schnittstelle DoubleOut → Buchhaltung

Auftrag für das DoubleOut-Projekt (Geri159/APP_TournamentSystem). Dieses Dokument ist eigenständig: Es beschreibt, was DoubleOut
bauen muss, damit die Buchhaltung (eigene App, eigene Datenbank) die Rechnungen des Betreibers abholen kann. Die Buchhaltung ersetzt
damit den CSV-Import von `/betrieb/vertraege/export.csv`.

## 1. Rahmen

- **Nur die Hauptinstanz** (`Betrieb__Konsole` gesetzt, Verträge & Rechnungen eingeschaltet). In allen anderen Instanzen antworten die
  Endpunkte mit 404, auch mit Schlüssel.
- **Nur lesend**, mit einer Ausnahme: Zahlungen zurückmelden (Abschnitt 4.5), und nur wenn die Buchhaltung auf demselben Server läuft.
- Datenquelle sind die bestehenden Tabellen `Rechnungen`, `Zahlungseingaenge` und `Kunden`. Neue Tabellen sind nicht nötig.
- Die Buchhaltung ruft ab (Pull). DoubleOut ruft die Buchhaltung nie auf.
- Neue Datei z. B. `Dienste/Geschaeft/BuchhaltungEndpunkte.cs`, Präfix `/api/buchhaltung`, mit Tests wie die übrigen Endpunkte.

## 2. Schlüssel und Zugriffswege

### Einstellungen in DoubleOut

| Schlüssel (env / Betriebswert) | Bedeutung |
|---|---|
| `Buchhaltung__Schluessel` | Gemeinsamer Schlüssel, mindestens 32 Zeichen. Fehlt er, ist die Schnittstelle aus (alle Endpunkte 404). Als **geheimer Betriebswert** in `Betriebswerte.Alle` eintragen (Gruppe „Buchhaltung“), damit er auch über `/verwaltung/betrieb-einstellungen` gesetzt werden kann. |
| `Buchhaltung__Zugriff` | `Lokal` (Vorgabe), `Netz` oder `Https`, siehe unten. |
| `Buchhaltung__ErlaubteAdressen` | Optional: IPv4-Adressen der Buchhaltung, durch Beistrich getrennt. Ist die Liste gesetzt, werden andere Absender mit 404 abgewiesen. |

Header bei jedem Aufruf: **`X-Buchhaltung-Schluessel: <Schlüssel>`**. Vergleich mit `CryptographicOperations.FixedTimeEquals`
(wie `X-Betrieb-Schluessel`). Bewusst ein eigener Schlüssel, nicht `Betrieb__Schluessel`: Die Buchhaltung darf nur Rechnungen lesen,
nicht die Instanzen steuern.

### Zugriffswege

| `Buchhaltung__Zugriff` | Erlaubte Aufrufe | Buchhaltung stellt ein |
|---|---|---|
| `Lokal` | Nur direkt von 127.0.0.1/::1 an Kestrel, **ohne** `X-Forwarded-For` (also nicht über nginx), wie `BetriebEndpunkte.DirektAmServer`. | „Gleicher Server“, `http://127.0.0.1:5100` |
| `Netz` | Zusätzlich direkt von einer privaten IPv4 (10.x, 172.16–31.x, 192.168.x), ohne nginx. DoubleOut muss dafür auch auf der internen Adresse lauschen (z. B. `ASPNETCORE_URLS=http://127.0.0.1:5100;http://192.168.100.10:5100`). Die Firewall der VM lässt Port 5100 nur von der Buchhaltungs-VM zu; zusätzlich `Buchhaltung__ErlaubteAdressen` setzen. | „Andere VM am eigenen Server“, z. B. `http://192.168.100.10:5100` |
| `Https` | Zusätzlich über nginx, aber nur mit `X-Forwarded-Proto: https`. Die Absenderadresse kommt dann aus `X-Forwarded-For` (nginx setzt sie, `ForwardedHeaders` wie bisher). Empfohlen: `Buchhaltung__ErlaubteAdressen` auf die feste IP des Buchhaltungs-Servers. | „Anderer Server, über HTTPS“, `https://service.double-out.at` |

Zahlungen zurückmelden (4.5) geht **nur** über den Weg `Lokal`, also direkt von 127.0.0.1 ohne nginx, unabhängig von der Einstellung.

## 3. Format

- JSON, UTF-8, `camelCase`, Nullwerte weglassen (wie `Firmenangaben.Json`).
- Datum `"2027-06-01"` (ISO, ohne Zeit). Zeitpunkte UTC mit `Z`: `"2027-06-01T08:15:00Z"`.
- Beträge als JSON-Zahl mit zwei Nachkommastellen (`380.00`), Gutschrift und Storno negativ, wie in der Tabelle.
- Antworten mit `Cache-Control: no-store`.
- Fehler immer als `{ "fehler": "Text auf Deutsch" }` mit passendem Statuscode (Abschnitt 5).

### Rechnung (Listenform)

```json
{
  "nummer": "2027-0012",
  "art": "Rechnung",
  "datum": "2027-06-01",
  "faellig": "2027-06-15",
  "kunde": {
    "id": "0193f1c2-…",
    "name": "DC Power Dart",
    "land": "AT",
    "uid": "ATU12345678",
    "strasse": "Hauptstraße 1",
    "plz": "6020",
    "ort": "Innsbruck",
    "email": "kassier@example.at"
  },
  "leistung": "Jahresabo 2027/28",
  "leistungVon": "2027-06-01",
  "leistungBis": "2028-05-31",
  "netto": 380.00,
  "umsatzsteuer": 0.00,
  "brutto": 380.00,
  "steuerfall": "Kleinunternehmer",
  "stand": "teilweise bezahlt",
  "bezahlt": 200.00,
  "bezug": null,
  "storniertDurch": null,
  "zahlungen": [
    { "id": "0193f1c3-…", "datum": "2027-06-10", "betrag": 200.00, "notiz": "Bank" }
  ],
  "pruefsumme": "9f2c…(SHA-256, 64 Zeichen klein)",
  "geaendertAm": "2027-06-10T09:02:11Z"
}
```

| Feld | Quelle in DoubleOut |
|---|---|
| `nummer` | `Rechnung.Nummer` (eindeutig, Schlüssel für die Buchhaltung) |
| `art` | Wie im CSV: `"Storno"` bei `Anlass == Storno`, sonst `"Gutschrift"` bei `IstGutschrift`, sonst `"Rechnung"` |
| `datum`, `faellig`, `leistungVon`, `leistungBis` | gleichnamige Spalten |
| `kunde` | `Kunde` (Id als stabile Kennung, Name wie in DoubleOut, `email` = `RechnungsEmail`) |
| `leistung` | `Rechnung.Titel` |
| `netto`, `umsatzsteuer`, `brutto` | `Netto`, `Steuer`, `Betrag` |
| `steuerfall` | `Rechnung.Steuerfall` (Kurztext wie im CSV) |
| `stand` | `Zahlungen.Text(Zahlungen.Stand(…))`, also `offen`, `teilweise bezahlt`, `bezahlt`, `überfällig`, `gemahnt`, `storniert`, `Gutschrift` |
| `bezahlt` | Summe aller Zahlungen (Rückerstattungen negativ) |
| `bezug` | Nummer der Rechnung, auf die sich eine Gutschrift/ein Storno bezieht (`BezugId`) |
| `storniertDurch` | Nummer der Gutschrift, die diese Rechnung storniert (`StorniertDurchId`) |
| `zahlungen` | **alle** Zahlungseingänge einzeln mit Id, Datum und Betrag. Das ist der wichtigste Unterschied zum CSV, das nur das letzte Zahlungsdatum hat; für das Zuflussprinzip braucht die Buchhaltung jedes Datum. |
| `pruefsumme` | `Rechnung.Pruefsumme` |
| `geaendertAm` | Größter Wert aus `ErstelltAm`/`GeaendertAm` der Rechnung **und** ihrer Zahlungen. Eine neue Zahlung muss die Rechnung wieder „geändert“ machen, auch wenn die Zeile `Rechnungen` selbst unverändert bleibt. |

## 4. Endpunkte

### 4.1 `GET /api/buchhaltung/ping`

Prüft Weg und Schlüssel, liefert keine Rechnungsdaten.

```json
{ "instanz": "doubleout", "version": "1.4.0", "zeit": "2027-06-10T09:05:00Z" }
```

### 4.2 `GET /api/buchhaltung/rechnungen?seit=<Zeitpunkt>`

Alle Rechnungen, Gutschriften und Stornos mit `geaendertAm > seit`, sortiert nach `geaendertAm`, dann `nummer`, in der Listenform.
Ohne `seit` alle. Antwort:

```json
{ "stand": "2027-06-10T09:05:00Z", "rechnungen": [ … ] }
```

- `stand` ist die Serverzeit **vor** der Abfrage. Die Buchhaltung gibt ihn beim nächsten Mal als `seit` zurück (sie zieht selbst ein
  paar Minuten ab, Doppeltes ist harmlos).
- Keine Seiten nötig (wenige hundert Rechnungen im Jahr). Ab 1000 Treffern `"weitere": true` und nur die ersten 1000 liefern; die
  Buchhaltung fragt dann mit dem `geaendertAm` der letzten Zeile weiter.
- Optional `?jahr=JJJJ` (Rechnungsdatum im Kalenderjahr), für den ersten Abgleich eines Jahres.

### 4.3 `GET /api/buchhaltung/rechnungen/{nummer}`

Eine Rechnung in Listenform plus der eingefrorene Inhalt:

```json
{ "rechnung": { …Listenform… }, "inhalt": { …Rechnungsinhalt… }, "inhaltRoh": "<Rechnung.Inhalt unverändert als String>" }
```

- `inhalt` ist `Rechnung.Inhalt` als JSON-Objekt eingebettet (nicht neu serialisiert, also nicht über `Rechnungsinhalt.Schreiben()`).
- `inhaltRoh` ist derselbe Text als String, Byte für Byte wie in der Datenbank. Die Buchhaltung prüft
  `SHA-256(UTF-8(inhaltRoh)) == pruefsumme` (Hex klein, wie `GeschaeftRechnungen.Pruefsumme`) und legt den Text so ab.
- Die Nummer kommt URL-kodiert. 404, wenn es sie nicht gibt.

### 4.4 `GET /api/buchhaltung/rechnungen/{nummer}/beleg`

Der Beleg zur Ablage in der Buchhaltung: `text/html; charset=utf-8` aus `RechnungHtml`, also dieselbe eigenständige HTML-Datei wie
im Jahresarchiv (Bilder als `data:`, ohne Markierung). Header `X-Pruefsumme: <Rechnung.Pruefsumme>`. Wenn DoubleOut später ein
Server-PDF für Betreiber-Rechnungen hat: `Accept: application/pdf` liefert dann das PDF, sonst bleibt es bei HTML.

### 4.5 `POST /api/buchhaltung/rechnungen/{nummer}/zahlungen` (nur gleicher Server)

Die Buchhaltung meldet eine Zahlung aus dem Bankabgleich. Nur über den Weg `Lokal` (Abschnitt 2), sonst 404.

```json
{ "datum": "2027-06-10", "betrag": 180.00, "referenz": "Bank:3f9a…", "notiz": "Sparkasse, Kontoauszug 2027/23" }
```

- Legt einen `Zahlungseingang` an mit `Notiz` = `"Buchhaltung " + referenz`, bei mitgeschickter Notiz `"Buchhaltung " + referenz + " · " + notiz`
  (genau so, die Buchhaltung erkennt ihre Zahlung daran), Eintrag im Geschäftsprotokoll (Bereich
  „Zahlung“, Von „Buchhaltung“), danach dieselben Folgen wie eine von Hand erfasste Zahlung (Stand, Lizenzschlüssel nach Zahlung).
- **Idempotent über `referenz`:** Gibt es zu dieser Rechnung schon eine Zahlung mit derselben Referenz, wird nichts angelegt und die
  vorhandene zurückgegeben (200). Neu angelegt: 201. Antwort ist jeweils die Rechnung in Listenform.
- `betrag` ungleich 0, negativ = Rückerstattung. Gleiche Prüfungen wie beim Erfassen von Hand; verstößt etwas dagegen: 422 mit Text.
- Stornierte Rechnung: 409.

### 4.6 `GET /api/buchhaltung/kunden`

Alle Vertragskunden (Tabelle `Kunden`), **auch ohne Rechnung**, z. B. im Testzeitraum. Die Buchhaltung legt fehlende im Kundenstamm
an und ergänzt bei vorhandenen nur leere Felder; sie löscht und überschreibt nichts. Sortiert nach `name`, keine Seiten.

```json
{
  "stand": "2027-06-10T09:05:00Z",
  "kunden": [
    {
      "id": "0193f1c2-…",
      "name": "DC Power Dart",
      "land": "AT",
      "uid": "ATU12345678",
      "strasse": "Hauptstraße 1",
      "plz": "6020",
      "ort": "Innsbruck",
      "email": "kassier@example.at",
      "abschluss": "2026-11-20",
      "gekuendigtZum": null
    }
  ]
}
```

| Feld | Quelle in DoubleOut |
|---|---|
| `id`, `name`, `land`, `uid`, `strasse`, `plz`, `ort`, `email` | wie `kunde` in der Listenform (Abschnitt 3), `email` = `RechnungsEmail` |
| `abschluss` | `Kunde.Abschluss` |
| `gekuendigtZum` | `Kunde.KuendigungZum` (leer, solange nicht gekündigt) |

Gekündigte und stillgelegte Kunden kommen mit, damit ältere Rechnungen ihren Kunden finden. Kennt DoubleOut den Aufruf noch nicht (404),
nimmt die Buchhaltung wie bisher nur die Kunden aus den Rechnungen.

## 5. Statuscodes

| Code | Wann |
|---|---|
| 200 / 201 | in Ordnung / Zahlung neu angelegt |
| 400 | Parameter unlesbar (z. B. `seit` kein Zeitpunkt, JSON fehlerhaft) |
| 401 | Weg erlaubt, aber Schlüssel fehlt oder falsch |
| 404 | Schnittstelle aus, falsche Instanz, Weg oder Absender nicht erlaubt, Rechnung unbekannt |
| 409 | Zahlung auf stornierte Rechnung |
| 422 | Zahlung fachlich abgewiesen |
| 429 | Mehr als 10 falsche Schlüssel je Minute von einer Adresse; dann 15 Minuten Sperre (im Speicher) |
| 503 | Datenbank nicht erreichbar |

Jeder abgewiesene Schlüssel wird mit Absenderadresse geloggt, der Schlüssel selbst nie.

## 6. Was in der Buchhaltung einzustellen ist

Einstellungen → „Verbindung zu DoubleOut“:

1. **Art:** passend zu `Buchhaltung__Zugriff` (Tabelle in Abschnitt 2).
2. **Adresse:** `http://127.0.0.1:5100`, die interne Adresse der DoubleOut-VM oder `https://service.double-out.at`.
3. **Schlüssel:** derselbe Wert wie `Buchhaltung__Schluessel` in DoubleOut. Er wird in der Buchhaltung verschlüsselt gespeichert.
4. **Abholen:** stündlich, täglich oder nur von Hand.

Die Buchhaltung übernimmt Rechnungen über die Nummer, überschreibt nichts Gebuchtes (Abweichungen werden gemeldet), legt Zahlungen
je Zahlungs-Id einzeln an und ersetzt damit die per CSV importierten Zahlungen derselben Rechnung. Zahlungen zurückmelden schaltet sie
nur bei „Gleicher Server“ ein.

## 7. Abnahme

- Ohne `Buchhaltung__Schluessel`: alle Endpunkte 404.
- Falscher Schlüssel: 401, ab dem 11. Versuch in der Minute 429.
- Aufruf über nginx bei `Lokal`: 404. Bei `Https` ohne `X-Forwarded-Proto: https`: 404.
- Neue Teilzahlung auf eine alte Rechnung: Die Rechnung erscheint beim nächsten `?seit=` wieder, mit beiden Zahlungen.
- `SHA-256(inhaltRoh)` stimmt mit `pruefsumme` für alle Rechnungen im Archiv überein.
- Dieselbe Zahlung zweimal melden: einmal 201, dann 200, nur ein Zahlungseingang.
- `/kunden` liefert auch einen Kunden im Testzeitraum ohne Rechnung.
- Vereinsinstanz mit gesetztem Schlüssel: 404.
- Eintrag in `CHANGELOG.md`, Betriebshandbuch-Kapitel zur Einrichtung (Schlüssel erzeugen, z. B. `openssl rand -base64 48`).
