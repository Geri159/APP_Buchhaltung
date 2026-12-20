# Änderungen

Neueste Version oben. Format: [Keep a Changelog](https://keepachangelog.com/de/1.1.0/),
Versionsnummern nach dem Schema Haupt.Neben.Korrektur.

## [Unveröffentlicht]
### Geändert
- Einstellungen übersichtlicher: vier Bereiche mit Überschrift und Sprungleiste oben (Firma und Auftritt, Steuer und
  Rechnungen, E-Mail und Verbindungen, System), Karten paarweise gleich hoch. Der E-Mail-Betrieb geht über die ganze
  Breite und ist zweispaltig (Versand | Zugang und Postfach), das Farbschema steht in einer Zeile. Am Handy einspaltig
  ohne Querscrollen. Funktion unverändert.
### Behoben
- Fahrtenbuch: Nach der Gegenbuchung einer Ausgabe „Kilometergeld …“ blieben deren Fahrten als „gebucht“ gesperrt, der Monat
  ließ sich nicht korrigiert neu buchen. Jetzt sind die Fahrten danach wieder offen (änderbar, neu buchbar zum Monatsende); je
  Fahrt und für den Monat steht im Protokoll, mit welcher Ausgabe sie gebucht waren.
- Einnahmen und Rechnungen: Die Liste passt ohne Querbalken auf den Bildschirm (auch bei 1024 px und am Handy). Einnahmen:
  Art und Quelle stehen klein unter der Nummer, Land und Steuerfall unter dem Kunden, die Karten „Letzter Import“ und
  „Später: automatisch“ stehen unter der Liste statt daneben. Rechnungen: Spalte „Quelle“ entfällt (war immer „eigene“).
  Der Stand ist eine kurze Plakette (offen, überfällig, bezahlt …) mit Fälligkeit, Datum oder Bezug klein darunter.
- Am Handy werden die Listen bei Einnahmen, Rechnungen, Arbeitszeit, Artikel & Lager und Grenzwerte als Karten je Zeile
  gezeigt statt als breite Tabelle. Lange Wörter in Tabellen werden getrennt (z. B. in „Vergleich Pauschalierung“).
- Server: Die App blieb gestoppt (502), nachdem das automatische Ubuntu-Update MySQL neu gestartet hatte. Der Dienst hing mit
  `Requires=mysql.service` an MySQL und wurde mitgestoppt, aber nicht wieder gestartet. Jetzt `Wants=` und `Restart=always`;
  das Update aus der App startet die App außerdem in jedem Fall wieder (auch bei Abbruch). Bestehende Server nachrüsten:
  docs/einrichtung-mini-pc.md, Abschnitt 7.
- Einstellungen, Karten „Firmenlogo“ und „App-Symbol“: Der Knopf „Datei wählen“ öffnete keinen Dateidialog (die Knopfreihe lag
  über dem unsichtbaren Datei-Feld). Klicks darauf gehen jetzt zum Datei-Feld durch, „Entfernen“ funktioniert weiter.
### Neu
- Ausgaben: Seite „Fehlende Belege“ (Ausgaben → Fehlende Belege, auch aus „Zu erledigen“) mit allen Ausgaben der letzten 7 Jahre
  ohne Beleg, ältere zuerst, und „Beleg nachreichen“ direkt in der Zeile. Erinnerungs-Mail an die Adresse der
  Fristen-Erinnerung: eine Sammel-Mail mit allen Ausgaben, deren Beleg nach 14 Tagen noch fehlt, höchstens alle 7 Tage
  (beides einstellbar, abschaltbar). Wiederkehrende Anteile mit Eigenbeleg zählen jetzt auch in der Übersicht und im Menü nicht
  mehr als „ohne Beleg“.
- Kleinunternehmergrenze: Die Ampel kennt jetzt die Toleranz (Grenzwert „KleinunternehmerToleranz“). Über der Grenze, aber
  höchstens bis zur Toleranz: Befreiung gilt bis 31.12., ab dem Folgejahr mit Umsatzsteuer; über der Toleranz endet sie sofort
  [prüfen]. Die Übersicht zeigt ab Gelb einen Hinweis, was das bedeutet. Beim Bearbeiten einer Rechnung warnt ein Hinweis, wenn
  sie den hochgerechneten Umsatz des Jahres auf Gelb, Rot oder über die Grenze bringt. Wechselt die Ampel des laufenden Jahres
  auf eine ernstere Stufe, kommt eine Mail an die Adresse der Fristen-Erinnerung (je Stufe einmal, stündlich geprüft).
- Auswertungen: „Umsatz je Kunde“ für das gewählte Jahr. Je Kunde gestellte Rechnungen (eigene und DoubleOut, nach
  Rechnungsdatum, Stornos heben sich auf), im Jahr bezahlt (Zufluss), heute offen, Stunden (davon pauschal und noch offen),
  effektiver Stundensatz (gestellt je verrechneter oder pauschaler Stunde, gelb, wenn er unter dem hinterlegten Satz liegt)
  und Anteil am Umsatz. DoubleOut-Rechnungen ohne gemerkte Kunden-Nummer werden über den Namen zugeordnet.
- Startseite: Karte „Steuer-Rücklage“ mit dem Betrag, der jeden Monat für Einkommensteuer und SVS zur Seite gehört. Grundlage ist
  die Steuer-Vorschau (hochgerechneter Gewinn, Lohn, ESt-Vorauszahlungen, bezahlte SVS-Beiträge, gewählte Gewinnermittlung).
  Aufgeteilt in SVS-Nachzahlung (samt Zuschlag ohne Überschreitungserklärung) und Einkommensteuer. Neues Feld „Schon
  zurückgelegt“ (auf der Startseite und in der Steuer-Vorschau, je Jahr): Der Betrag je Monat rechnet nur noch mit dem, was
  fehlt; die Menükachel „Steuer-Vorschau“ zeigt, wie viel schon zurückgelegt ist [prüfen].
- Steuer-Vorschau: Vergleich „Echte Ausgaben oder Pauschalierung?“. Rechnet Gewinn, SVS-Beiträge und Einkommensteuer mit den
  echten Ausgaben (samt AfA und Kilometergeld), mit der Kleinunternehmerpauschalierung (§ 17 Abs. 3a EStG, 20 % für
  Dienstleistungsbetriebe bzw. 45 %, mit Höchstbetrag) und mit der Basispauschalierung (§ 17 Abs. 1, Wareneinkauf zusätzlich),
  zeigt die günstigste Variante, die Ersparnis und bis zu welchen echten Ausgaben sich die Pauschale lohnt. Die
  Gewinnermittlung wird je Jahr gewählt und gespeichert; die Vorschau rechnet dann damit. Nur Vorschau, keine Buchung [prüfen].
- Neue Grenzwerte je Jahr: Höchstbeträge der Kleinunternehmerpauschale (11.000 € / 24.750 €), Höchstbetrag (63.000 €) und
  Umsatzgrenze (420.000 €) der Basispauschalierung, Umsatzgrenze der SVS-Ausnahme für Kleinunternehmer (55.000 € brutto).
- Grenzwert-Vorlage kann Werte für ein bestimmtes Jahr enthalten; der ESt-Tarif 2027 (13.846 / 22.491 / 37.285 / 71.960 /
  107.236 €, WKO-Gründerservice Dez. 2026) wird beim Anlegen von 2027 statt der Vorjahreswerte vorgeschlagen [prüfen].
- Steuer-Vorschau warnt, wenn der hochgerechnete Gewinn die SVS-Grenze (6.613,20 €) erreicht oder der Umsatz über der
  Umsatzgrenze der Ausnahme liegt: dann kommt die Vollversicherung. Kurz davor (ab „Ampel gelb“) ein Hinweis.
- Fahrtenbuch: **Fahrt per Standort** am Handy (PWA). Bei Abfahrt und Ankunft einmal den Standort antippen; die App schlägt
  Anschriften (Reverse-Geocoding) und die Strecke über OpenRouteService (HeiGIT) vor. Die begonnene Fahrt liegt in der Datenbank
  (neue Tabelle `LaufendeFahrten`) und übersteht Neuladen und Schließen der App; „Ankunft neu bestimmen“ und „Fahrt abbrechen“ gehen
  jederzeit. Zweck und Kunde trägt man selbst ein, Kilometer bleiben vor dem Speichern änderbar. Die berechnete Strecke bleibt bei der
  Fahrt als Nachweis (`KmBerechnet`), eine Abweichung steht im Protokoll. Hinweise bei ungenauem Standort, Start = Ziel oder Route
  kürzer als die Luftlinie. Ohne Schlüssel merkt sich die App nur die Koordinaten.
- Fahrtenbuch: **Kilometerstand bei Beginn und Ende** je Fahrt (optional, auch bei Fahrten von Hand). Sind beide da, gelten die
  Kilometer aus der Differenz (maßgeblich, nie verdoppelt); die Route dient dann als Vergleich mit Hinweis bei großer Abweichung
  (ab 15 % und 3 km). Vorschlag für den Beginn ist der Endstand der vorigen Fahrt; Lücken (privat gefahren) und Rückschritte
  (Tippfehler) werden angezeigt. Kilometerstand in Liste, PDF-Eigenbeleg und CSV (auch im Jahrespaket).
- Einstellungen, Karte **Fahrtenbuch: Routendienst**: HeiGIT-Schlüssel, derselbe wie bei DoubleOut (ein Konto je Person),
  Host `api.heigit.org` (verschlüsselt per Data Protection, sonst
  `Routen__OrsSchluessel` aus der Umgebung), Route schnellste/kürzeste [prüfen: welche fürs Kilometergeld zählt], „Verbindung prüfen“.
- Fristenkalender (neuer Menüpunkt „Fristen“): je Jahr Vorschläge für SVS-Beiträge (28.2./31.5./31.8./30.11.),
  ESt-Vorauszahlungen (15.2./15.5./15.8./15.11.) und die Einkommensteuererklärung des Vorjahres (30.4. Papier, 30.6.
  FinanzOnline) aus der Vorlage `fristen.json`; Wochenende und österreichische Feiertage schieben auf den nächsten Werktag
  [prüfen bei der SVS]. Datum, Betrag und Notiz je Frist änderbar, erledigt markieren, eigene Fristen anlegen, nicht passende
  verwerfen (alles im Protokoll). „Demnächst“ mit einstellbarem Vorlauf, Menükachel und „Zu erledigen“, Kalender-Export (.ics)
  und auf Wunsch eine Erinnerungs-Mail je Frist. Termine, die beim Anlegen des Jahres schon vorbei waren, werden nicht angemahnt.
- Jahrespaket für die Steuerberatung (Auswertungen): eigene Karte mit Prüfung vor dem Erstellen (Bank zugeordnet, Ausgaben
  mit Beleg, Grenzwerte bestätigt, Kilometergeld gebucht, Rechnungsentwürfe, E1a-Zuordnung, Jahr abgeschlossen) und einem Knopf.
  Das ZIP enthält zusätzlich Liesmich.txt (Ergebnis, E1a-Kennzahlen, offene Forderungen, was noch offen ist), E1a.csv,
  E-A-Rechnung.csv, Journal.csv (jede Einnahme, Ausgabe und AfA nach Datum), Fahrtenbuch.csv und „Offene Rechnungen 31.12.csv“
  (eigene und DoubleOut-Rechnungen, die am Jahresende offen waren, mit späterem Zahlungsdatum). Offene Punkte hindern das
  Erstellen nicht.
- Fahrtenbuch mit Kilometergeld (neuer Menüpunkt „Fahrtenbuch“): Fahrten mit Datum, Von, Nach, Zweck und Kilometern erfassen,
  „hin und zurück“ zählt doppelt, optional einem Kunden zugeordnet (Kilometer je Kunde im Jahr). Je abgelaufenem Monat schlägt die
  App das Kilometergeld vor und bucht es erst auf Bestätigung als Ausgabe „Fahrt“ (privat bezahlt, zum Monatsletzten, nie ein
  Anlagegut) mit dem Fahrtenbuch des Monats als PDF-Eigenbeleg. Satz je km und Höchst-Kilometer im Jahr stehen als neue
  Grenzwerte (Abschnitt „Fahrten“, Vorschlag 2026: 0,50 €/km, 30.000 km) [prüfen]. Offene Fahrten lassen sich ändern oder verwerfen
  (Protokoll), gebuchte bleiben unverändert. CSV-Export des Fahrtenbuchs; „Zu erledigen“ erinnert an offene Monate.
- Steuer-Vorschau (neue Seite und Menükachel): Hochrechnung von SVS-Nachzahlung und Einkommensteuer fürs Jahr aus dem
  hochgerechneten Gewinn der Übersicht, mit Rücklage je Monat. SVS: Beitragsgrundlage = Gewinn + im Jahr bezahlte SVS-Beiträge,
  Kranken-, Pensionsversicherung und Vorsorge über der Versicherungsgrenze, Unfallversicherung ab dem Monat des Beginns, Hinweis
  und Zuschlag ohne Überschreitungserklärung. ESt: Grundfreibetrag des Gewinnfreibetrags, Veranlagungsfreibetrag neben der
  Anstellung, Mehrsteuer = Tarif(Lohn + Gewinn) − Tarif(Lohn), minus Vorauszahlungen; Lohn (KZ 245) und Vorauszahlungen je Jahr
  als eigene Angabe. Warnung vor der Kleinunternehmergrenze. Vereinfachungen und Schätzwerte sind mit [prüfen] markiert.
- Grenzwerte je Jahr: neue Werte für ESt-Tarif (6 Grenzen, 7 Sätze), Gewinnfreibetrag, Veranlagungsfreibetrag, SVS-Sätze,
  Unfallversicherung je Monat, Höchstbeitragsgrundlage und SVS-Zuschlag, Vorschläge aus den Werten 2026 (BMF/USP, WKO). Die Seite
  zeigt die Werte jetzt in Abschnitten (Grenzen, SVS, Einkommensteuer, Pauschalierung, Ampel). Bestehende Jahre bekommen die neuen
  Werte als Vorschlag beim nächsten Aufruf.
- Mahnwesen für eigene Rechnungen: Überfällige Rechnungen stehen unter Rechnungen oben in „Mahnungen fällig“ mit bisheriger
  und nächster Stufe (Filter „Überfällig“ in der Liste). „Mahnung vorbereiten“ füllt Stufe, neue Frist, Empfänger, Betreff und
  Text; gesendet wird per E-Mail mit der Originalrechnung im Anhang (Versand aus den E-Mail-Einstellungen) oder nur vermerkt
  (Brief, Telefon). Stufen, Tage, Fristen und Texte unter Einstellungen › Mahnwesen (Vorschlag: Zahlungserinnerung 7 Tage nach
  Fälligkeit, 1. und 2. Mahnung je 14 Tage danach, frühestens nach Ablauf der gesetzten Frist). Gutschriften und Teilzahlungen
  mindern den offenen Betrag, stornierte und bezahlte Rechnungen werden nicht gemahnt. Jede Mahnung steht unter der Rechnung
  und im Protokoll, auch ein fehlgeschlagener Versand (zählt nicht als Stufe); die Rechnung bleibt unverändert. Menükachel und
  „Zu erledigen“ zeigen fällige Mahnungen. Mahnspesen und Verzugszinsen rechnet die Buchhaltung nicht [prüfen].
  Neue Tabelle `Mahnungen`, Migration `Mahnwesen`.
- Arbeitszeit: Stunden aus Festpreis-Paketen (z. B. Website für einen Verein) lassen sich als „pauschal / nicht verrechnen“
  markieren, einzeln (P in der Liste) oder gesammelt („Als pauschal markieren …“). Sie bleiben beim Kunden (Übersicht je Kunde,
  Monatskachel, Stundennachweis PDF/CSV), zählen aber nicht als offen und werden nicht für Stundenrechnungen oder die
  DoubleOut-Zuordnung angeboten. Optional mit der eigenen Festpreis-Rechnung: Die Seitenleiste „Festpreis-Aufträge“ zeigt dann
  alle Stunden dazu und den effektiven Stundensatz. Solange nichts verrechnet ist, hebt ↺ bzw. „Pauschal aufheben …“ das wieder
  auf. Jede Änderung steht je Eintrag im Protokoll (alt → neu); ein Storno der Festpreis-Rechnung löst nur den Bezug.
  Neue Migration `PauschaleStunden`.
- Arbeitszeit: Offene Einträge lassen sich nachträglich ändern (✎ in der Liste): Kunde (auch auf „Intern“), Tätigkeit, Tag und
  Zeiten. Die Dauer wird neu auf den Abrechnungstakt gerundet, über Mitternacht geht wie beim Nachtragen. Bei laufender Stoppuhr
  nur Kunde, Tätigkeit und Beginn. Verrechnete (eigene oder DoubleOut-Rechnung) und verworfene Einträge bleiben fest. Jede
  Änderung steht mit altem und neuem Wert im Protokoll (Aktion „geändert“).
- Rechnungen per E-Mail: Bei einer ausgestellten Rechnung „Per E-Mail senden …“ mit Empfänger (E-Mail des Kunden), Betreff und Text
  aus einer Vorlage (Einstellungen, Platzhalter {Art}, {Nummer}, {Datum}, {Betrag}, {Faellig}, {Kunde}, {Firma}); Anhang ist das
  abgelegte PDF (Prüfsumme wird vorher kontrolliert). Jeder Versuch steht unter der Rechnung (Tabelle `Rechnungsversand`) und im
  Protokoll, auch ein fehlgeschlagener. Versand über SMTP mit MailKit wie DoubleOut; Testbetrieb mit „Umleiten an“, an echte
  Empfänger nur mit Haken und nie aus einer Test-Datenbank.
- Postfach der Buchhaltung (wie der Posteingang in DoubleOut): IMAP-Abruf alle 5 Minuten, nur lesend, Mails der letzten 30 Tage.
  Neue Karte „Postfach“ unter Ausgaben: PDF/Bild-Anhänge ansehen, „Als Ausgabe erfassen“ (Beleg landet im Formular) oder als Beleg
  zu einer Ausgabe ohne Beleg nachreichen; Mails erledigen, ignorieren oder zurückholen (Protokoll). Signatur-Bildchen und Mails von
  der eigenen Adresse zählen nicht. Tabellen `Postfach`, `Postfachanhaenge`, Anhänge in der Belegablage unter `postfach/`.
- Einstellungen: neue Karte „E-Mail“ (SMTP, IMAP, Passwort verschlüsselt per Data Protection, leere Felder aus `Mail__…` der
  Umgebung, Vorlage der Rechnungsmail, „Test-Mail senden“, „Postfach jetzt abrufen“).
- App-Symbol mit Banderole: oben das Firmenzeichen, darunter quer eine Banderole in der Akzentfarbe mit dem Namen der App
  („BUCHHALTUNG“, für spätere Firmen-Apps über `App__Banderole` austauschbar). Text bleibt auch im runden Android-Zuschnitt ganz
  sichtbar und wird bei langen Namen kleiner. Neu unter Einstellungen die Karte „App-Symbol“ mit Vorschau und Upload „Logo für
  dunklen Hintergrund“ (Bild `Firma.LogoDunkel`, im Protokoll; dann dunkle Fläche). Ohne dieses Logo: Firmenlogo auf Weiß,
  ohne beide ein „B“ auf dunkler Fläche.
- Update aus der App (wie bei DoubleOut): neue Karte „Programm-Update“ unter Einstellungen mit installierter und bereitliegender
  Version (samt Commit), „Update durchführen“ mit Rückfrage, Stand und Protokoll des letzten Updates. Die App legt nur einen
  Auftrag ab (`/var/lib/buchhaltung/update-auftrag`); `buchhaltung-update.path` startet `buchhaltung-update.sh` als root:
  Sicherung (ohne Sicherung kein Update), bisheriges Programm nach `/opt/buchhaltung/vorher`, Tausch aus `/opt/buchhaltung/bereit`
  mit `rsync --delete`, Neustart, Warten auf Antwort; startet die neue Version nicht, kommt die vorherige automatisch zurück.
  Einrichten mit `tools/update/update-einrichten.sh`. Beim Veröffentlichen entsteht `buchhaltung-version.txt`. Eintrag
  „Update beauftragt“ im Protokoll.
- PowerShell-Skript `tools/update-server.ps1` für den Windows-PC: `git pull`, Ordner `publish` leeren, `dotnet publish`, als
  Archiv hochladen und nach `/opt/buchhaltung/bereit` auspacken; bricht bei jedem Fehler ab. `-Einrichten` richtet das Update aus
  der App am Server ein, `-Jetzt` spielt gleich ein (ohne App). Server und Benutzer aus `BUCHHALTUNG_SERVER`/`BUCHHALTUNG_BENUTZER`.
- Anleitungen veröffentlichen nach `publish` (statt `veroeffentlicht`); Abschnitt 12 „Update“ neu. `.gitattributes`: Server-Dateien
  (`*.sh`, `*.service`, `*.timer`, `*.path`) immer mit LF.
- Installierbare App (PWA): Die Buchhaltung lässt sich über HTTPS (z. B. `https://buchhaltung.TAILNET.ts.net` mit
  `tailscale serve`) auf Android, iPhone/iPad und Windows wie eine App installieren, mit eigenem Symbol und ohne Adressleiste.
  Web-App-Manifest `/app.webmanifest`, Symbole `/app/symbol-180|192|512.png` aus dem Firmenlogo (ohne Logo „B“ in der Farbe des
  Farbschemas), beide ohne Anmeldung abrufbar (nur Firmenname und Logo). Service Worker `sw.js` speichert nur die Seite
  „Keine Verbindung“ (`offline.html`); Seiten, Zahlen und PDFs werden nie am Gerät gespeichert, offline wird nichts gebucht.
  Anleitung `docs/einrichtung-mini-pc.md`: Abschnitt „App installieren“, Test für HTTPS hinter `tailscale serve`.
- Fälschungsschutz-Cookie über HTTPS jetzt ebenfalls `Secure` (wie das Anmelde-Cookie).
- Wiederkehrende Anteile (Strom, Internet, Server …): neue Seite `/ausgaben/anteile` mit Vorlagen (Bezeichnung, Kategorie mit
  E1a-Kennzahl, Prozent der Gesamtkosten oder fixer Betrag, Intervall monatlich bis jährlich oder alle N Monate, erste Fälligkeit,
  optionales Ende, Zahlungsweg, Begründung). Fällige Anteile werden vorgeschlagen (gelber Kreis an der Ausgaben-Kachel, Hinweis auf
  der Ausgaben-Seite, Eintrag in „Zu erledigen“) und erst nach Bestätigung als Ausgabe gebucht: Zahlungsdatum = Stichtag,
  Gesamtkosten der jeweiligen Rechnung änderbar, Beleg optional, Berechnung und Begründung in der Notiz („Eigenbeleg“).
  Einzelne Stichtage lassen sich mit Grund überspringen, Vorlagen pausieren; Änderungen gelten nur für künftige Stichtage.
  Neue Ausgabekategorien „Internet/Telefon“ und „Strom/Energie“ (E1a 9230 [prüfen]). Tabellen `Anteilsvorlagen` und
  `Anteilsstichtage` (Migration `Anteile`), nichts wird gelöscht.
- Artikel & Lager (Zubehör, z. B. gelaserte NFC-Karten): neue Seite `/lager` mit Artikelstamm (ZB-001 …), Bestand mit gleitendem
  Durchschnittspreis, Mindestbestand (gelber Kreis an der Menükachel), Lagerbewegungen und „Bestand korrigieren“ nur mit Grund.
  Rechnungen bekommen „Artikel hinzufügen“ (Preis und Text aus dem Artikelstamm, Hinweis bei zu wenig Bestand, bei reinen Waren
  „Lieferdatum“); Ausstellen bucht ab, ein Storno bucht zum ursprünglichen Einkaufswert zurück. Neue Ausgabekategorie
  „Wareneinkauf“ (E1a 9100, nie Anlagegut) mit Artikelzeilen und Versand nach Betrag aufgeteilt; Gegenbuchung nimmt die Stück
  wieder heraus, Wareneinkäufe ohne Stück (z. B. aus der Bank) lassen sich auf der Lagerseite nachtragen. Auswertungen zeigen die
  Marge je Artikel. Tabellen `Artikel` und `Lagerbewegungen` (Migration `ArtikelUndLager`), nichts wird gelöscht.
- Zugriff über HTTPS ohne SSH-Tunnel: Die App übernimmt Absender und Schema von einem Webserver davor (`X-Forwarded-For/-Proto`,
  nur von 127.0.0.1 oder `Proxy__Adressen`); Vorlage `tools/nginx/buchhaltung.conf`, Dienstdatei `tools/systemd/buchhaltung.service`.
- Eigenständige Anleitung `docs/einrichtung-mini-pc.md` für den Homeserver: VM, Datenbank, Dienst, HTTPS (Tailscale oder nginx),
  DoubleOut-Anbindung je nach Lage der Service-Instanz (Port 5100), Sicherung, Update, Umzug vom Test-VPS.
- Sicherung: `tools/sicherung/` mit Skript (Datenbank, Belege und Schlüsselbund in einem Archiv mit Prüfsumme, Aufräumen,
  Kopie an einen zweiten Ort, ntfy bei Fehlern), Wiederherstellen-Skript und systemd-Timer; Anleitung `docs/sicherung.md`.
- Kunden aus DoubleOut: Beim Abholen kommen Anschrift, E-Mail und UID mit (nur leere Felder werden gefüllt, nichts überschrieben).
  Neuer Aufruf `GET /api/buchhaltung/kunden` holt auch Vertragskunden ohne Rechnung; ältere DoubleOut-Versionen ohne ihn bleiben unterstützt.
- Lösung mit Buchhaltung.Web (Blazor), Buchhaltung.Engine (Rechenkern), Buchhaltung.Data (EF Core, MySQL 8) und Buchhaltung.Tests (xUnit).
- Rechenkern: Grenzwerte je Jahr mit Vorschlägen aus Vorjahr bzw. Vorlage, Einnahmen-Ausgaben-Rechnung nach dem Zuflussprinzip
  (inkl. 15-Tage-Regel), GWG, lineare AfA mit Halbjahresregel, SVS- und Kleinunternehmer-Ampel mit Hochrechnung bis 31.12.
- Tabelle `Grenzwerte` mit Fassungen statt Überschreiben, Vorlage `Vorlagen/grenzwerte.json`.
- Bauen und Testen bei Pull Requests mit Code-Änderungen.
- Eigener Baustein `Buchhaltung.Bankimport`: Leser für Kontoauszüge im Format CAMT.053 (alle gängigen Versionen), mit eindeutigem
  Schlüssel je Buchung gegen Doppelimporte und Saldoprüfung.
- Import des DoubleOut-CSV-Exports: Rechnungen werden zu Einnahmen (bezahlter Teil mit Zahlungsdatum, offener Rest für die Hochrechnung).
- Zuordnungsvorschläge Bankbuchung → Rechnung über Rechnungsnummer im Verwendungszweck bzw. Betrag und Name.
- Rechnungen schreiben: eigener Nummernkreis RE-Jahr-Nummer, Entwurf mit Positionen und Vorschau, Ausstellen friert den Inhalt ein
  (SHA-256) und legt das PDF in der Belegablage ab; Korrektur nur über Stornorechnung oder Gutschrift, Zahlungen erfassen.
- Kundenstamm für Rechnungen und Arbeitszeit (mit Stundensatz), Kunden werden nie gelöscht.
- Arbeitszeit: Stoppuhr am Server, Zeit nachtragen, Rundung auf den Abrechnungstakt, Kennzahlen und Stunden je Kunde, offene Stunden
  in eine Rechnung übernehmen oder einer DoubleOut-Rechnung zuordnen, Stundennachweis als PDF und CSV.
- Protokoll aller Änderungen, Einstellungen als Schlüssel/Wert.
- App-Rahmen mit Kopf und Menü nach dem Mockup, Seiten Rechnungen und Arbeitszeit.
- Installationsanleitung `docs/installation.md` (Test-VPS und eigener Server).
- Anmeldung mit Passwort und Pflicht zum 2. Faktor (Authenticator-App, QR-Code beim Einrichten), 10 Wiederherstellungscodes,
  Sperre nach 5 Fehlversuchen für 15 Minuten, „Angemeldet bleiben“ und „Gerät 30 Tage vertrauen“, jede Anmeldung im Protokoll.
  Seite „Mein Konto“ (Name, Passwort, neue Wiederherstellungscodes, 2. Faktor neu einrichten). Erster Benutzer und Notfall-Zurücksetzen
  über `Erstbenutzer__*` in der Umgebungsdatei. Alle Seiten, PDFs und Exporte nur noch angemeldet.
- Einstellungsseite nach dem Mockup: Firma, Adresse und Kontakt, Steuernummer/UID/IBAN (mit Prüfziffer), Firmenlogo (PNG/JPG, am Server
  neu gezeichnet, in der Datenbank gespeichert, auf Rechnungen und Stundennachweis), Farbschema mit Vorschau, Verbindung zu DoubleOut
  (anderer Server über HTTPS, gleicher Server, andere VM im internen Netz; Schlüssel verschlüsselt; Verbindung testen), Link zu „Mein Konto“.
- „Mein Konto“: allen vertrauten Geräten das Vertrauen entziehen.
- Seite Ausgaben nach dem Mockup: Ausgabe mit Beleg buchen (PDF, JPG, PNG, HEIC, WebP bis 15 MB, Art am Inhalt erkannt, SHA-256, Hinweis
  bei doppeltem Beleg), Zahlungsweg Geschäftskonto/bar/privat, Jahr und Kategorie filtern, Beleg nachreichen, Korrektur nur als
  Gegenbuchung. Über der GWG-Grenze des Zahlungsjahres entsteht ein Anlagegut (A-001 …) mit Nutzungsdauer. Belege im Browser über
  `/belege/{id}` (Prüfsumme geprüft, Sandbox). Tabellen `Belege`, `Ausgaben`, `Anlagen`.
- Seite Bank nach dem Mockup: Kontoauszug CAMT.053 einlesen (Auszug als Beleg abgelegt, doppelte Buchungen erkannt, vorgemerkte
  übersprungen), Vorschläge je Buchung (Rechnung über die Nummer im Verwendungszweck, vorhandene Ausgabe mit gleichem Betrag ±14 Tage,
  neue Ausgabe mit gelernter Kategorie je Gegenpartei, Privat), Bestätigen, Ändern und Rückgängig (als Gegenbuchung). Zähler offener
  Buchungen im Menü. Tabellen `Kontoauszuege`, `Bankumsaetze`.
- Seite Einnahmen: eigene Rechnungen und DoubleOut-Rechnungen in einer Liste mit Filter (offen, bezahlt, Storno/Gutschrift), Zufluss
  und offener Betrag im Jahr. DoubleOut-CSV-Import wird jetzt gespeichert (Nummer als Schlüssel, nur neue Zahlungen, Abweichungen werden
  gemeldet statt überschrieben, fehlende Kunden ergänzt). Tabellen `DoubleOutRechnungen`, `DoubleOutZahlungen`, `DoubleOutImporte`.
- Seite Anlagen nach dem Mockup: Anlagenverzeichnis je Jahr mit AfA (ganzes/halbes Jahr), Buchwert 31.12. und AfA-Plan der gewählten
  Anlage, Altbestand erfassen (Kauf vor dem Start der Buchhaltung, mit Beleg), Ausscheiden einmalig mit Datum und Grund (Restbuchwert
  geht im Jahr als Ausgabe ab [prüfen]).
- Seite Auswertungen nach dem Mockup: Einnahmen-Ausgaben-Rechnung je Jahr (Einnahmen je Herkunft, Ausgaben je Kategorie, AfA, Gewinn),
  Werte für die E1a (Vorschlag Kategorie → Kennzahl [prüfen]), Vergleich mit Basis- und Kleinunternehmerpauschalierung (Sätze aus den
  Grenzwerten). Download als CSV, Excel (eigene .xlsx-Erzeugung ohne fremde Bibliothek) und Paket für die Steuerberatung (ZIP mit Excel,
  CSV-Listen, allen Belegen des Jahres und Pruefsummen.txt; jeder Beleg wird beim Einpacken geprüft).
- Menü um Anlagen und Auswertungen ergänzt, Startseite mit Kacheln zu allen Seiten.
- Übersicht nach dem Mockup: SVS- und Kleinunternehmer-Ampel mit Hochrechnung bis 31.12. (bisher + offene Rechnungen − erkannte
  wiederkehrende Ausgaben, keine lineare Hochrechnung), Balken mit Grenze, Kennzahlen Einnahmen/Ausgaben/AfA/Gewinn, „Zu erledigen“
  (Bankbuchungen ohne Zuordnung, Ausgaben ohne Beleg, überfällige Rechnungen, unbestätigte Grenzwerte) und die letzten Buchungen.
  Wiederkehrende Ausgaben erkennt der Rechenkern aus den Zahlungen der letzten 13 Monate (monatlich, vierteljährlich, halb- und ganzjährlich).
- Seite „Grenzwerte je Jahr“ nach dem Mockup: Werte des Jahres mit Grundlage und Stand (Vorschlag/bestätigt/Einstellung), Bestätigen
  und Ändern mit optionaler Notiz (immer als neue Fassung), nächstes Jahr aus Vorjahr bzw. Vorlage anlegen, Protokoll aus der Kette der
  Fassungen. Prüfung der Werte (Prozent 0–100, Beträge > 0, Ampel gelb ≤ rot); Änderungen zusätzlich im allgemeinen Protokoll.
- Beschreibung der Schnittstelle, die DoubleOut für das Abholen der Rechnungen bauen muss: `docs/schnittstelle-doubleout.md`.
- Rechnungen aus DoubleOut automatisch abholen (Schnittstelle `/api/buchhaltung`, Beschreibung `docs/schnittstelle-doubleout.md`):
  stündlich, täglich oder mit „Jetzt abholen“ in den Einstellungen. Jede Zahlung kommt einzeln mit Datum (genaues Zuflussprinzip), aus dem
  CSV übernommene Zahlungen werden per Gegenbuchung ersetzt, Zahlungen aus dem Bankabgleich nur verknüpft. Fälligkeit aus DoubleOut.
  Beleg (HTML) und eingefrorener Inhalt landen in der Belegablage, der Inhalt geprüft gegen die SHA-256-Prüfsumme. „Verbindung testen“ prüft
  jetzt auch den Schlüssel. Bei „Gleicher Server“ meldet die Buchhaltung Zahlungen aus dem Bankabgleich an DoubleOut (gleich nach dem
  Bestätigen, idempotent über die Referenz); bei HTTPS und internem Netz wird nichts geschrieben.
- Menü als Kacheln: roter Kreis bei Dringendem (Bankbewegungen ohne Zuordnung, überfällige Rechnungen, fehlgeschlagenes Abholen aus
  DoubleOut), gelber bei Offenem (Ausgaben ohne Beleg, Entwürfe, unbestätigte Grenzwerte, „Zu erledigen“), grüner Punkt bei laufender
  Stoppuhr. Darunter ein Balken in Ampelfarben mit Standinfo: Übersicht = Kleinunternehmer-/SVS-Grenze in %, Rechnungen = bezahlt/offen/
  überfällig, Ausgaben = Anteil mit Beleg, Bank = Anteil zugeordnet, Arbeitszeit = noch nicht verrechnete Stunden. Am Handy zwei Spalten.
- Bankabgleich liest ersatzweise eine CSV-Umsatzliste (Trennzeichen und Spalten werden erkannt, auch Soll/Haben, Windows-Zeichensatz).
  Ohne IBAN-Spalte gilt das Konto aus den Einstellungen bzw. des letzten Auszugs. Bewegungen, die mit gleichem Tag, Betrag und Text schon
  da sind (z. B. aus CAMT.053), werden nicht noch einmal übernommen.
- Zuordnung Ausgabekategorie → E1a-Kennzahl in den Auswertungen einstellbar („Zuordnung ändern“): eigene Kennzahlen mit Bezeichnung,
  auch für den Buchwert ausgeschiedener Anlagen; 9040 und 9130 fest, 9230 nimmt alles ohne Zuordnung. Gilt auch im Paket für die Steuerberatung.
### Geändert
- Veröffentlichen legt von SkiaSharp nur die Linux-x64-Bibliothek bei (ca. 20 statt 446 MB), wie DoubleOut.
- Rechnungsnummern im Verwendungszweck werden auch ohne „RE-“ und in Kleinbuchstaben erkannt.
- Datenbankverbindung ohne automatische Wiederholung, weil die Dienste eigene Transaktionen verwenden.
### Behoben
- „PDF öffnen“ bei ausgestellten Rechnungen zeigte nichts an: Der neue Tab blitzte nur kurz auf, weil das PDF als Download
  geschickt wurde (landete unbemerkt im Download-Ordner). Rechnungs-PDF und Stundennachweis öffnen jetzt im PDF-Betrachter des
  Browsers (Dateiname bleibt beim Speichern erhalten); neuer Knopf „Herunterladen“ neben „PDF öffnen“.
- Rechnungsvorschau passte nicht zum echten PDF (Texte viel zu groß, andere Umbrüche und Hinweise). Die Vorschau ist jetzt eine
  maßstabsgetreue A4-Seite aus demselben Satz wie das PDF (gleiche Positionen, Schrift Inter, Größen und Zeilenumbrüche). Klick auf
  die Vorschau zeigt sie groß als Overlay, bei mehreren Seiten alle untereinander; Schließen per Knopf oder Klick daneben.
- Grenzwerte eines Jahres konnten beim ersten Aufruf doppelt angelegt werden (Menü und Seite gleichzeitig), danach schlug z. B. das
  Buchen einer Ausgabe fehl. Das Anlegen läuft jetzt nacheinander; schon doppelte Werte werden beim Laden zusammengeführt.
- Installationsanleitung: DoubleOut-Service-Instanz am Test-VPS läuft auf Port 5100, nicht 5000.
- QR-Code beim Einrichten des 2. Faktors wurde rechts und unten abgeschnitten. Er passt sich jetzt der Fensterbreite an und bleibt
  mit Ruhezone ganz sichtbar und scannbar. Auf der Einrichtungsseite gibt es „Neuen Schlüssel erzeugen“ (vor dem Einrichten, im
  Protokoll), in „Mein Konto“ heißt der Knopf jetzt „Neuen Schlüssel erzeugen und 2. Faktor neu einrichten“.

## [0.1.0] – JJJJ-MM-TT
### Neu
- Projekt angelegt
