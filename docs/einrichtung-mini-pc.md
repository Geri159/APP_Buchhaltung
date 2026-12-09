# Buchhaltung auf dem Homeserver (Mini-PC) einrichten

Diese Anleitung ist eigenständig. Sie richtet die Buchhaltung (Blazor-App aus dem Repository **Geri159/APP_Buchhaltung**) in einer
eigenen Linux-VM auf dem Mini-PC ein: Datenbank, Dienst, Zugriff über HTTPS ohne SSH-Tunnel, tägliche Sicherung und die Verbindung
zur DoubleOut-Service-Instanz. Jeder Befehl steht für sich. Bitte **einzeln** eingeben, nicht mehrere auf einmal einfügen.

Am Ende läuft:

| Was | Wo |
|---|---|
| Buchhaltung (ASP.NET Core 10) | VM `buchhaltung`, Dienst `buchhaltung`, nur auf `127.0.0.1:5900` |
| Datenbank | MySQL 8 in derselben VM, Datenbank `buchhaltung`, Benutzer `buchhaltung` |
| Belege (PDFs) | `/var/lib/buchhaltung/belege` |
| Zugriff | `https://…` über Tailscale (empfohlen) oder nginx mit Let's Encrypt |
| Sicherung | täglich 3 Uhr nach `/var/backups/buchhaltung` + zweiter Ort (NAS) |

Platzhalter in GROSSBUCHSTABEN durch eigene Werte ersetzen.

---

## 1. Voraussetzungen

**VM**

- Ubuntu Server 24.04 LTS, 2 vCPU, 2 GB RAM (die App braucht 100 bis 200 MB, MySQL etwa 400 MB), 20 GB Platte.
  Belege brauchen grob 50 MB pro Jahr.
- Feste IP im internen Netz (am Router oder in der VM vergeben), im Folgenden `VM-IP`.
- Zeitzone Wien: `sudo timedatectl set-timezone Europe/Vienna`
- Ein Benutzer mit `sudo` und SSH-Zugang (im Folgenden `BENUTZER`).

**Ports**

| Port | Wer | Offen für |
|---|---|---|
| 5900 | Buchhaltung | nur `127.0.0.1`, nie nach außen |
| 3306 | MySQL | nur `127.0.0.1` (Vorgabe von Ubuntu) |
| 443 | Tailscale bzw. nginx | Variante A: nur im Tailnet, kein Port am Router. Variante B: Router leitet 443 und 80 an die VM |
| 5100 | DoubleOut-Service-Instanz | nur wenn DoubleOut in einer anderen VM läuft: von `VM-IP` (Abschnitt 9) |

**Am PC** (zum Bauen): .NET 10 SDK und das Repository APP_Buchhaltung (`git clone`, danach `git pull`).

**In KeePass anlegen** (werden unterwegs gebraucht):

- „Buchhaltung MySQL“: Passwort, erzeugt mit `openssl rand -base64 24`
- „Buchhaltung Anmeldung“: E-Mail und Start-Passwort (mind. 12 Zeichen), später das eigene Passwort und die Wiederherstellungscodes
- „Buchhaltung ↔ DoubleOut“: Schlüssel, 64 Zeichen, nur Buchstaben und Ziffern
- Inhalt der Datei `/etc/buchhaltung/buchhaltung.env` (Schritt 5), weil sie nicht in der Sicherung steckt

---

## 2. Pakete

```bash
sudo apt-get update
```
```bash
sudo apt-get install -y mysql-server rsync curl
```
```bash
sudo apt-get install -y aspnetcore-runtime-10.0
```

Findet apt `aspnetcore-runtime-10.0` nicht, zuerst die .NET-Quelle für Ubuntu einbinden und den Befehl wiederholen:

```bash
sudo add-apt-repository -y ppa:dotnet/backports
```

Prüfen (in der Liste muss `Microsoft.AspNetCore.App 10.` stehen):

```bash
dotnet --list-runtimes
```

## 3. Linux-Benutzer und Ordner

```bash
sudo useradd --system --home-dir /var/lib/buchhaltung --create-home --shell /usr/sbin/nologin buchhaltung
```
```bash
sudo mkdir -p /opt/buchhaltung/app /opt/buchhaltung/werkzeuge /var/lib/buchhaltung/belege /etc/buchhaltung /var/backups/buchhaltung
```
```bash
sudo chown -R buchhaltung:buchhaltung /var/lib/buchhaltung
```
```bash
sudo chmod 750 /var/lib/buchhaltung /var/lib/buchhaltung/belege
```
```bash
sudo chmod 700 /var/backups/buchhaltung
```

