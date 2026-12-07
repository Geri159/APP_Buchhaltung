# Hilfsskripte

Skripte für wiederkehrende Aufgaben: Bauen, Veröffentlichen, Testdaten erzeugen, Export.
Jedes Skript beginnt mit einem Kommentar, was es tut und wie man es aufruft.

| Datei | Zweck |
|---|---|
| `update-server.ps1` | Am Windows-PC: bauen (`publish`) und neue Version auf den Server legen; `-Einrichten` richtet das Update aus der App ein |
| `update/` | Am Server: Update aus der App (`buchhaltung-update.sh`, systemd-Dienst und -Auslöser, `update-einrichten.sh`) |
| `sicherung/` | Am Server: tägliche Sicherung und Wiederherstellen |
| `systemd/`, `nginx/` | Vorlagen für Dienst und Webserver |

Anleitung: `docs/einrichtung-mini-pc.md` (Update: Abschnitt 12).
