<#
.SYNOPSIS
    Podium auf einen Linux-Server ausrollen: Oberfläche bauen (Vite, Single-File), framework-abhängiger Linux-Build (Runtime einmalig auf dem Server),
    Kit und Archiv hochladen, auf dem Server mit sudo einspielen (vorige Version bleibt als Rückweg, Datenbank-Sicherung
    vorher, Gesundheitsprüfung danach).
    Ziel wie bei allen Systemen: SERVER="admin@host" (bzw. Name aus .ssh\config) in deploy\server\konfiguration.lokal.env
    (nicht im Repository, Vorlage konfiguration.lokal.env.beispiel) – dann genügt .\deploy\server\deploy.ps1; -Server überschreibt es.
.EXAMPLE
    .\deploy\server\deploy.ps1            # bauen + hochladen + einspielen (fragt nach sudo-Passwort)
.EXAMPLE
    .\deploy\server\deploy.ps1 -NurKit    # nur das Kit nach /tmp/podium-kit hochladen (für schritte/einrichten.sh)
.EXAMPLE
    .\deploy\server\deploy.ps1 -NurBauen  # nur bauen (deploy\ausgabe\podium.tar.gz)
#>
param(
    # SSH-Ziel benutzer@host bzw. Name aus .ssh\config (Standard: SERVER aus konfiguration.lokal.env)
    [string] $Server = "",
    # privater SSH-Schlüssel (Standard: SSH_SCHLUESSEL aus konfiguration.lokal.env, Datei in %USERPROFILE%\.ssh)
    [string] $Schluessel = "",
    [switch] $NurKit,
    [switch] $NurBauen,
    # Paket mit eigener .NET-Runtime (self-contained, ~70 statt ~20 MB) – nur, falls die gemeinsame Runtime fehlt
    [switch] $MitRuntime
)

$ErrorActionPreference = "Stop"
$wurzel = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
$ausgabe = Join-Path $wurzel "deploy\ausgabe"

# Vorgaben des eigenen Servers (konfiguration.lokal.env, nicht im Repository) – gleiche Datei und Schlüssel wie im coreperfect-Kit
$lokal = @{}
$lokalPfad = Join-Path $PSScriptRoot "konfiguration.lokal.env"
if (Test-Path $lokalPfad) {
    [IO.File]::ReadAllLines($lokalPfad, [Text.Encoding]::UTF8) |
        ForEach-Object { if ($_ -match '^\s*([A-Z_]+)="([^"]*)"') { $lokal[$Matches[1]] = $Matches[2] } }
}
if (-not $Server) { $Server = $lokal["SERVER"] }
if (-not $Server -and -not $NurBauen) { throw "Ziel fehlt: SERVER=`"admin@host`" in deploy\server\konfiguration.lokal.env eintragen (nicht im Repository) oder -Server admin@host angeben." }
$Ziel = $Server
if (-not $Schluessel -and $lokal["SSH_SCHLUESSEL"]) { $Schluessel = Join-Path $env:USERPROFILE ".ssh\$($lokal["SSH_SCHLUESSEL"])" }
$sshArgs = @()
if ($Schluessel) {
    if (-not (Test-Path $Schluessel)) { throw "SSH-Schlüssel $Schluessel fehlt." }
    $sshArgs = @("-i", $Schluessel)
}

function Kit-Hochladen {
    Write-Host "» Kit nach ${Ziel}:/tmp/podium-kit" -ForegroundColor Cyan
    $kit = Join-Path $ausgabe "podium-kit.tar.gz"
    New-Item -ItemType Directory -Force $ausgabe | Out-Null
    tar -czf $kit --exclude=konfiguration.lokal.env -C (Join-Path $wurzel "deploy\server") .
    scp @sshArgs $kit "${Ziel}:/tmp/podium-kit.tar.gz"
    ssh @sshArgs $Ziel "rm -rf /tmp/podium-kit && mkdir -p /tmp/podium-kit && tar -xzf /tmp/podium-kit.tar.gz -C /tmp/podium-kit && rm /tmp/podium-kit.tar.gz && chmod +x /tmp/podium-kit/schritte/*.sh /tmp/podium-kit/sicherung.sh"
}

if ($NurKit) { Kit-Hochladen; return }

# Suno-Lieder sind nicht im Repository (kostenloser Tarif, keine Weiterverbreitung) – sie kommen nur aus der lokalen Kopie
$suno = @("the_final_fanfare.mp3", "podium_gehoert_euch_hsos.mp3", "podium_gehoert_euch_liebler.mp3")
$fehlend = $suno | Where-Object { -not (Test-Path (Join-Path $wurzel "web\public\music\$_")) }
if ($fehlend) {
    Write-Warning ("Suno-Lieder fehlen in web\public\music (nicht im Repository): {0}`nOhne sie bleibt die Siegerehrung auf dem Server ohne Sieger-Song." -f ($fehlend -join ", "))
    if ((Read-Host "Trotzdem ausrollen? (j/n)") -ne "j") { return }
}

Write-Host "» Oberfläche bauen (web → wwwroot)" -ForegroundColor Cyan
Push-Location (Join-Path $wurzel "web")
try {
    if (-not (Test-Path "node_modules")) { npm ci; if ($LASTEXITCODE -ne 0) { throw "npm ci fehlgeschlagen." } }
    npm run build
    if ($LASTEXITCODE -ne 0) { throw "Oberfläche: Build fehlgeschlagen." }
} finally { Pop-Location }

$eigeneRuntime = if ($MitRuntime) { "true" } else { "false" }
Write-Host ("» dotnet publish (linux-x64, {0})" -f $(if ($MitRuntime) { "mit eigener Runtime" } else { "framework-abhängig" })) -ForegroundColor Cyan
$build = Join-Path $ausgabe "podium"
if (Test-Path $build) { Remove-Item $build -Recurse -Force }
dotnet publish (Join-Path $wurzel "Podium.csproj") -c Release -r linux-x64 --self-contained $eigeneRuntime -o $build -p:DebugType=None
if ($LASTEXITCODE -ne 0) { throw "Build fehlgeschlagen." }
Remove-Item (Join-Path $build "appsettings.Development.json") -ErrorAction SilentlyContinue
Get-ChildItem $build -Filter "*.db*" | Remove-Item -Force   # lokale Entwicklungsdatenbank nie mitliefern
$archiv = Join-Path $ausgabe "podium.tar.gz"
tar -czf $archiv -C $ausgabe podium
Write-Host ("✓ gebaut: {0} ({1:N1} MB)" -f $archiv, ((Get-Item $archiv).Length / 1MB)) -ForegroundColor Green
if ($NurBauen) { return }

Kit-Hochladen
Write-Host "» Archiv hochladen" -ForegroundColor Cyan
scp @sshArgs $archiv "${Ziel}:/tmp/podium.tar.gz"
Write-Host "» einspielen (sudo fragt nach dem Passwort auf $Ziel)" -ForegroundColor Cyan
ssh @sshArgs -t $Ziel "sudo bash /tmp/podium-kit/schritte/ausrollen.sh /tmp/podium.tar.gz"
if ($LASTEXITCODE -ne 0) { throw "Einspielen fehlgeschlagen – Meldung oben (eine vorhandene Version läuft unverändert weiter)." }
$adresse = if ($lokal["HOST"]) { "https://$($lokal["HOST"])/podium/" } else { "/podium/ auf $Ziel" }
Write-Host "✓ ausgerollt: $adresse" -ForegroundColor Green
