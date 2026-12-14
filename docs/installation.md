# Installation

Diese Anleitung gilt für zwei Fälle:

- **Zum Testen auf dem easyname-VPS**, auf dem schon DoubleOut läuft (2 GB Arbeitsspeicher, knapp).
- **Auf dem eigenen Server** (Mini-PC mit VMs) in einer eigenen Linux-VM.

Die Schritte sind gleich. Wo sie sich unterscheiden, steht es dabei. Für den Mini-PC gibt es eine eigenständige Anleitung mit
HTTPS, Sicherung und DoubleOut-Anbindung in einem Durchgang: [einrichtung-mini-pc.md](einrichtung-mini-pc.md).

> **Erreichbarkeit:** Die Buchhaltung hat eine Anmeldung mit Passwort und 2. Faktor (Authenticator-App). Trotzdem lauscht sie
> nur auf `127.0.0.1`, und du öffnest sie über einen SSH-Tunnel (Schritt 9) bzw. später über VPN. Eine öffentliche Domain ist
> für Buchhaltungsdaten nicht nötig.

> **Auf dem DoubleOut-VPS nur Testdaten.** Eigene Datenbank, eigener Datenbankbenutzer, eigener Linux-Benutzer. Nichts von
> DoubleOut wird mitbenutzt oder verändert. Echte Buchhaltungsdaten kommen erst auf den eigenen Server.

## 1. Voraussetzungen

- Ubuntu 24.04 (wie DoubleOut), MySQL 8 (läuft auf dem VPS schon), ASP.NET Core Runtime 10:

  ```bash
  sudo apt-get update
  sudo apt-get install -y aspnetcore-runtime-10.0
  dotnet --list-runtimes   # Microsoft.AspNetCore.App 10.x muss dabei sein
  ```

- Freier Port: Die Buchhaltung nimmt **5900**. DoubleOut verwendet 5100 (Service-Instanz, Adresse für die Verbindung in den Einstellungen: `http://127.0.0.1:5100`) und ab 5101 aufwärts für die Vereine. Prüfen mit
  `ss -ltnp | grep 5900` (keine Ausgabe = frei).

## 2. Linux-Benutzer und Ordner

```bash
sudo useradd --system --home-dir /var/lib/buchhaltung --create-home --shell /usr/sbin/nologin buchhaltung
sudo mkdir -p /opt/buchhaltung/app /var/lib/buchhaltung/belege /etc/buchhaltung
sudo chown -R buchhaltung:buchhaltung /var/lib/buchhaltung
sudo chmod 750 /var/lib/buchhaltung /var/lib/buchhaltung/belege
```

- `/opt/buchhaltung/app`: das Programm (wird bei jedem Update ersetzt).
- `/var/lib/buchhaltung/belege`: Rechnungs-PDFs und später Belege. **7 Jahre aufbewahren, in die Sicherung aufnehmen.**
- `/var/lib/buchhaltung` ist zugleich das Heimverzeichnis. Dort legt ASP.NET seine Schlüssel ab (`.aspnet/DataProtection-Keys`),
  damit Formulare nach einem Neustart weiter funktionieren.

## 3. Datenbank und Datenbankbenutzer

Der Benutzer darf **nur seine eigene Datenbank** sehen. Passwort selbst erzeugen, z. B. mit `openssl rand -base64 24`.

**Test-VPS:**

```bash
sudo mysql <<'SQL'
CREATE DATABASE buchhaltung_test CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci;
CREATE USER 'buchhaltung_test'@'localhost' IDENTIFIED BY 'HIER-PASSWORT';
GRANT ALL PRIVILEGES ON buchhaltung_test.* TO 'buchhaltung_test'@'localhost';
SQL
```

**Eigener Server:** genauso, aber Datenbank und Benutzer heißen `buchhaltung`.

Die Tabellen legt die App beim ersten Start selbst an (Migrationen). Deshalb braucht der Benutzer die Rechte auf seine Datenbank.

## 4. Einstellungen (Umgebungsdatei)

Zugangsdaten stehen nur hier, nie im Repository.

```bash
sudo tee /etc/buchhaltung/buchhaltung.env >/dev/null <<'ENV'
ConnectionStrings__Buchhaltung=Server=localhost;Database=buchhaltung_test;User=buchhaltung_test;Password=HIER-PASSWORT
Belege__Ordner=/var/lib/buchhaltung/belege
ASPNETCORE_URLS=http://127.0.0.1:5900
ASPNETCORE_ENVIRONMENT=Production
Erstbenutzer__Email=deine@adresse.at
Erstbenutzer__Name=Geri
Erstbenutzer__Passwort=HIER-START-PASSWORT
ENV
sudo chown root:buchhaltung /etc/buchhaltung/buchhaltung.env
sudo chmod 640 /etc/buchhaltung/buchhaltung.env
```

