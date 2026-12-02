# Installation

Diese Anleitung gilt für zwei Fälle:

- **Zum Testen auf dem easyname-VPS**, auf dem schon DoubleOut läuft (2 GB Arbeitsspeicher, knapp).
- **Auf dem eigenen Server** (Mini-PC mit VMs) in einer eigenen Linux-VM.

Die Schritte sind gleich. Wo sie sich unterscheiden, steht es dabei.

> **Wichtig, solange es keine Anmeldung gibt:** Die Anmeldung (Passwort + 2. Faktor) kommt erst mit einem späteren Schritt.
> Bis dahin darf die Buchhaltung **nicht über nginx oder eine Domain erreichbar sein**. Sie lauscht nur auf `127.0.0.1`, und du
> öffnest sie über einen SSH-Tunnel (Schritt 8).

> **Auf dem DoubleOut-VPS nur Testdaten.** Eigene Datenbank, eigener Datenbankbenutzer, eigener Linux-Benutzer. Nichts von
> DoubleOut wird mitbenutzt oder verändert. Echte Buchhaltungsdaten kommen erst auf den eigenen Server.

## 1. Voraussetzungen

- Ubuntu 24.04 (wie DoubleOut), MySQL 8 (läuft auf dem VPS schon), ASP.NET Core Runtime 10:

  ```bash
  sudo apt-get update
  sudo apt-get install -y aspnetcore-runtime-10.0
  dotnet --list-runtimes   # Microsoft.AspNetCore.App 10.x muss dabei sein
  ```

- Freier Port: Die Buchhaltung nimmt **5900**. DoubleOut verwendet 5000 und ab 5101 aufwärts. Prüfen mit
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
ENV
sudo chown root:buchhaltung /etc/buchhaltung/buchhaltung.env
sudo chmod 640 /etc/buchhaltung/buchhaltung.env
```

Eigener Server: `Database=buchhaltung;User=buchhaltung`.

## 5. Programm bauen und hochladen

Am PC im Repository (braucht das .NET 10 SDK):

```bash
dotnet publish src/Buchhaltung.Web -c Release -o veroeffentlicht
scp -r veroeffentlicht/* BENUTZER@SERVER:/tmp/buchhaltung-neu/
```

Am Server:

```bash
sudo rsync -a --delete /tmp/buchhaltung-neu/ /opt/buchhaltung/app/
sudo chown -R root:root /opt/buchhaltung/app
```

Das Paket ist etwa 20 MB groß. Es enthält von SkiaSharp (für die PDFs) nur die Linux-x64-Bibliothek; die Dateien für Windows,
Mac und ARM lässt das Projekt beim Veröffentlichen weg (wie bei DoubleOut). Für einen Server mit ARM-Prozessor:
`-p:BuchhaltungZielplattform=linux-arm64`. Vor dem Hochladen den alten Ordner `veroeffentlicht` am PC löschen, sonst bleiben
Dateien eines früheren Veröffentlichens liegen. `rsync --delete` räumt am Server übrige Dateien weg.

Auf dem knappen Test-VPS nicht am Server bauen: Das Bauen braucht mehr Speicher als der Betrieb.

## 6. Dienst einrichten (systemd)

```bash
sudo tee /etc/systemd/system/buchhaltung.service >/dev/null <<'UNIT'
[Unit]
Description=Buchhaltung (Blazor)
After=network.target mysql.service
Requires=mysql.service

[Service]
User=buchhaltung
Group=buchhaltung
WorkingDirectory=/opt/buchhaltung/app
EnvironmentFile=/etc/buchhaltung/buchhaltung.env
ExecStart=/usr/bin/dotnet /opt/buchhaltung/app/Buchhaltung.Web.dll
Restart=on-failure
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

## 7. Erste Schritte in der App

- **Rechnungen → Kunden verwalten:** Kunden mit Anschrift und Stundensatz anlegen.
- **Firmenangaben** (Name, Anschrift, IBAN) und Farbschema kommen mit der Einstellungsseite. Bis dahin stehen auf Rechnungen
  Platzhalter. Zum Testen kannst du sie direkt in der Datenbank setzen:

  ```bash
  sudo mysql buchhaltung_test -e "REPLACE INTO Einstellungen (Schluessel, Wert) VALUES ('Firma.Angaben',
  '{\"Name\":\"Dein Firmenname\",\"Beschreibung\":\"IT-Dienstleistungen\",\"Strasse\":\"…\",\"Plz\":\"…\",\"Ort\":\"…\",\"Email\":\"…\",\"Iban\":\"AT…\"}')"
  ```

- Ausgestellte Rechnungen sind endgültig (Nummer, PDF in der Belegablage). Zum Testen also ruhig ausprobieren, aber auf dem
  Test-VPS keine echten Rechnungen ausstellen.

## 8. Öffnen über einen SSH-Tunnel

Am PC:

```bash
ssh -L 5900:127.0.0.1:5900 BENUTZER@SERVER
```

Solange die Verbindung offen ist, im Browser **http://localhost:5900** öffnen. Unter Windows geht das genauso in PowerShell
(OpenSSH ist dabei) oder mit PuTTY (Connection → SSH → Tunnels: Source port 5900, Destination 127.0.0.1:5900).

Erst wenn die Anmeldung fertig ist, kommt die Buchhaltung hinter nginx mit HTTPS, und auch dann am besten nur über VPN.

## 9. Sicherung

Täglich Datenbank und Belege sichern, z. B. per Cron um 3 Uhr:

```bash
sudo tee /etc/cron.d/buchhaltung-sicherung >/dev/null <<'CRON'
0 3 * * * root mkdir -p /var/backups/buchhaltung && mysqldump --single-transaction buchhaltung_test | gzip > /var/backups/buchhaltung/db-$(date +\%F).sql.gz && tar czf /var/backups/buchhaltung/belege-$(date +\%F).tar.gz -C /var/lib/buchhaltung belege
CRON
```

Eigener Server: Datenbankname `buchhaltung`, und die Sicherung zusätzlich außerhalb des Mini-PCs ablegen (NAS oder Cloud).

## 10. Update

```bash
# am PC: Schritt 5 (publish + scp)
sudo systemctl stop buchhaltung
sudo rsync -a --delete /tmp/buchhaltung-neu/ /opt/buchhaltung/app/
sudo systemctl start buchhaltung
journalctl -u buchhaltung -n 30 --no-pager
```

Neue Migrationen spielt die App beim Start selbst ein. Vorher sichern (Schritt 9 von Hand ausführen).

## 11. Vom Test-VPS wieder entfernen

Wenn der eigene Server läuft und der Test vorbei ist:

```bash
sudo systemctl disable --now buchhaltung
sudo rm /etc/systemd/system/buchhaltung.service /etc/cron.d/buchhaltung-sicherung
sudo systemctl daemon-reload
sudo mysql -e "DROP DATABASE buchhaltung_test; DROP USER 'buchhaltung_test'@'localhost';"
sudo rm -r /opt/buchhaltung /etc/buchhaltung /var/lib/buchhaltung /var/backups/buchhaltung
sudo userdel buchhaltung
```

Testdaten nicht auf den eigenen Server übernehmen. Dort mit leerer Datenbank starten.