- `/opt/buchhaltung/app`: das Programm, wird bei jedem Update ersetzt.
- `/var/lib/buchhaltung`: Belege und der Schlüsselbund der App (`.aspnet`). Beides gehört in die Sicherung.

## 4. Datenbank

MySQL-Konsole öffnen:

```bash
sudo mysql
```

Darin diese drei Zeilen einzeln eingeben (`MYSQL-PASSWORT` aus KeePass):

```sql
CREATE DATABASE buchhaltung CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci;
```
```sql
CREATE USER 'buchhaltung'@'localhost' IDENTIFIED BY 'MYSQL-PASSWORT';
```
```sql
GRANT ALL PRIVILEGES ON buchhaltung.* TO 'buchhaltung'@'localhost';
```

Mit `exit` verlassen. Die Tabellen legt die App beim ersten Start selbst an.

## 5. Einstellungen (Umgebungsdatei)

```bash
sudo nano /etc/buchhaltung/buchhaltung.env
```

Inhalt (Werte ersetzen), mit Strg+O speichern und Strg+X schließen:

```
ConnectionStrings__Buchhaltung=Server=localhost;Database=buchhaltung;User=buchhaltung;Password=MYSQL-PASSWORT
Belege__Ordner=/var/lib/buchhaltung/belege
ASPNETCORE_URLS=http://127.0.0.1:5900
ASPNETCORE_ENVIRONMENT=Production
Erstbenutzer__Email=DEINE@ADRESSE.AT
Erstbenutzer__Name=Geri
Erstbenutzer__Passwort=START-PASSWORT
```

Nur root und die App dürfen sie lesen:

```bash
sudo chown root:buchhaltung /etc/buchhaltung/buchhaltung.env
```
```bash
sudo chmod 640 /etc/buchhaltung/buchhaltung.env
```

| Variable | Bedeutung |
|---|---|
| `ConnectionStrings__Buchhaltung` | Verbindung zur Datenbank aus Schritt 4 |
| `Belege__Ordner` | Ablage der PDFs und Belege |
| `ASPNETCORE_URLS` | Adresse der App, **nur** `127.0.0.1` |
| `Erstbenutzer__*` | legt beim ersten Start den ersten Benutzer an (nur solange es keinen gibt) |
| `Proxy__Adressen` | nur nötig, wenn nginx in einer **anderen** VM läuft: deren IP (Abschnitt 8, Variante B) |

## 6. Programm bauen und hochladen

Am PC im Ordner des Repositorys (Windows-Eingabeaufforderung), einzeln:

```
git pull
```
```
rmdir /s /q publish
```
```
dotnet publish src/Buchhaltung.Web -c Release -o publish
```
```
scp -r publish/* BENUTZER@VM-IP:/tmp/buchhaltung-neu/
```
```
scp tools/systemd/buchhaltung.service tools/sicherung/* BENUTZER@VM-IP:/tmp/
```

(PowerShell statt `rmdir`: `Remove-Item -Recurse -Force publish`. Fehlt `/tmp/buchhaltung-neu` am Server, vorher dort
`mkdir -p /tmp/buchhaltung-neu`.)

Am Server:

```bash
sudo rsync -a --delete /tmp/buchhaltung-neu/ /opt/buchhaltung/app/
```
```bash
sudo chown -R root:root /opt/buchhaltung/app
```

## 7. Dienst einrichten

```bash
sudo install -m 644 /tmp/buchhaltung.service /etc/systemd/system/buchhaltung.service
```
```bash
sudo systemctl daemon-reload
```
```bash
sudo systemctl enable --now buchhaltung
```

Prüfen:

```bash
systemctl status buchhaltung --no-pager
```
```bash
journalctl -u buchhaltung -n 30 --no-pager
```
```bash
curl -s -o /dev/null -w "%{http_code}\n" http://127.0.0.1:5900/
```

Die letzte Zeile muss `200` ausgeben.