Eigener Server: `Database=buchhaltung;User=buchhaltung`.

`Erstbenutzer__*` legt beim ersten Start den ersten Benutzer an, aber nur, solange es noch keinen gibt. Das Start-Passwort muss
mindestens 12 Zeichen haben. Nach der ersten Anmeldung die Zeile `Erstbenutzer__Passwort` wieder löschen (Schritt 7).

## 5. Programm bauen und hochladen

Am PC im Repository (braucht das .NET 10 SDK):

```bash
dotnet publish src/Buchhaltung.Web -c Release -o publish
scp -r publish/* BENUTZER@SERVER:/tmp/buchhaltung-neu/
```

Am Server:

```bash
sudo rsync -a --delete /tmp/buchhaltung-neu/ /opt/buchhaltung/app/
sudo chown -R root:root /opt/buchhaltung/app
```

Das Paket ist etwa 20 MB groß. Es enthält von SkiaSharp (für die PDFs) nur die Linux-x64-Bibliothek; die Dateien für Windows,
Mac und ARM lässt das Projekt beim Veröffentlichen weg (wie bei DoubleOut). Für einen Server mit ARM-Prozessor:
`-p:BuchhaltungZielplattform=linux-arm64`. Vor dem Hochladen den alten Ordner `publish` am PC löschen, sonst bleiben
Dateien eines früheren Veröffentlichens liegen. `rsync --delete` räumt am Server übrige Dateien weg.

Auf dem knappen Test-VPS nicht am Server bauen: Das Bauen braucht mehr Speicher als der Betrieb.

## 6. Dienst einrichten (systemd)

```bash
sudo tee /etc/systemd/system/buchhaltung.service >/dev/null <<'UNIT'
[Unit]
Description=Buchhaltung (Blazor)
After=network.target mysql.service
# Wants statt Requires: Mit Requires stoppt systemd die App mit, wenn MySQL gestoppt wird (z. B. beim automatischen
# Sicherheits-Update von mysql-server um ca. 6 Uhr), startet sie danach aber NICHT wieder. Mit Wants läuft die App weiter,
# meldet kurz „keine Datenbank“ und arbeitet weiter, sobald MySQL wieder da ist.
Wants=mysql.service
# Neustarts nie aufgeben (Vorgabe: nach 5 Fehlstarts in 10 s ist Schluss).
StartLimitIntervalSec=0

[Service]
User=buchhaltung
Group=buchhaltung
WorkingDirectory=/opt/buchhaltung/app
EnvironmentFile=/etc/buchhaltung/buchhaltung.env
ExecStart=/usr/bin/dotnet /opt/buchhaltung/app/Buchhaltung.Web.dll
# always: auch wenn der Prozess „sauber“ endet, startet systemd ihn wieder (ein gewolltes systemctl stop bleibt gestoppt).
Restart=always
RestartSec=5
# Speicher begrenzen, damit DoubleOut auf dem 2-GB-VPS genug behält. .NET liest die Grenze und räumt früher auf.
MemoryHigh=250M
MemoryMax=350M
# Härtung: schreiben nur in die Belegablage und das eigene Heimverzeichnis.
NoNewPrivileges=true
ProtectSystem=strict
ProtectHome=true
ReadWritePaths=/var/lib/buchhaltung
PrivateTmp=true

[Install]
WantedBy=multi-user.target
UNIT
sudo systemctl daemon-reload
sudo systemctl enable --now buchhaltung
```

Prüfen:

```bash
systemctl status buchhaltung --no-pager
journalctl -u buchhaltung -n 50 --no-pager
curl -s -o /dev/null -w "%{http_code}\n" http://127.0.0.1:5900/   # 200
```

Die App braucht etwa 100 bis 180 MB (lokal gemessen: 175 MB nach einigen Rechnungen und PDFs). Den tatsächlichen Wert zeigt `systemctl status buchhaltung` unter „Memory“.

## 7. Erste Anmeldung und 2. Faktor

1. Tunnel öffnen (Schritt 9) und **http://localhost:5900** aufrufen. Mit der E-Mail-Adresse und dem Start-Passwort anmelden.
2. Die App verlangt sofort den 2. Faktor: QR-Code mit einer Authenticator-App scannen (Microsoft/Google Authenticator, Aegis,
   2FAS …) und den 6-stelligen Code eingeben.
