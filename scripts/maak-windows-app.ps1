# Maakt de Windows-app van het administratiepakket op een Windows-pc (met de .NET 10 SDK):
#   .\scripts\maak-windows-app.ps1                  (of -Uit publiceer)
# Resultaat: publiceer\Sifer-win-x64.zip en de map "Sifer".
param([string]$Uit = "publiceer")
$ErrorActionPreference = "Stop"
Set-Location (Join-Path $PSScriptRoot "..")

$app = Join-Path $Uit "Sifer"
$zip = Join-Path $Uit "Sifer-win-x64.zip"
if (Test-Path $app) { Remove-Item $app -Recurse -Force }
if (Test-Path $zip) { Remove-Item $zip -Force }
New-Item -ItemType Directory -Force $Uit | Out-Null

# ReadyToRun: de eigen code en de pakketten (EF Core, PdfPig, ...) komen al vertaald naar machinecode mee, zodat het
# starten en het eerste openen van elke pagina niet op de JIT wachten. De zip wordt er wat groter van. De vertaler
# (crossgen2, MIT) haalt dotnet bij het publiceren zelf op; hij gaat niet mee in de app.
Write-Host "Windows-app publiceren (win-x64, zelfstandig, ReadyToRun)..."
# Locked mode: elk pakket moet kloppen met packages.win-x64.lock.json (bijwerken: scripts/lockbestanden.sh).
dotnet publish src/Boekerhouden.Administratie.Windows -c Release -r win-x64 --self-contained true -o $app -p:DebugType=none -p:PublishReadyToRun=true -p:RestoreLockedMode=true
if ($LASTEXITCODE -ne 0) { throw "dotnet publish mislukt" }

# Wat van de webapp meekomt maar hier niet gebruikt wordt.
foreach ($bestand in "Boekerhouden.Administratie.exe", "Boekerhouden.Administratie.runtimeconfig.json", "appsettings.json", "appsettings.Development.json", "web.config") {
    $pad = Join-Path $app $bestand
    if (Test-Path $pad) { Remove-Item $pad }
}
# Het aparte leesproces: zonder opent de app geen enkel document.
foreach ($bestand in "Sifer.exe", "Sifer.Lezer.exe", "Sifer.Lezer.runtimeconfig.json") {
    if (-not (Test-Path (Join-Path $app $bestand))) { throw "$bestand ontbreekt" }
}
Copy-Item scripts\windows\LEESMIJ.txt $app

Write-Host "Zip maken..."
Compress-Archive -Path $app -DestinationPath $zip
Write-Host "Klaar: $zip"
