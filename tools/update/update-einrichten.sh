#!/usr/bin/env bash
# Update aus der App einrichten (einmal, darf beliebig oft laufen). Anleitung: docs/einrichtung-mini-pc.md, Abschnitt 12.
#
# Aufruf als root im Ordner mit den Dateien aus tools/update/ und tools/sicherung/ (das macht
# tools/update-server.ps1 -Einrichten von selbst):
#   sudo bash update-einrichten.sh BENUTZER
# BENUTZER = Linux-Benutzer, mit dem du per SSH hochlädst; ihm gehört der Ordner /opt/buchhaltung/bereit.
#
# Was es macht:
#   1. buchhaltung-update.sh (und, falls noch nicht da, buchhaltung-sicherung.sh) nach /opt/buchhaltung/werkzeuge
#   2. Ordner: /opt/buchhaltung/bereit (gehört BENUTZER), /var/lib/buchhaltung/update-auftrag (gehört der App),
#      /var/lib/buchhaltung-update (Stand und Protokoll, nur root schreibt, die App liest)
#   3. systemd: buchhaltung-update.service und buchhaltung-update.path (wartet auf Aufträge der App), eingeschaltet
# Den Sicherungs-Timer schaltet es NICHT ein (das bleibt Abschnitt 11).
set -euo pipefail
umask 022

fehler() { echo "FEHLER: $*" >&2; exit 1; }
hinweis() { echo "  → $*"; }

[[ $EUID -eq 0 ]] || fehler "Bitte mit sudo starten."
BENUTZER="${1:-}"
[[ -n "$BENUTZER" ]] || fehler "Aufruf: sudo bash update-einrichten.sh BENUTZER"
id "$BENUTZER" >/dev/null 2>&1 || fehler "Benutzer $BENUTZER gibt es nicht."
id buchhaltung >/dev/null 2>&1 || fehler "Benutzer buchhaltung fehlt (Abschnitt 3 der Anleitung)."
command -v rsync >/dev/null || fehler "rsync fehlt (sudo apt-get install -y rsync)."
command -v curl >/dev/null || fehler "curl fehlt (sudo apt-get install -y curl)."
HIER="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
for d in buchhaltung-update.sh buchhaltung-update.service buchhaltung-update.path; do
    [[ -f "$HIER/$d" ]] || fehler "$d fehlt neben diesem Skript."
done

echo "== Programme =="
mkdir -p /opt/buchhaltung/werkzeuge
install -m 750 "$HIER/buchhaltung-update.sh" /opt/buchhaltung/werkzeuge/
hinweis "buchhaltung-update.sh"
if [[ ! -x /opt/buchhaltung/werkzeuge/buchhaltung-sicherung.sh ]]; then
    [[ -f "$HIER/buchhaltung-sicherung.sh" ]] || fehler "buchhaltung-sicherung.sh fehlt (ohne Sicherung kein Update)."
    install -m 750 "$HIER/buchhaltung-sicherung.sh" /opt/buchhaltung/werkzeuge/
    hinweis "buchhaltung-sicherung.sh (neu; Datenbank nicht „buchhaltung“? DATENBANK=… in /etc/buchhaltung/sicherung.env)"
else
    hinweis "buchhaltung-sicherung.sh ist schon da"
fi

echo "== Ordner =="
install -d -m 755 -o "$BENUTZER" -g "$BENUTZER" /opt/buchhaltung/bereit
install -d -m 755 -o root -g root /opt/buchhaltung/vorher
install -d -m 750 -o buchhaltung -g buchhaltung /var/lib/buchhaltung/update-auftrag
install -d -m 750 -o root -g buchhaltung /var/lib/buchhaltung-update
install -d -m 700 /var/backups/buchhaltung
hinweis "/opt/buchhaltung/bereit gehört $BENUTZER (hierher lädt tools/update-server.ps1 die neue Version)"

echo "== systemd =="
install -m 644 "$HIER/buchhaltung-update.service" "$HIER/buchhaltung-update.path" /etc/systemd/system/
systemctl daemon-reload
systemctl enable --now buchhaltung-update.path
hinweis "buchhaltung-update.path wartet auf Aufträge aus der App"

echo
echo "Fertig. Neue Version mit tools/update-server.ps1 hochladen, dann in der App: Einstellungen > Programm-Update."