3. Die 10 **Wiederherstellungscodes** ausdrucken oder sicher ablegen. Sie werden nur einmal angezeigt. Jeder gilt einmal, falls
   das Handy fehlt.
4. Unter **Mein Konto** (Name oben rechts) ein eigenes Passwort setzen.
5. Am Server das Start-Passwort aus der Umgebungsdatei löschen:

   ```bash
   sudo sed -i '/^Erstbenutzer__Passwort=/d' /etc/buchhaltung/buchhaltung.env
   ```

Nach 5 falschen Versuchen ist die Anmeldung 15 Minuten gesperrt. Jede Anmeldung (auch fehlgeschlagene) steht im Protokoll.
„Diesem Gerät 30 Tage vertrauen“ spart den Code auf dem eigenen PC.

**Passwort vergessen oder Handy und Wiederherstellungscodes weg:** Eine E-Mail zum Zurücksetzen gibt es nicht. Am Server:

```bash
sudo tee -a /etc/buchhaltung/buchhaltung.env >/dev/null <<'ENV'
Erstbenutzer__Passwort=NEUES-PASSWORT-MIN-12-ZEICHEN
Erstbenutzer__Zuruecksetzen=true
ENV
sudo systemctl restart buchhaltung
```

Das setzt das Passwort des Benutzers mit `Erstbenutzer__Email` neu und schaltet den 2. Faktor ab (bei der nächsten Anmeldung neu
einrichten). Danach beide Zeilen wieder löschen und neu starten, sonst wird bei jedem Start zurückgesetzt.

## 8. Erste Schritte in der App

- **Rechnungen → Kunden verwalten:** Kunden mit Anschrift und Stundensatz anlegen.
- **Einstellungen:** Firmenname, Anschrift, IBAN, Logo und Farbschema eintragen. Sie stehen auf Rechnungen und Stundennachweisen.
  Das Logo liegt in der Datenbank und ist damit in der Sicherung. Der Schlüssel für DoubleOut wird mit dem Schlüsselbund in
  `/var/lib/buchhaltung/.aspnet/DataProtection-Keys` verschlüsselt; diesen Ordner mitsichern, sonst muss der Schlüssel nach einer
  Wiederherstellung neu eingegeben werden.

- **Ausgaben → Wiederkehrende Anteile:** Vorlagen für Strom-, Internet- oder Serveranteil anlegen (Prozent der Kosten oder fixer
  Betrag, Intervall, erste Fälligkeit, Begründung). Fällige Anteile zeigt ein gelber Kreis an der Ausgaben-Kachel; gebucht wird
  erst mit „Als Ausgabe buchen“.

- **Einstellungen → E-Mail:** Postfach der Buchhaltung (z. B. `buchhaltung@double-out.at`) eintragen: SMTP-Server und Port
  (easyname: Server aus dem Kundenmenü, 465 = SSL/TLS), Benutzer, Passwort, Absender. Das Passwort wird wie der DoubleOut-Schlüssel
  verschlüsselt. Leere Felder nimmt die App aus der Umgebungsdatei (`Mail__Host`, `Mail__Port`, `Mail__Benutzer`, `Mail__Passwort`,
  `Mail__Absender`, `Mail__AbsenderName`, `Mail__Umleiten`, `Mail__Echt`, `Mail__Abruf`, `Mail__ImapHost`, `Mail__ImapPort`,
  `Mail__ImapOrdner`). Gesendet wird nur mit **Umleiten an** (Testbetrieb: alles an diese Adresse) oder mit dem Haken
  **An echte Empfänger senden**. Aus einer Test-Datenbank (Name enthält „test“, z. B. `buchhaltung_test`) geht nie etwas an Kunden.
  Mit „Test-Mail senden“ prüfen. Danach unter Rechnungen bei einer ausgestellten Rechnung „Per E-Mail senden …“.
- **Postfach abrufen:** Haken „Postfach alle 5 Minuten abrufen“ setzen (IMAP, Port 993, Server leer = wie SMTP). Das Postfach wird
  nur gelesen, wie der Posteingang in DoubleOut. Neue Mails der letzten 30 Tage erscheinen unter dem Menüpunkt **Postfach**; PDFs und
  Bilder daraus lassen sich als Ausgabe buchen oder als Beleg zu einer Ausgabe ohne Beleg nachreichen. Mails vom Postfach selbst (z. B.
  Test-Mails) stehen unter „Ignoriert“. Die Anhänge liegen in der Belegablage unter `postfach/`.