**Dienst von vor Dezember 2026 nachrüsten.** Ältere Dienstdateien hatten `Requires=mysql.service`. Dann stoppt systemd die App,
sobald MySQL gestoppt wird (z. B. beim automatischen Sicherheits-Update von mysql-server gegen 6 Uhr früh), und startet sie danach
nicht wieder: Die Seite zeigt 502. Einmal am Server, Befehl für Befehl:

```bash
sudo sed -i 's/^Requires=mysql.service/Wants=mysql.service/' /etc/systemd/system/buchhaltung.service
```
```bash
sudo sed -i 's/^Restart=on-failure/Restart=always/' /etc/systemd/system/buchhaltung.service
```
```bash
sudo systemctl daemon-reload
```
```bash
sudo systemctl restart buchhaltung
```
```bash
systemctl show buchhaltung -p Requires -p Wants -p Restart
```

In der letzten Ausgabe darf bei `Requires=` kein `mysql.service` mehr stehen, bei `Wants=` schon, und `Restart=always`.

## 8. Zugriff über HTTPS (ohne SSH-Tunnel)

Die App lauscht nur auf `127.0.0.1`. Davor kommt ein Dienst, der HTTPS spricht. Anmeldung mit Passwort und 2. Faktor gilt in
beiden Varianten.

### Variante A: Tailscale (empfohlen)

Kein offener Port am Router, gültiges Zertifikat, erreichbar von allen eigenen Geräten im Tailnet (PC, Handy) von überall.

1. In der Tailscale-Verwaltung (login.tailscale.com → DNS) **MagicDNS** und **HTTPS Certificates** einschalten.
2. In der VM:

   ```bash
   curl -fsSL https://tailscale.com/install.sh | sh
   ```
   ```bash
   sudo tailscale up --hostname=buchhaltung
   ```

   Den angezeigten Link öffnen und die VM ins Tailnet aufnehmen.

   ```bash
   sudo tailscale serve --bg 5900
   ```

3. Die Ausgabe nennt die Adresse, etwa **`https://buchhaltung.TAILNET.ts.net`**. Auf PC oder Handy (mit Tailscale-App) öffnen.

Prüfen bzw. später abschalten: `tailscale serve status`, `sudo tailscale serve --https=443 off`.

`tailscale serve` meldet sich bei der App von `127.0.0.1` mit `X-Forwarded-Proto: https`. Die App übernimmt das ohne weitere
Einstellung (`Proxy__Adressen` bleibt leer), setzt die Cookies daher als `Secure` und die App lässt sich installieren
(Abschnitt 9, „App installieren“). Kurzer Test in der VM, es muss eine Zeile `Strict-Transport-Security: …` erscheinen:

```bash
curl -s -o /dev/null -D - -H "X-Forwarded-Proto: https" -H "Host: buchhaltung" http://127.0.0.1:5900/ | grep -i strict-transport
```

Gilt nur, solange `tailscale serve` auf derselben VM läuft. Läuft Tailscale in einer anderen VM, deren IP in `Proxy__Adressen`
eintragen (Abschnitt 5).

### Variante B: nginx mit Let's Encrypt (öffentliche Adresse)

Nur wenn die Buchhaltung ohne Tailscale aus dem Internet erreichbar sein soll. Voraussetzungen: ein DNS-Name (z. B.
`buchhaltung.double-out.at`) zeigt auf die öffentliche IP des Anschlusses, der Router leitet 80 und 443 an `VM-IP`.

```bash
sudo apt-get install -y nginx certbot python3-certbot-nginx
```

Die Vorlage `tools/nginx/buchhaltung.conf` aus dem Repository hochladen (am PC: `scp tools/nginx/buchhaltung.conf BENUTZER@VM-IP:/tmp/`), dann:

```bash
sudo install -m 644 /tmp/buchhaltung.conf /etc/nginx/sites-available/buchhaltung
```
```bash
sudo sed -i 's/NAME/buchhaltung.double-out.at/' /etc/nginx/sites-available/buchhaltung
```
```bash
sudo ln -s /etc/nginx/sites-available/buchhaltung /etc/nginx/sites-enabled/buchhaltung
```
```bash
sudo nginx -t
```
```bash
sudo systemctl reload nginx
```
```bash
sudo certbot --nginx -d buchhaltung.double-out.at
```

