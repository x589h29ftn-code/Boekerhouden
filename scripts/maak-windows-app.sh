#!/usr/bin/env bash
# Maakt de Windows-app van het administratiepakket: één map (gezipt) met een eigen venster, zonder webserver en zonder
# databaseserver, en zonder .NET-installatie nodig. Draait op Linux (ook in CI) en op Windows met Git Bash.
#   scripts/maak-windows-app.sh [uitvoermap]
set -euo pipefail

cd "$(dirname "$0")/.."
UIT="${1:-publiceer}"
APP="$UIT/Sifer"
ZIP="$UIT/Sifer-win-x64.zip"

rm -rf "$APP" "$ZIP"
mkdir -p "$UIT"

# ReadyToRun: de eigen code en de pakketten (EF Core, PdfPig, ...) komen al vertaald naar machinecode mee, zodat het
# starten en het eerste openen van elke pagina niet op de JIT wachten. De zip wordt er wat groter van. De vertaler
# (crossgen2, MIT) haalt dotnet bij het publiceren zelf op; hij gaat niet mee in de app.
echo "Windows-app publiceren (win-x64, zelfstandig, ReadyToRun)…"
# Locked mode: elk pakket moet kloppen met packages.win-x64.lock.json (bijwerken: scripts/lockbestanden.sh).
dotnet publish src/Boekerhouden.Administratie.Windows -c Release -r win-x64 --self-contained true -o "$APP" -p:DebugType=none -p:PublishReadyToRun=true -p:RestoreLockedMode=true

# Wat van de webapp meekomt maar hier niet gebruikt wordt.
rm -f "$APP/Boekerhouden.Administratie.exe" "$APP/Boekerhouden.Administratie.runtimeconfig.json" "$APP"/appsettings*.json "$APP/web.config"
test -f "$APP/Sifer.exe"
# Het aparte leesproces: zonder opent de app geen enkel document.
test -f "$APP/Sifer.Lezer.exe" && test -f "$APP/Sifer.Lezer.runtimeconfig.json"
cp scripts/windows/LEESMIJ.txt "$APP/"

echo "Zip maken…"
(cd "$UIT" && zip -qr "$(basename "$ZIP")" "$(basename "$APP")")
echo "Klaar: $ZIP ($(du -h "$ZIP" | cut -f1))"