- **Einstellungen → Fahrtenbuch: Routendienst:** den Schlüssel aus dem HeiGIT-Konto einfügen (Login über
  <https://openrouteservice.org> bzw. <https://routing.heigit.org>, Dashboard → API Key). Das ist derselbe Schlüssel wie bei DoubleOut:
  Die Nutzungsbedingungen erlauben nur ein Konto je Person, und das Konto bietet nur einen Schlüssel. Buchhaltung und DoubleOut teilen
  sich damit das Tageskontingent (die Buchhaltung braucht je Fahrt 3 Abfragen). Er wird verschlüsselt gespeichert.
  Leer nimmt die App `Routen__OrsSchluessel` aus der Umgebungsdatei; die App fragt den neuen Host `api.heigit.org` (der alte `api.openrouteservice.org` ist abgekündigt), umstellbar wie bei DoubleOut über
  `Routen__OrsBasisUrl` und `Routen__OrsOrtssucheUrl` umstellen. „Verbindung prüfen“ rechnet eine Probestrecke Klagenfurt → Villach.
  Route: schnellste (Vorgabe) oder kürzeste [prüfen mit Steuerberatung, welche fürs Kilometergeld zählt].
- **Fahrt per Standort:** Am Handy die installierte App (über `https://…ts.net`, der Browser gibt den Standort nur über HTTPS heraus)
  öffnen, unter **Fahrtenbuch** den Kilometerstand prüfen und **Abfahrt** antippen; beim ersten Mal fragt das Handy, ob die App den
  Standort verwenden darf. Am Ziel Kilometerstand eintragen und **Ankunft** antippen. Die begonnene Fahrt liegt in der Datenbank und
  übersteht Neuladen und Schließen der App. Danach Zweck und Kunde eintragen und speichern. An HeiGIT gehen nur die Koordinaten.

- Ausgestellte Rechnungen sind endgültig (Nummer, PDF in der Belegablage). Zum Testen also ruhig ausprobieren, aber auf dem
  Test-VPS keine echten Rechnungen ausstellen.

## 9. Öffnen über einen SSH-Tunnel

Am PC:

```bash
ssh -L 5900:127.0.0.1:5900 BENUTZER@SERVER
```

Solange die Verbindung offen ist, im Browser **http://localhost:5900** öffnen. Unter Windows geht das genauso in PowerShell
(OpenSSH ist dabei) oder mit PuTTY (Connection → SSH → Tunnels: Source port 5900, Destination 127.0.0.1:5900).

Am Mini-PC geht es ohne Tunnel über HTTPS (Tailscale oder nginx mit Let's Encrypt), siehe
[einrichtung-mini-pc.md](einrichtung-mini-pc.md), Schritt 8.

## 10. Sicherung

Täglich Datenbank, Belege und Schlüsselbund in ein Archiv mit Prüfsumme, mit Kopie an einen zweiten Ort: eigene Anleitung
[sicherung.md](sicherung.md) (Skripte in `tools/sicherung/`, systemd-Timer, Wiederherstellen). **Erst am Mini-PC einrichten**, am
Test-VPS liegen nur Testdaten.

## 11. Update

Wie am Mini-PC: neue Version mit `tools\update-server.ps1` hochladen und in der App unter Einstellungen > Programm-Update
einspielen. Einrichten und Ablauf: [einrichtung-mini-pc.md](einrichtung-mini-pc.md), Abschnitt 12.

Am Test-VPS heißt die Datenbank `buchhaltung_test`. Damit die Sicherung vor dem Update die richtige Datenbank nimmt, einmal:

```bash
echo DATENBANK=buchhaltung_test | sudo tee /etc/buchhaltung/sicherung.env
```
```bash
sudo chmod 600 /etc/buchhaltung/sicherung.env
```

Den täglichen Sicherungs-Timer am VPS nicht einschalten (nur Testdaten); `-Einrichten` schaltet ihn auch nicht ein.

## 12. Vom Test-VPS wieder entfernen

Wenn der eigene Server läuft und der Test vorbei ist:

```bash
sudo systemctl disable --now buchhaltung buchhaltung-update.path
sudo rm /etc/systemd/system/buchhaltung.service /etc/systemd/system/buchhaltung-update.*
sudo systemctl daemon-reload
sudo mysql -e "DROP DATABASE buchhaltung_test; DROP USER 'buchhaltung_test'@'localhost';"
sudo rm -r /opt/buchhaltung /etc/buchhaltung /var/lib/buchhaltung /var/lib/buchhaltung-update /var/backups/buchhaltung
sudo userdel buchhaltung
```

Testdaten nicht auf den eigenen Server übernehmen. Dort mit leerer Datenbank starten.
