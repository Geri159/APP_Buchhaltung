# Rechenkern (Buchhaltung.Engine)

Der Rechenkern hat keine Oberfläche und keine Datenbank. Alles ist mit xUnit getestet (`tests/Buchhaltung.Tests/Engine`).
Beträge sind immer `decimal` und werden kaufmännisch auf 2 Stellen gerundet, Datumswerte sind `DateOnly`.

Steuerliche Regeln sind Vorschläge und keine Steuerberatung. Was mit **[prüfen]** markiert ist, klärt Geri mit der Steuerberatung, der SVS oder der WKO.

## Grenzwerte je Jahr (`Grenzwerte/`)

- Alle Grenzen und Sätze stehen je Jahr in der Datenbank (Tabelle `Grenzwerte`), nie im Code.
- Ein neues Jahr bekommt Vorschläge: je Art den Wert des Vorjahres, sonst den Wert aus der Vorlage
  `src/Buchhaltung.Data/Vorlagen/grenzwerte.json`. Alle Vorschläge sind unbestätigt, auch wenn der Vorjahreswert bestätigt war.
- Bestätigen oder Ändern legt eine neue Fassung an. Die alte bleibt erhalten und zeigt auf die neue (`ErsetztDurchId`).
  Die Kette der Fassungen ist das Protokoll.

| Art | Vorlage | Hinweis |
|---|---|---|
| Kleinunternehmergrenze | 55.000 € | seit 2025 |
| Toleranzgrenze Kleinunternehmer | 60.500 € | [prüfen] |
| GWG-Grenze | 1.000 € | seit 2023 |
| SVS-Versicherungsgrenze | 6.613,20 € | Wert 2025, je Jahr bei der SVS bestätigen [prüfen] |
| Basispauschalierung | 15 % | [prüfen] |
| Kleinunternehmerpauschalierung Dienstleistung / sonst | 20 % / 45 % | [prüfen] |
| Ampel gelb ab / rot ab | 75 % / 90 % | Einstellung |

## Einnahmen und Ausgaben (`Ea/`)

- Zufluss-/Abflussprinzip: Es zählt das Zahlungsdatum, nicht das Rechnungsdatum. Offene Rechnungen zählen nicht.
- Storno oder Gutschrift mit Rückzahlung: eigene Einnahme mit negativem Betrag im Jahr der Rückzahlung.
- 15-Tage-Regel um den Jahreswechsel (§ 19 EStG) nur für regelmäßig wiederkehrende Zahlungen, 1.–15. Jänner bzw. 17.–31. Dezember.
  [prüfen] ob die DoubleOut-Jahresabos als regelmäßig wiederkehrend gelten.
- Kleinunternehmer: Brutto ist die Ausgabe, kein Vorsteuerabzug.
- Wiederkehrende Anteile (`Anteile`): betrieblicher Anteil privater Kosten als Prozent der Gesamtkosten oder fixer Betrag, kaufmännisch
  gerundet. Stichtage alle N Monate (1–24) immer ab der ersten Fälligkeit gerechnet (31.01. → 28.02. → 31.03.), bis zu einem
  optionalen Ende. Fällig ist jeder Stichtag bis heute, der weder gebucht noch übersprungen ist, höchstens die letzten 24.
  Höhe und Absetzbarkeit der Anteile [prüfen] mit der Steuerberatung.

## Anlagen und AfA (`Anlagen/`)

- GWG: Anschaffungskosten bis einschließlich der GWG-Grenze sind sofort Ausgabe. Für Kleinunternehmer gehören die nicht
  abziehbare Umsatzsteuer zu den Anschaffungskosten, also zählt der Bruttobetrag [prüfen].
- Lineare AfA: Anschaffungskosten / Nutzungsdauer. Inbetriebnahme nach dem 30.6. ergibt im ersten Jahr die halbe AfA, die andere
  Hälfte kommt im Jahr nach dem Ende der Nutzungsdauer. Rundungsdifferenzen kommen ins letzte Jahr.
- Ausscheiden: halbe AfA, wenn die Anlage im ersten Halbjahr ausscheidet, sonst ganze. Der Restbuchwert geht als Ausgabe ab [prüfen].

## Ampeln und Hochrechnung (`Ampel/`)

- Grün unter „gelb ab“, gelb ab da, rot ab „rot ab“. Über der Grenze ist die Ampel immer rot.
- Die Hochrechnung bis 31.12. ist bewusst nicht linear, weil die Abos gebündelt zum Vertragsjahr am 1.6. kommen:
  - SVS: Gewinn bisher + offene Rechnungen mit Fälligkeit bis 31.12. − wiederkehrende Ausgaben bis 31.12.
  - Kleinunternehmer: Umsatz bisher + offene Rechnungen mit Fälligkeit bis 31.12. [prüfen] ob vereinnahmte oder vereinbarte Entgelte zählen.
