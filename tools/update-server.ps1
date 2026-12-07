<#
.SYNOPSIS
  Baut die Buchhaltung und lädt die neue Version auf den Server (Ordner „bereit“). Das Update selbst startest du dann in der
  App unter Einstellungen > Programm-Update (wie bei DoubleOut).

.DESCRIPTION
  Läuft am Windows-PC im Repository (Anleitung: docs/einrichtung-mini-pc.md, Abschnitt 12):

    1. git pull
    2. Ordner "publish" leeren und neu veröffentlichen: dotnet publish src/Buchhaltung.Web -c Release -o publish
    3. als ein Archiv per scp nach /tmp am Server, dort nach /opt/buchhaltung/bereit auspacken (ohne sudo)

  Danach in der App: Einstellungen > Programm-Update > „Update durchführen“. Die App sichert zuerst (Datenbank, Belege,
  Schlüsselbund), tauscht dann das Programm und startet neu; startet die neue Version nicht, kommt die vorherige zurück.

  Bei jedem Fehler bricht das Skript ab. Ohne SSH-Schlüssel fragt Windows einmal je Verbindung nach dem Server-Passwort
  (scp und ssh, also zweimal), sudo bei -Einrichten bzw. -Jetzt zusätzlich nach dem sudo-Passwort.

.PARAMETER Server
  Adresse der VM: IP (z. B. 192.168.1.50) oder Tailscale-Name. Vorgabe: Umgebungsvariable BUCHHALTUNG_SERVER
  (einmal festlegen mit: setx BUCHHALTUNG_SERVER 192.168.1.50).

.PARAMETER Benutzer
  Linux-Benutzer am Server. Vorgabe: Umgebungsvariable BUCHHALTUNG_BENUTZER, sonst der Windows-Benutzername.

.PARAMETER Port
  SSH-Port. Vorgabe 22.

.PARAMETER Einrichten
  Einmalig: richtet am Server das Update aus der App ein (tools/update/update-einrichten.sh mit sudo) und lädt dann wie
  gewohnt hoch. Darf beliebig oft laufen, z. B. wenn sich die Dateien in tools/update/ geändert haben.

.PARAMETER Jetzt
  Nach dem Hochladen gleich aktualisieren, ohne die App (sudo systemctl start buchhaltung-update) und das Protokoll zeigen.
  Nötig beim ersten Mal, solange die installierte Version die Karte „Programm-Update“ noch nicht hat.

.PARAMETER OhnePull
  Kein "git pull" (z. B. um einen lokalen Zweig zu testen).

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File tools\update-server.ps1

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File tools\update-server.ps1 -Server 192.168.1.50 -Benutzer geri -Einrichten -Jetzt
#>
[CmdletBinding()]
param(
    [string] $Server = $env:BUCHHALTUNG_SERVER,
    [string] $Benutzer = $(if ($env:BUCHHALTUNG_BENUTZER) { $env:BUCHHALTUNG_BENUTZER } else { $env:USERNAME.ToLowerInvariant() }),
    [int] $Port = 22,
    [switch] $Einrichten,
    [switch] $Jetzt,
    [switch] $OhnePull
)

$ErrorActionPreference = 'Stop'

if (-not $Server) {
    throw 'Server fehlt: -Server 192.168.1.50 angeben oder einmal "setx BUCHHALTUNG_SERVER 192.168.1.50" (neues Fenster öffnen).'
}

# Ordner und Dateien
$repo = Split-Path -Parent $PSScriptRoot             # tools\.. = Repository
$publish = Join-Path $repo 'publish'                 # immer "publish"
$archiv = Join-Path $env:TEMP 'buchhaltung-neu.tar.gz'
$werkzeugOrdner = Join-Path $env:TEMP 'buchhaltung-werkzeuge'
$werkzeugArchiv = Join-Path $env:TEMP 'buchhaltung-werkzeuge.tar.gz'
$ziel = "$Benutzer@$Server"
$bereit = '/opt/buchhaltung/bereit'

function Schritt([string] $text) {
    Write-Host ''
    Write-Host "==> $text" -ForegroundColor Cyan
}

# Führt ein externes Programm aus und bricht ab, wenn es mit Fehler endet.
function Ausfuehren([string] $programm, [string[]] $argumente) {
    & $programm @argumente
    if ($LASTEXITCODE -ne 0) {
        throw "Abgebrochen: '$programm' endete mit Fehlercode $LASTEXITCODE."
    }
}

# Benötigte Programme prüfen (ssh, scp und tar sind ab Windows 10 dabei)
foreach ($p in 'git', 'dotnet', 'ssh', 'scp', 'tar') {
    if (-not (Get-Command $p -ErrorAction SilentlyContinue)) {
        throw "Programm '$p' nicht gefunden. Bitte installieren bzw. in den PATH aufnehmen."
    }
}

Set-Location $repo