certbot trägt das Zertifikat ein, leitet HTTP auf HTTPS um und erneuert automatisch. Die App übernimmt Absender und `https` aus den
Weiterleitungs-Headern von nginx (nur von `127.0.0.1`). Läuft nginx in einer anderen VM, deren IP in der Umgebungsdatei als
`Proxy__Adressen=IP` ergänzen und `ASPNETCORE_URLS` auf `http://VM-IP:5900` stellen (dann die Firewall so setzen, dass nur diese IP
an Port 5900 darf).

In der Vorlage stehen auskommentierte `allow`/`deny`-Zeilen, um den Zugriff auf Heimnetz und Tailscale zu beschränken.

## 9. Erste Anmeldung

1. Die Adresse aus Schritt 8 öffnen und mit E-Mail und Start-Passwort anmelden.
2. Den 2. Faktor einrichten: QR-Code mit einer Authenticator-App scannen (Microsoft/Google Authenticator, Aegis, 2FAS), Code eingeben.
3. Die 10 Wiederherstellungscodes in KeePass ablegen. Sie werden nur einmal angezeigt.
4. Unter **Mein Konto** ein eigenes Passwort setzen.
5. Das Start-Passwort aus der Umgebungsdatei löschen und neu starten:

   ```bash
   sudo sed -i '/^Erstbenutzer__Passwort=/d' /etc/buchhaltung/buchhaltung.env
   ```
   ```bash
   sudo systemctl restart buchhaltung
   ```

6. Unter **Einstellungen** Firma, Anschrift, IBAN, Logo und Farbschema eintragen.
7. Die App auf Handy und PC installieren (folgender Abschnitt).

### App installieren (Handy und PC)

Die Buchhaltung lässt sich wie eine App installieren: eigenes Symbol am Startbildschirm bzw. im Startmenü, eigenes Fenster ohne
Adressleiste. Voraussetzung ist HTTPS, also die Adresse `https://buchhaltung.TAILNET.ts.net` aus Schritt 8 (Variante A) bzw. die
eigene Adresse bei Variante B. Über `http://VM-IP:5900` geht es nicht. Auf jedem Gerät muss Tailscale verbunden sein.

Das Symbol zeigt oben das Firmenzeichen und darunter eine Banderole „BUCHHALTUNG“ in der Farbe des Farbschemas, damit spätere
Firmen-Apps gleich aussehen und sich nur im Text der Banderole unterscheiden (Text änderbar mit `App__Banderole=…` in der
Umgebungsdatei). Das Zeichen kommt aus **Einstellungen → App-Symbol** („Logo für dunklen Hintergrund“, helle Fassung, dunkle
Fläche); ohne dieses das Firmenlogo auf weißer Fläche, ohne beide ein „B“. Deshalb zuerst Logo und Farbschema eintragen, dann
installieren. Ein späteres neues Logo übernimmt der Browser beim
nächsten Abgleich von selbst (kann einige Tage dauern); sofort geht es mit Deinstallieren und neu Installieren.

| Gerät | So geht es |
|---|---|
| **Android** (Chrome) | Adresse öffnen, anmelden, Menü ⋮ → **Zum Startbildschirm hinzufügen** → **Installieren** |
| **iPhone/iPad** (Safari) | Adresse in **Safari** öffnen, Teilen-Knopf □↑ → **Zum Home-Bildschirm** → **Hinzufügen** |
| **Windows** (Edge) | Adresse öffnen, Menü … → **Apps** → **Diese Website als App installieren** |
| **Windows/Mac** (Chrome) | Adresse öffnen, Symbol „Installieren“ rechts in der Adressleiste (Bildschirm mit Pfeil) → **Installieren** |

Danach meldet man sich in der App einmal neu an (2. Faktor wie gewohnt). Die Anmeldung gilt 30 Tage, solange die App benutzt wird.

**Ohne Verbindung** (kein Netz, Tailscale aus, Server aus) zeigt die App die Seite „Keine Verbindung“ mit **Erneut versuchen**.
Offline wird bewusst nichts angezeigt und nichts gebucht: Die App speichert keine Seiten oder Zahlen am Gerät, gebucht wird
immer direkt in der Datenbank am Server.

Zum Entfernen: Android Symbol lange drücken → **Deinstallieren**; iPhone Symbol lange drücken → **App entfernen**; Windows Startmenü
→ Rechtsklick auf **Buchhaltung** → **Deinstallieren**.

## 10. Verbindung zu DoubleOut

