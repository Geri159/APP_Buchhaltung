#!/usr/bin/env bash
# Spielt eine Sicherung der Buchhaltung zurück: Datenbank, Belege und Schlüsselbund. ÜBERSCHREIBT den jetzigen Stand.
# Aufruf als root:
#   sudo /opt/buchhaltung/werkzeuge/buchhaltung-wiederherstellen.sh /var/backups/buchhaltung/buchhaltung-2027-06-10_0300.tar.gz
# Datenbankname und Datenordner wie bei der Sicherung aus /etc/buchhaltung/sicherung.env. Anleitung: docs/sicherung.md
set -euo pipefail
umask 077

archiv=${1:-}
if [[ -z "$archiv" || ! -f "$archiv" ]]; then
    echo "Aufruf: $0 <Sicherung.tar.gz>" >&2
    echo "Vorhandene Sicherungen:" >&2
    ls -1t /var/backups/buchhaltung/buchhaltung-*.tar.gz 2>/dev/null | head -10 >&2 || true
    exit 1
fi

EINSTELLUNGEN=${SICHERUNG_ENV:-/etc/buchhaltung/sicherung.env}
# shellcheck disable=SC1090
[[ -r "$EINSTELLUNGEN" ]] && source "$EINSTELLUNGEN"
DATENBANK=${DATENBANK:-buchhaltung}
DATEN=${DATEN:-/var/lib/buchhaltung}
DIENST=${DIENST:-buchhaltung}
BENUTZER=${BENUTZER:-buchhaltung}

# 1. Prüfen, bevor irgendetwas geändert wird.
if [[ -f "$archiv.sha256" ]]; then
    ( cd "$(dirname "$archiv")" && sha256sum -c "$(basename "$archiv").sha256" )
else
    echo "Hinweis: keine Prüfsummendatei neben dem Archiv, prüfe nur, ob es lesbar ist."
fi
gzip -t "$archiv"
tar -tzf "$archiv" datenbank.sql >/dev/null

echo
echo "Das ersetzt die Datenbank '$DATENBANK' und die Belege in $DATEN durch den Stand aus"
echo "  $(basename "$archiv")"
echo "Alles, was seitdem gebucht wurde, ist danach weg."
read -r -p "Zum Fortfahren JA eingeben: " antwort
[[ "$antwort" == "JA" ]] || { echo "Abgebrochen, nichts geändert."; exit 1; }

arbeit=$(mktemp -d)
trap 'rm -rf "$arbeit"' EXIT
tar -xzf "$archiv" -C "$arbeit"

# 2. Dienst anhalten, damit niemand dazwischen bucht.
systemctl stop "$DIENST" || true

# 3. Datenbank neu anlegen und einspielen. Die Rechte des Datenbankbenutzers bleiben (sie hängen am Namen).
mysql -e "DROP DATABASE IF EXISTS \`$DATENBANK\`; CREATE DATABASE \`$DATENBANK\` CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci;"
# Die Sicherung enthält CREATE DATABASE/USE für den ursprünglichen Namen; beim Einspielen unter anderem Namen umschreiben.
sed -E "s/^(CREATE DATABASE .*|USE )\`[^\`]+\`/\1\`$DATENBANK\`/" "$arbeit/datenbank.sql" | mysql "$DATENBANK"

# 4. Belege und Schlüsselbund zurück (vorher ein Schnappschuss des jetzigen Stands, falls doch etwas fehlt).
vorher="$DATEN.vor-wiederherstellung-$(date +%F_%H%M)"
mkdir -p "$vorher"
for teil in belege .aspnet; do
    if [[ -d "$arbeit/$teil" ]]; then
        [[ -d "$DATEN/$teil" ]] && mv "$DATEN/$teil" "$vorher/"
        mv "$arbeit/$teil" "$DATEN/$teil"
    fi
done
chown -R "$BENUTZER:$BENUTZER" "$DATEN"

# 5. Wieder starten.
systemctl start "$DIENST"
echo
echo "Wiederhergestellt. Der vorige Stand von Belegen/Schlüsselbund liegt in $vorher (nach der Kontrolle löschen)."
echo "Kontrolle: journalctl -u $DIENST -n 30 --no-pager"