if (-not $OhnePull) {
    Schritt 'git pull'
    Ausfuehren 'git' @('pull')
}

Schritt "Ordner '$publish' leeren"
if (Test-Path $publish) { Remove-Item -Recurse -Force $publish }

Schritt 'dotnet publish (Release)'
Ausfuehren 'dotnet' @('publish', 'src/Buchhaltung.Web', '-c', 'Release', '-o', $publish)
if (-not (Test-Path (Join-Path $publish 'Buchhaltung.Web.dll'))) { throw 'publish enthält keine Buchhaltung.Web.dll.' }
Write-Host ('Version: ' + (Get-Content (Join-Path $publish 'buchhaltung-version.txt') -TotalCount 1))

Schritt 'Paket packen'
if (Test-Path $archiv) { Remove-Item -Force $archiv }
Ausfuehren 'tar' @('-czf', $archiv, '-C', $publish, '.')
'{0:N1} MB' -f ((Get-Item $archiv).Length / 1MB) | Write-Host

if ($Einrichten) {
    Schritt 'Einrichten am Server: Dateien aus tools/update und tools/sicherung hochladen'
    if (Test-Path $werkzeugOrdner) { Remove-Item -Recurse -Force $werkzeugOrdner }
    New-Item -ItemType Directory $werkzeugOrdner | Out-Null
    $dateien = @(Get-ChildItem (Join-Path $repo 'tools\update') -File) + @(Get-Item (Join-Path $repo 'tools\sicherung\buchhaltung-sicherung.sh'))
    foreach ($d in $dateien) {
        # Linux braucht LF-Zeilenenden; git kann unter Windows CRLF ausgecheckt haben.
        $text = [IO.File]::ReadAllText($d.FullName) -replace "`r`n", "`n"
        [IO.File]::WriteAllText((Join-Path $werkzeugOrdner $d.Name), $text, (New-Object Text.UTF8Encoding $false))
    }
    if (Test-Path $werkzeugArchiv) { Remove-Item -Force $werkzeugArchiv }
    Ausfuehren 'tar' @('-czf', $werkzeugArchiv, '-C', $werkzeugOrdner, '.')
}

Schritt "Hochladen nach ${ziel}:/tmp"
$hoch = @('-P', "$Port", $archiv)
if ($Einrichten) { $hoch += $werkzeugArchiv }
Ausfuehren 'scp' ($hoch + "${ziel}:/tmp/")

# Befehle am Server (eine Verbindung). Keine doppelten Anführungszeichen, damit Windows sie unverändert weitergibt.
$befehle = @()
if ($Einrichten) {
    $befehle += 'rm -rf /tmp/buchhaltung-werkzeuge && mkdir -p /tmp/buchhaltung-werkzeuge'
    $befehle += 'tar -xzf /tmp/buchhaltung-werkzeuge.tar.gz -C /tmp/buchhaltung-werkzeuge'
    $befehle += "sudo bash /tmp/buchhaltung-werkzeuge/update-einrichten.sh $Benutzer"
    $befehle += 'rm -rf /tmp/buchhaltung-werkzeuge /tmp/buchhaltung-werkzeuge.tar.gz'
}
$befehle += "test -w $bereit || { echo 'FEHLER: $bereit fehlt oder gehoert nicht $Benutzer. Einmal mit -Einrichten starten.' >&2; exit 2; }"
$befehle += "find $bereit -mindepth 1 -delete"
$befehle += "tar -xzf /tmp/buchhaltung-neu.tar.gz -C $bereit"
$befehle += 'rm -f /tmp/buchhaltung-neu.tar.gz'
$befehle += "echo Bereit am Server: `$(cat $bereit/buchhaltung-version.txt)"
if ($Jetzt) {
    $befehle += "{ echo Update startet, sudo-Passwort:; sudo systemctl start buchhaltung-update; rc=`$?; sudo tail -n 40 /var/lib/buchhaltung-update/protokoll.txt; exit `$rc; }"
}
$befehl = $befehle -join ' && '

if ($Einrichten -or $Jetzt) {
    Schritt 'Am Server (sudo fragt nach dem Passwort)'
    Ausfuehren 'ssh' @('-t', '-p', "$Port", $ziel, $befehl)
} else {
    Schritt "Am Server nach $bereit auspacken"
    Ausfuehren 'ssh' @('-p', "$Port", $ziel, $befehl)
}

Remove-Item -Force $archiv, $werkzeugArchiv -ErrorAction SilentlyContinue
Remove-Item -Recurse -Force $werkzeugOrdner -ErrorAction SilentlyContinue
Write-Host ''
if ($Jetzt) {
    Write-Host 'Update fertig.' -ForegroundColor Green
} else {
    Write-Host 'Hochgeladen. Jetzt in der App: Einstellungen > Programm-Update > "Update durchführen".' -ForegroundColor Green
}