Die Buchhaltung holt Rechnungen, Zahlungen und Kunden von der DoubleOut-**Service-Instanz** ab. Die Service-Instanz lauscht auf
Port **5100**. Welche Variante gilt, hängt davon ab, wo sie läuft:

| DoubleOut läuft … | In der Buchhaltung „Wo läuft die Service-Instanz?“ | Adresse | `Buchhaltung__Zugriff` in DoubleOut |
|---|---|---|---|
| in **derselben VM** | Gleicher Server | `http://127.0.0.1:5100` | `Lokal` |
| in einer **anderen VM** am Mini-PC | Andere VM am eigenen Server, internes Netz | `http://DOUBLEOUT-VM-IP:5100` | `Netz` |
| auf einem **anderen Server** | Anderer Server, über HTTPS | `https://service.double-out.at` | `Https` |

Zahlungen aus dem Bankabgleich an DoubleOut zurückmelden geht nur bei „Gleicher Server“. In den anderen Fällen holt die Buchhaltung
nur ab.

**a) In DoubleOut** (Service-Instanz, angemeldet mit dem Service-Konto): *Verwaltung → Betrieb-Einstellungen*, Gruppe „Buchhaltung“:

- „Schlüssel der Buchhaltung“: Schlüssel aus KeePass
- „Zugriff“: laut Tabelle
- „Erlaubte Adressen“: bei `Netz` die `VM-IP` der Buchhaltung, bei `Https` die öffentliche IP des Anschlusses, bei `Lokal` leer

Speichern, ein Neustart ist nicht nötig.

**Nur bei `Netz`** muss DoubleOut auch auf seiner internen Adresse lauschen. In der DoubleOut-VM `ASPNETCORE_URLS` in
`/etc/doubleout/doubleout.env` auf `http://127.0.0.1:5100;http://DOUBLEOUT-VM-IP:5100` setzen, `sudo systemctl restart doubleout`
ausführen und in der Firewall der DoubleOut-VM Port 5100 nur für die Buchhaltung öffnen:

```bash
sudo ufw allow from VM-IP to any port 5100 proto tcp
```

**b) Prüfen** aus der Buchhaltungs-VM (bei „Gleicher Server“ mit `127.0.0.1`), Schlüssel in **einer** Zeile:

```bash
curl -i -H "X-Buchhaltung-Schluessel: SCHLUESSEL" http://DOUBLEOUT-VM-IP:5100/api/buchhaltung/ping
```

| Antwort | Bedeutung |
|---|---|
| `200` mit `"instanz":"doubleout"` | passt |
| `401` | Schlüssel falsch |
| `404` | Schlüssel in DoubleOut nicht gespeichert, falsche Instanz oder Zugriff/erlaubte Adressen passen nicht |
| keine Verbindung | falscher Port, DoubleOut lauscht nicht auf der Adresse oder Firewall |

**c) In der Buchhaltung:** *Einstellungen → Verbindung zu DoubleOut*: Art und Adresse laut Tabelle, Schlüssel, Abholen „stündlich“,
„Verbindung testen“, **Speichern**, dann „Jetzt abholen“. Unter dem Knopf steht danach der Lauf („… Rechnungen geprüft, … neu“).

## 11. Sicherung

Täglich um 3 Uhr Datenbank, Belege und Schlüsselbund in ein Archiv mit Prüfsumme, mit Kopie an einen zweiten Ort. Die Dateien aus
`tools/sicherung/` liegen seit Schritt 6 in `/tmp`.

```bash
sudo install -m 750 /tmp/buchhaltung-sicherung.sh /tmp/buchhaltung-wiederherstellen.sh /opt/buchhaltung/werkzeuge/
```
```bash
sudo install -m 600 /tmp/sicherung.env.beispiel /etc/buchhaltung/sicherung.env
```
```bash
sudo install -m 644 /tmp/buchhaltung-sicherung.service /tmp/buchhaltung-sicherung.timer /etc/systemd/system/
```
```bash
sudo nano /etc/buchhaltung/sicherung.env
```

Darin den zweiten Ort eintragen, z. B. die eingehängte NAS-Freigabe `KOPIE_NACH=/mnt/nas/buchhaltung` oder per SSH
`KOPIE_NACH=sicherung@NAS-IP:/sicherung/buchhaltung`. Optional `MELDEN_URL=https://ntfy.sh/GEHEIMES-THEMA` für eine Meldung aufs
Handy, wenn eine Sicherung fehlschlägt. Dann:

