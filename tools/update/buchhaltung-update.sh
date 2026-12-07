#!/usr/bin/env bash
# Update der Buchhaltung aus dem Ordner „bereit“ (wie bei DoubleOut: neue Version hochladen, Update in der App auslösen).
#
# Gestartet von buchhaltung-update.service (als root), sobald die App einen Auftrag ablegt (Knopf „Update durchführen“ unter
# Einstellungen) oder von Hand:  sudo systemctl start buchhaltung-update
# Anleitung: docs/einrichtung-mini-pc.md, Abschnitt 12. Einrichten: tools/update/update-einrichten.sh
#
# Ablauf:
#   1. Auftrag wegräumen (die Datei der App wird nie gelesen, nur gelöscht)
#   2. prüfen, ob in /opt/buchhaltung/bereit eine Version liegt (Buchhaltung.Web.dll)
#   3. Sicherung mit buchhaltung-sicherung.sh (Datenbank, Belege, Schlüsselbund). Schlägt sie fehl: kein Update.
#   4. bisheriges Programm nach /opt/buchhaltung/vorher
#   5. Dienst stoppen, neue Dateien mit rsync --delete nach /opt/buchhaltung/app, Besitzer root:root, Dienst starten
#   6. warten, bis die App antwortet (beim Start spielt sie Datenbank-Änderungen ein). Antwortet sie nicht: vorheriges
#      Programm zurück und wieder starten. Die Datenbank bleibt dabei, wie sie ist; Rücksicherung siehe Abschnitt 11.
# Stand und Protokoll für die App: /var/lib/buchhaltung-update/status.json und protokoll.txt
#
# Zum Ausprobieren ohne Server: UPDATE_WURZEL=/tmp/probe (systemctl, chown und curl werden dann nur angezeigt).
set -euo pipefail
umask 022

W="${UPDATE_WURZEL:-}"
BEREIT="$W/opt/buchhaltung/bereit"
APP="$W/opt/buchhaltung/app"
VORHER="$W/opt/buchhaltung/vorher"
AUFTRAEGE="$W/var/lib/buchhaltung/update-auftrag"
STAND="$W/var/lib/buchhaltung-update"
APP_ENV="$W/etc/buchhaltung/buchhaltung.env"
SICHERUNG="${UPDATE_SICHERUNG:-$W/opt/buchhaltung/werkzeuge/buchhaltung-sicherung.sh}"
DIENST=buchhaltung
WARTEN_SEKUNDEN="${UPDATE_WARTEN_SEKUNDEN:-300}"

[[ -n "$W" || $EUID -eq 0 ]] || { echo "Bitte als root starten (sudo systemctl start buchhaltung-update)." >&2; exit 1; }
sc() { if [[ -n "$W" ]]; then echo "  (Probe) systemctl $*"; [[ "$1" != is-active ]] || [[ -f "$W/aktiv" ]]; else systemctl "$@"; fi; }

# 1. Aufträge wegräumen: nur löschen, nie lesen (die App läuft mit weniger Rechten als dieses Skript).
if [[ -d "$AUFTRAEGE" ]]; then
    find "$AUFTRAEGE" -mindepth 1 -maxdepth 1 -name '*.auftrag' -delete
fi

mkdir -p "$STAND"
chmod 750 "$STAND"
[[ -n "$W" ]] || chgrp "$DIENST" "$STAND"

# Ab hier alles auch ins Protokoll für die App (und ins Journal).
exec > >(tee "$STAND/protokoll.txt") 2>&1

BEGINN="$(date -u +%FT%TZ)"
version_von() { [[ -f "$1/buchhaltung-version.txt" ]] && head -n 1 "$1/buchhaltung-version.txt" | tr -cd 'A-Za-z0-9.+_-' || echo "unbekannt"; }
status() {
    # status <zustand> <meldung>; zustand: laeuft, fertig, fehler. Meldungen sind feste Texte ohne Anführungszeichen.
    local ende=""
    [[ "$1" == laeuft ]] || ende="$(date -u +%FT%TZ)"
    printf '{"zustand":"%s","version":"%s","vorher":"%s","beginn":"%s","ende":"%s","meldung":"%s"}\n' \
        "$1" "${NEU_VERSION:-}" "${ALT_VERSION:-}" "$BEGINN" "$ende" "${2//\"/\'}" > "$STAND/status.json.neu"
    chmod 644 "$STAND/status.json.neu"
    mv -f "$STAND/status.json.neu" "$STAND/status.json"
}
schritt() { echo; echo "== $(date +%T) $* =="; }

