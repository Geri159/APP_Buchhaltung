# Änderungen

Neueste Version oben. Format: [Keep a Changelog](https://keepachangelog.com/de/1.1.0/),
Versionsnummern nach dem Schema Haupt.Neben.Korrektur.

## [Unveröffentlicht]
### Neu
- Lösung mit Buchhaltung.Web (Blazor), Buchhaltung.Engine (Rechenkern), Buchhaltung.Data (EF Core, MySQL 8) und Buchhaltung.Tests (xUnit).
- Rechenkern: Grenzwerte je Jahr mit Vorschlägen aus Vorjahr bzw. Vorlage, Einnahmen-Ausgaben-Rechnung nach dem Zuflussprinzip
  (inkl. 15-Tage-Regel), GWG, lineare AfA mit Halbjahresregel, SVS- und Kleinunternehmer-Ampel mit Hochrechnung bis 31.12.
- Tabelle `Grenzwerte` mit Fassungen statt Überschreiben, Vorlage `Vorlagen/grenzwerte.json`.
- Bauen und Testen bei Pull Requests mit Code-Änderungen.
- Eigener Baustein `Buchhaltung.Bankimport`: Leser für Kontoauszüge im Format CAMT.053 (alle gängigen Versionen), mit eindeutigem
  Schlüssel je Buchung gegen Doppelimporte und Saldoprüfung.
- Import des DoubleOut-CSV-Exports: Rechnungen werden zu Einnahmen (bezahlter Teil mit Zahlungsdatum, offener Rest für die Hochrechnung).
- Zuordnungsvorschläge Bankbuchung → Rechnung über Rechnungsnummer im Verwendungszweck bzw. Betrag und Name.
### Geändert
-
### Behoben
-

## [0.1.0] – JJJJ-MM-TT
### Neu
- Projekt angelegt