```bash
sudo systemctl daemon-reload
```
```bash
sudo systemctl enable --now buchhaltung-sicherung.timer
```
```bash
sudo systemctl start buchhaltung-sicherung
```
```bash
journalctl -u buchhaltung-sicherung -n 20 --no-pager
```

Die letzte Zeile lautet etwa `Sicherung buchhaltung-2027-01-10_2215.tar.gz (1.2M) in /var/backups/buchhaltung und …`.

Aufbewahrung: täglich 30 Tage, die Sicherung vom 1. des Monats 12 Monate (`TAEGLICH_AUFHEBEN`, `MONATLICH_AUFHEBEN`). Jede Sicherung
enthält alle Jahre samt Belegen. Zusätzlich einmal im Jahr nach dem Jahresabschluss eine Sicherung auf einen Datenträger außer Haus.

**Wiederherstellen** (ersetzt Datenbank und Belege durch den Stand der Sicherung, fragt vorher mit `JA` nach):

```bash
sudo ls -lt /var/backups/buchhaltung
```
```bash
sudo /opt/buchhaltung/werkzeuge/buchhaltung-wiederherstellen.sh /var/backups/buchhaltung/buchhaltung-JJJJ-MM-TT_HHMM.tar.gz
```

Auf einem neuen Rechner zuerst Schritte 1 bis 7 durchgehen (Umgebungsdatei aus KeePass), dann Schritt 11 und die Sicherung vom
zweiten Ort nach `/var/backups/buchhaltung` kopieren und wiederherstellen.

## 12. Update

Wie bei DoubleOut: Am PC die neue Version bauen und auf den Server legen (Ordner `/opt/buchhaltung/bereit`), dann in der App
unter **Einstellungen > Programm-Update** auf „Update durchführen“ tippen. Die App sichert zuerst (Datenbank, Belege, Schlüsselbund
mit `buchhaltung-sicherung.sh`), tauscht dann das Programm und startet neu; sie ist dabei etwa eine Minute nicht erreichbar.
Startet die neue Version nicht, kommt die vorherige automatisch zurück (die Datenbank bleibt, wie sie ist; Rücksicherung siehe
Abschnitt 11). Schlägt die Sicherung fehl, wird nichts getauscht. Protokoll und Ergebnis zeigt die Karte „Programm-Update“.

Die App darf dafür nichts selbst tauschen: Sie legt nur einen Auftrag in `/var/lib/buchhaltung/update-auftrag` ab, das Update macht
der Dienst `buchhaltung-update` als root (`tools/update/`).

### Einmal einrichten

Am PC in PowerShell im Ordner des Repositorys (`BENUTZER` = dein Linux-Benutzer in der VM, `VM-IP` = Adresse der VM oder ihr
Tailscale-Name):

```
setx BUCHHALTUNG_SERVER VM-IP
```
```
setx BUCHHALTUNG_BENUTZER BENUTZER
```

PowerShell-Fenster schließen und neu öffnen (erst dann gelten die Werte). Dann:

```
powershell -ExecutionPolicy Bypass -File tools\update-server.ps1 -Einrichten -Jetzt
```

Das baut die App nach `publish`, lädt sie hoch, richtet am Server das Update aus der App ein (`update-einrichten.sh`: Ordner,
`buchhaltung-update.service` und `buchhaltung-update.path`, fehlt `buchhaltung-sicherung.sh`, kommt es mit) und spielt die Version
gleich ein. `-Jetzt` braucht es nur diesmal, weil die laufende Version die Karte „Programm-Update“ noch nicht hat. Windows fragt
zweimal nach dem SSH-Passwort, der Server einmal nach dem sudo-Passwort. Mit SSH-Schlüssel (`ssh-keygen`, dann den Inhalt von
`%USERPROFILE%\.ssh\id_ed25519.pub` am Server in `~/.ssh/authorized_keys`) entfallen die SSH-Passwörter.

### Jedes Update

```
powershell -ExecutionPolicy Bypass -File tools\update-server.ps1
```

Danach in der App: Einstellungen > Programm-Update > „Update durchführen“ > „Ja, jetzt aktualisieren“.

