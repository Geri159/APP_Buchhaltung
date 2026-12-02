# Buchhaltung

Buchhaltung für Geris Einzelunternehmen (IT-Dienstleistungen, DoubleOut) in Österreich: Einnahmen-Ausgaben-Rechnung nach dem
Zufluss-/Abflussprinzip, Kleinunternehmerregelung, Anlagenverzeichnis mit AfA, Bankabgleich und Ampeln für die SVS-Versicherungsgrenze
und die Kleinunternehmergrenze. Zuerst nur für das eigene Unternehmen, mehrere Mandanten später.

Steuerliche Regeln im Programm sind Vorschläge und keine Steuerberatung. Unsicheres ist mit **[prüfen]** markiert.

## Status
| Version | Stand | Bemerkung |
|---|---|---|
| 0.1 | in Entwicklung | Rechenkern, Bankimport, Rechnungen, Arbeitszeit |

## Aufbau
- **Sprache / Framework:** C#, .NET 10, Blazor Web App (interaktiv am Server), EF Core 9 mit Pomelo
- **Läuft auf:** eigener Server (Linux-VM), Bedienung im Browser, auch am Handy. Installation: [`docs/installation.md`](docs/installation.md)
- **Datenbank:** MySQL 8, Code-First mit Migrationen. Die App spielt Migrationen beim Start ein, deshalb **nie lokal gegen die echte Datenbank starten**.
- **Schnittstellen:** DoubleOut (Rechnungen abholen, später), Kontoauszug als CAMT.053 oder CSV (später)

## Ordner
| Ordner | Inhalt |
|---|---|
| `src/Buchhaltung.Engine` | Rechenkern ohne Oberfläche und Datenbank (Grenzwerte, E/A, AfA, Ampeln, Rechnungen, Arbeitszeit), siehe [`docs/rechenkern.md`](docs/rechenkern.md) |
| `src/Buchhaltung.Bankimport` | Eigenständiger Leser für Kontoauszüge (CAMT.053), ohne Abhängigkeiten, wiederverwendbar |
| `src/Buchhaltung.Data` | EF Core: Datenbank, Migrationen, Vorlagen, Dienste |
| `src/Buchhaltung.Web` | Blazor-Oberfläche, PDFs (SkiaSharp, Schrift Inter unter SIL OFL) |
| `tests/Buchhaltung.Tests` | xUnit-Tests (Testnamen deutsch) |
| `docs/` | Beschreibungen und Entscheidungen |

## Starten / Bauen
Die Verbindung zur Datenbank kommt nur aus der Umgebungsvariable `ConnectionStrings__Buchhaltung` oder aus den User-Secrets, nie aus dem Repository.
Ohne Verbindung startet die App ohne Datenbank.
```
dotnet build
dotnet run --project src/Buchhaltung.Web
```

Neue Migration:
```
dotnet tool restore
dotnet ef migrations add <Name> -p src/Buchhaltung.Data -s src/Buchhaltung.Data -o Migrations
```

## Tests
```
dotnet test
```

## Bekannte Probleme / Änderungen
- siehe [`CHANGELOG.md`](CHANGELOG.md)
