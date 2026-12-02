# Sicherung und Wiederherstellung

Gesichert wird täglich um 3 Uhr in **ein** Archiv mit Prüfsumme:

| Teil | Woher | Warum |
|---|---|---|
| `datenbank.sql` | MySQL-Datenbank `buchhaltung` | alle Buchungen, Kunden, Einstellungen, Logo, Protokoll |
| `belege/` | `/var/lib/buchhaltung/belege` | Rechnungs-PDFs und hochgeladene Belege (7 Jahre aufbewahren) |
| `.aspnet/` | `/var/lib/buchhaltung/.aspnet` | Schlüsselbund: ohne ihn ist der gespeicherte DoubleOut-Schlüssel nicht mehr lesbar und alle Anmeldungen laufen ab |

Nicht im Archiv ist `/etc/buchhaltung/buchhaltung.env` (Datenbank-Passwort). Ihren Inhalt in KeePass ablegen.

Die Skripte liegen im Repository unter `tools/sicherung/`:

| Datei | Zweck |
|---|---|
| `buchhaltung-sicherung.sh` | erstellt die Sicherung, räumt alte auf, kopiert an den zweiten Ort |
| `buchhaltung-wiederherstellen.sh` | spielt eine Sicherung zurück (fragt vorher mit „JA“ nach) |
| `buchhaltung-sicherung.service`, `.timer` | systemd: täglich 3 Uhr, holt eine versäumte Sicherung nach dem Einschalten nach |
| `sicherung.env.beispiel` | Vorlage für `/etc/buchhaltung/sicherung.env` |

> Am **Test-VPS** nicht einrichten (nur Testdaten). Einschalten erst am Mini-PC, wenn echte Daten dazukommen.

## Einrichten (einmal, am Mini-PC)

Am PC im Repository die Skripte hochladen (Benutzer und Adresse der VM anpassen):

```bash
scp tools/sicherung/* BENUTZER@SERVER:/tmp/
```

Am Server, jede Zeile einzeln:

```bash
sudo mkdir -p /opt/buchhaltung/werkzeuge /var/backups/buchhaltung
```
```bash
sudo install -m 750 -o root -g root /tmp/buchhaltung-sicherung.sh /tmp/buchhaltung-wiederherstellen.sh /opt/buchhaltung/werkzeuge/
```
```bash
sudo install -m 600 -o root -g root /tmp/sicherung.env.beispiel /etc/buchhaltung/sicherung.env
```
```bash
sudo install -m 644 /tmp/buchhaltung-sicherung.service /tmp/buchhaltung-sicherung.timer /etc/systemd/system/
```
```bash
sudo chmod 700 /var/backups/buchhaltung
```

Dann `sudo nano /etc/buchhaltung/sicherung.env` und den zweiten Ort eintragen (nächster Abschnitt). Danach:

```bash
sudo systemctl daemon-reload
```
```bash
sudo systemctl enable --now buchhaltung-sicherung.timer
```

Erste Sicherung gleich von Hand anstoßen und prüfen:

```bash
sudo systemctl start buchhaltung-sicherung
```
```bash
journalctl -u buchhaltung-sicherung -n 20 --no-pager
```
```bash
sudo ls -lh /var/backups/buchhaltung
```

Die letzte Zeile im Log lautet etwa `Sicherung buchhaltung-2027-01-10_0300.tar.gz (2.1M) in /var/backups/buchhaltung und …`.
Wann die nächste läuft: `systemctl list-timers buchhaltung-sicherung.timer`.

## Zweiter Ort (wichtig)

Eine Sicherung nur in derselben VM hilft nicht, wenn der Mini-PC oder seine Platte ausfällt. `KOPIE_NACH` in
`/etc/buchhaltung/sicherung.env` kopiert jedes Archiv per `rsync` weiter:

