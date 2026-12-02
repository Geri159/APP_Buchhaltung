#!/usr/bin/env bash
# Sicherung der Buchhaltung: Datenbank, Belege und Schlüsselbund (.aspnet) in EIN Archiv mit Prüfsumme.
# Aufruf als root (über den systemd-Timer buchhaltung-sicherung.timer oder von Hand):
#   sudo /opt/buchhaltung/werkzeuge/buchhaltung-sicherung.sh
# Einstellungen in /etc/buchhaltung/sicherung.env (alle optional, Vorgaben siehe unten). Anleitung: docs/sicherung.md
set -euo pipefail
umask 077

EINSTELLUNGEN=${SICHERUNG_ENV:-/etc/buchhaltung/sicherung.env}
# shellcheck disable=SC1090
[[ -r "$EINSTELLUNGEN" ]] && source "$EINSTELLUNGEN"

DATENBANK=${DATENBANK:-buchhaltung}
DATEN=${DATEN:-/var/lib/buchhaltung}            # enthält belege/ und .aspnet/
ZIEL=${ZIEL:-/var/backups/buchhaltung}
TAEGLICH_AUFHEBEN=${TAEGLICH_AUFHEBEN:-30}      # Tage
MONATLICH_AUFHEBEN=${MONATLICH_AUFHEBEN:-12}    # Monate (die Sicherung vom 1. des Monats)
KOPIE_NACH=${KOPIE_NACH:-}                      # optional: zweiter Ort, z. B. /mnt/nas/buchhaltung oder benutzer@nas:/sicherung/buchhaltung
MELDEN_URL=${MELDEN_URL:-}                      # optional: ntfy-Adresse für Fehlermeldungen, z. B. https://ntfy.sh/mein-geheimes-thema

melden() {
    echo "$1" >&2
    if [[ -n "$MELDEN_URL" ]]; then
        curl -fsS -m 20 -H "Title: Buchhaltung: Sicherung fehlgeschlagen" -d "$1" "$MELDEN_URL" >/dev/null || true
    fi
}
trap 'melden "Sicherung auf $(hostname) fehlgeschlagen (Zeile $LINENO). Details: journalctl -u buchhaltung-sicherung"' ERR

stempel=$(date +%F_%H%M)
name="buchhaltung-$stempel"
mkdir -p "$ZIEL"
arbeit=$(mktemp -d "$ZIEL/.arbeit-XXXXXX")
trap 'rm -rf "$arbeit"' EXIT

# 1. Datenbank: konsistenter Stand ohne Sperren (InnoDB), als root über den Socket.
mysqldump --single-transaction --quick --routines --triggers --hex-blob --default-character-set=utf8mb4 \
    --databases "$DATENBANK" > "$arbeit/datenbank.sql"
grep -q "Dump completed" "$arbeit/datenbank.sql"

# 2. Archiv: Datenbank + Belege + Schlüsselbund (ohne ihn ist der gespeicherte DoubleOut-Schlüssel nicht mehr lesbar).
teile=()
[[ -d "$DATEN/belege" ]] && teile+=(belege)
[[ -d "$DATEN/.aspnet" ]] && teile+=(.aspnet)
tar -czf "$arbeit/$name.tar.gz" -C "$arbeit" datenbank.sql -C "$DATEN" ${teile[@]+"${teile[@]}"}
gzip -t "$arbeit/$name.tar.gz"
( cd "$arbeit" && sha256sum "$name.tar.gz" > "$name.tar.gz.sha256" )
mv "$arbeit/$name.tar.gz" "$arbeit/$name.tar.gz.sha256" "$ZIEL/"

# 3. Alte Sicherungen aufräumen: täglich N Tage, die vom 1. des Monats M Monate.
heute=$(date +%s)
for datei in "$ZIEL"/buchhaltung-*.tar.gz; do
    [[ -e "$datei" ]] || continue
    tag=$(basename "$datei" | sed -E 's/^buchhaltung-([0-9]{4}-[0-9]{2}-[0-9]{2})_.*/\1/')
    alter=$(( (heute - $(date -d "$tag" +%s)) / 86400 ))
    grenze=$TAEGLICH_AUFHEBEN
    [[ "$tag" == *-01 ]] && grenze=$(( MONATLICH_AUFHEBEN * 31 ))
    if (( alter > grenze )); then rm -f "$datei" "$datei.sha256"; fi
done

# 4. Zweiter Ort (NAS oder anderer Rechner). Ohne zweiten Ort ist es keine echte Sicherung.
if [[ -n "$KOPIE_NACH" ]]; then
    rsync -a --delete --include='buchhaltung-*.tar.gz*' --exclude='*' "$ZIEL/" "$KOPIE_NACH/"
fi

groesse=$(du -h "$ZIEL/$name.tar.gz" | cut -f1)
echo "Sicherung $name.tar.gz ($groesse) in $ZIEL${KOPIE_NACH:+ und $KOPIE_NACH}."