PHASE=vorbereitung
ende_mit_fehler() {
    local text="$1"
    echo "FEHLER: $text"
    if [[ "$PHASE" == getauscht || "$PHASE" == gestoppt ]]; then
        schritt "Vorheriges Programm zurück"
        sc stop "$DIENST" || true
        if [[ -d "$VORHER" && -f "$VORHER/Buchhaltung.Web.dll" ]]; then
            rsync -a --delete "$VORHER/" "$APP/"
            text="$text Vorheriges Programm ($ALT_VERSION) wieder eingespielt."
        fi
        sc start "$DIENST" || text="$text Auch das vorherige Programm startet nicht: journalctl -u $DIENST -n 50"
        if [[ "$PHASE" == getauscht ]]; then
            text="$text Die Datenbank kann schon geändert sein; Rücksicherung siehe Anleitung Abschnitt 11."
        fi
    fi
    status fehler "$text"
    exit 1
}
trap 'ende_mit_fehler "Unerwarteter Fehler in Zeile $LINENO."' ERR

NEU_VERSION="$(version_von "$BEREIT")"
ALT_VERSION="$(version_von "$APP")"
status laeuft "Update läuft."
echo "Update der Buchhaltung, gestartet $(date '+%d.%m.%Y %H:%M')"
echo "  installiert: $ALT_VERSION"
echo "  bereit:      $NEU_VERSION"

# 2. Neue Version vorhanden?
[[ -f "$BEREIT/Buchhaltung.Web.dll" ]] || ende_mit_fehler "Keine neue Version bereit ($BEREIT ohne Buchhaltung.Web.dll)."

# 3. Sicherung
schritt "Sicherung"
[[ -x "$SICHERUNG" ]] || ende_mit_fehler "Sicherungsskript $SICHERUNG fehlt. Ohne Sicherung kein Update."
"$SICHERUNG" || ende_mit_fehler "Sicherung fehlgeschlagen, es wurde nichts geändert."

# 4. Bisheriges Programm aufheben
schritt "Bisheriges Programm nach $VORHER"
mkdir -p "$VORHER"
rsync -a --delete "$APP/" "$VORHER/"

# 5. Tauschen
schritt "Dienst stoppen"
PHASE=gestoppt
sc stop "$DIENST"
schritt "Dateien tauschen"
rsync -a --delete "$BEREIT/" "$APP/"
if [[ -z "$W" ]]; then chown -R root:root "$APP"; fi
chmod -R go-w "$APP"
PHASE=getauscht
schritt "Dienst starten"
sc start "$DIENST"

# 6. Warten, bis die App antwortet: Manifest ohne Anmeldung, liest Firmendaten aus der Datenbank.
schritt "Warten, bis die App antwortet (höchstens $WARTEN_SEKUNDEN s)"
PORT="$(sed -n 's#^ASPNETCORE_URLS=.*:\([0-9]\+\).*#\1#p' "$APP_ENV" 2>/dev/null | head -n 1 || true)"
start=$SECONDS
bereit=0
while (( SECONDS - start < WARTEN_SEKUNDEN )); do
    sleep 3
    if [[ -n "$W" ]]; then [[ -f "$W/aktiv" ]] && { bereit=1; break; }; continue; fi
    systemctl is-active --quiet "$DIENST" || { sleep 2; systemctl is-active --quiet "$DIENST" || break; }
    if [[ -z "$PORT" ]]; then sleep 10; systemctl is-active --quiet "$DIENST" && bereit=1; break; fi
    if curl -s -f -o /dev/null --max-time 10 "http://127.0.0.1:$PORT/app.webmanifest"; then bereit=1; break; fi
done
if [[ "$bereit" != 1 ]]; then
    [[ -n "$W" ]] || journalctl -u "$DIENST" -n 40 --no-pager || true
    ende_mit_fehler "Die neue Version startet nicht."
fi
PHASE=fertig
echo "  App antwortet nach $((SECONDS - start)) s."

status fertig "Update auf $NEU_VERSION fertig."
schritt "Fertig: $ALT_VERSION → $NEU_VERSION"