- **NAS-Freigabe**, in der VM eingehängt, z. B. `KOPIE_NACH=/mnt/nas/buchhaltung`. Das Einhängen (z. B. per `/etc/fstab` mit `cifs`
  oder `nfs`) hängt vom NAS ab.
- **Anderer Rechner per SSH**, z. B. `KOPIE_NACH=sicherung@nas.lan:/sicherung/buchhaltung`. Dafür braucht root einen SSH-Schlüssel
  ohne Passwort, der am Ziel nur dieses Verzeichnis beschreiben darf.

Am zweiten Ort spiegelt `rsync --delete` den Stand von `/var/backups/buchhaltung`, also dieselben 30 täglichen und 12 monatlichen
Sicherungen. Zusätzlich einmal im Jahr (nach dem Jahresabschluss) eine Sicherung auf einen Datenträger außer Haus legen.

**Benachrichtigung bei Fehlern:** `MELDEN_URL=https://ntfy.sh/<geheimes-thema>` eintragen und das Thema in der ntfy-App abonnieren.
Schlägt eine Sicherung fehl, kommt eine Meldung aufs Handy.

## Aufbewahrung

- `TAEGLICH_AUFHEBEN=30`: tägliche Sicherungen 30 Tage.
- `MONATLICH_AUFHEBEN=12`: die Sicherung vom 1. jedes Monats 12 Monate.

Die Buchhaltung löscht nie gebuchte Daten. Jede Sicherung enthält also alle Jahre samt Belegen. Die 7 Jahre Aufbewahrungspflicht
erfüllt schon die jeweils letzte Sicherung, zusammen mit dem jährlichen Datenträger außer Haus.

## Wiederherstellen

**Achtung:** Das ersetzt die Datenbank und die Belege durch den Stand der Sicherung. Was danach gebucht wurde, ist weg.

1. Die gewünschte Sicherung aussuchen:

   ```bash
   sudo ls -lt /var/backups/buchhaltung
   ```

   Liegt sie nur noch am zweiten Ort, zuerst samt `.sha256`-Datei nach `/var/backups/buchhaltung` kopieren.

2. Zurückspielen (Dateiname anpassen) und mit `JA` bestätigen:

   ```bash
   sudo /opt/buchhaltung/werkzeuge/buchhaltung-wiederherstellen.sh /var/backups/buchhaltung/buchhaltung-2027-06-10_0300.tar.gz
   ```

   Das Skript prüft erst die Prüfsumme und ob das Archiv lesbar ist, hält dann den Dienst an, legt die Datenbank neu an, spielt sie
   ein, tauscht Belege und Schlüsselbund aus und startet den Dienst wieder. Den alten Stand der Belege legt es daneben ab
   (`/var/lib/buchhaltung.vor-wiederherstellung-…`). Nach der Kontrolle löschen.

3. Kontrollieren:

   ```bash
   journalctl -u buchhaltung -n 30 --no-pager
   ```

   Dann anmelden und die letzte Buchung und einen Beleg öffnen.

**Auf einem neuen Rechner** (Mini-PC kaputt): zuerst die Installation bis Schritt 6 durchgehen (Benutzer, Datenbank mit Benutzer,
Umgebungsdatei aus KeePass, Programm, Dienst). Danach die Skripte wie oben einrichten, die Sicherung vom zweiten Ort nach
`/var/backups/buchhaltung` kopieren und Schritt 2 ausführen.

## Probe

Einmal im Quartal prüfen, ob sich die Sicherung lesen lässt, ohne etwas zu ändern:

```bash
sudo bash -c 'cd /var/backups/buchhaltung && sha256sum -c "$(ls -t *.sha256 | head -1)"'
```
```bash
sudo bash -c 'tar -tzf "$(ls -t /var/backups/buchhaltung/*.tar.gz | head -1)" | head'
```

Die erste Zeile meldet `OK`, die zweite zeigt `datenbank.sql`, `belege/…` und `.aspnet/…`. Eine echte Probe-Wiederherstellung
geht am besten in einer zweiten Test-VM.