Das Skript macht `git pull`, leert `publish`, ruft `dotnet publish src/Buchhaltung.Web -c Release -o publish` auf und packt nach
`/opt/buchhaltung/bereit` aus; bei einem Fehler bricht es ab. Weitere Schalter: `-Jetzt` (gleich einspielen, ohne App),
`-OhnePull`, `-Server`, `-Benutzer`, `-Port`. Hilfe: `Get-Help tools\update-server.ps1 -Detailed`.

### Von Hand am Server

Wenn die App nicht erreichbar ist, startet das denselben Ablauf (Sicherung, Tausch, Neustart, Rückfall):

```bash
sudo systemctl start buchhaltung-update
```
```bash
sudo cat /var/lib/buchhaltung-update/protokoll.txt
```

Die Datenbank-Änderungen spielt die App beim Start selbst ein. Das vorherige Programm liegt nach jedem Update in
`/opt/buchhaltung/vorher`.

## 13. Umzug vom Test-VPS

Auf dem Test-VPS lagen nur Testdaten. Am Mini-PC mit leerer Datenbank beginnen (Schritte 1 bis 11) und nichts vom VPS übernehmen.
Danach die Test-Installation am VPS entfernen, dort einzeln:

```bash
sudo systemctl disable --now buchhaltung
```
```bash
sudo systemctl disable --now buchhaltung-update.path
```
```bash
sudo rm /etc/systemd/system/buchhaltung.service /etc/systemd/system/buchhaltung-update.service /etc/systemd/system/buchhaltung-update.path
```
```bash
sudo systemctl daemon-reload
```
```bash
sudo mysql -e "DROP DATABASE buchhaltung_test; DROP USER 'buchhaltung_test'@'localhost';"
```
```bash
sudo rm -r /opt/buchhaltung /etc/buchhaltung /var/lib/buchhaltung /var/lib/buchhaltung-update
```
```bash
sudo userdel buchhaltung
```

In DoubleOut danach unter *Betrieb-Einstellungen* „Zugriff“ und „Erlaubte Adressen“ auf den neuen Weg umstellen (Abschnitt 10) und
einen **neuen** Schlüssel setzen, in DoubleOut und in der Buchhaltung.

## 14. Fehlersuche

| Zeichen | Ursache und Abhilfe |
|---|---|
| App läuft nicht, `systemctl status buchhaltung`: „inactive (dead)“, status=0/SUCCESS | Von außen gestoppt, meist mit MySQL beim automatischen Update: `journalctl -u buchhaltung -u mysql -u apt-daily-upgrade --since today --no-pager`. Dienst nachrüsten wie in Abschnitt 7 |
| `curl … 5900` gibt nichts oder `000` | Dienst läuft nicht: `journalctl -u buchhaltung -n 50 --no-pager` |
| Log: „Access denied for user“ | Passwort in `buchhaltung.env` passt nicht zu Schritt 4 |
| Anmeldeseite lädt, aber Knöpfe reagieren nicht | WebSocket wird nicht durchgereicht (bei nginx: Vorlage unverändert übernehmen) |
| „Kein Schlüssel für DoubleOut gespeichert“ nach Wiederherstellung | Schlüsselbund `.aspnet` fehlte; Schlüssel in den Einstellungen neu eingeben |
| Browser bietet kein „Installieren“ an | Nicht über HTTPS geöffnet (Adresse mit `https://…ts.net` verwenden) oder Seite einmal neu laden. Am iPhone nur in Safari |
| App zeigt „Keine Verbindung“, obwohl Netz da ist | Tailscale am Gerät verbinden; in der VM `tailscale serve status` und `systemctl status buchhaltung --no-pager` |
| Karte „Programm-Update“: „nicht eingerichtet“ | Einmal `tools\update-server.ps1 -Einrichten` (Abschnitt 12) |
| Update bleibt bei „Update läuft“ | `systemctl status buchhaltung-update.path` muss `active (waiting)` zeigen; Ablauf: `journalctl -u buchhaltung-update -n 50 --no-pager` |
| `update-server.ps1`: „… fehlt oder gehoert nicht …“ | Ordner `/opt/buchhaltung/bereit` fehlt: einmal mit `-Einrichten` starten |
| „Ausführen von Skripts ist auf diesem System deaktiviert“ | Skript wie oben mit `powershell -ExecutionPolicy Bypass -File …` starten |
| Sicherung meldet Fehler | `journalctl -u buchhaltung-sicherung -n 50 --no-pager`; meist ist der zweite Ort nicht eingehängt |
