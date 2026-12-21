#!/usr/bin/env bash
# Werkt de NuGet-lockbestanden bij na een nieuw of ander pakket: per project (packages.lock.json) en voor de Windows-app
# (packages.win-x64.lock.json). Kijk daarna in git diff of alleen veranderd is wat je verwachtte, en commit ze mee.
set -euo pipefail
cd "$(dirname "$0")/.."
dotnet restore Boekerhouden.slnx --force-evaluate
dotnet restore src/Boekerhouden.Administratie.Windows --force-evaluate -p:RuntimeIdentifier=win-x64 -p:SelfContained=true -p:PublishReadyToRun=true
# De gewone herstelling terug, zodat bouwen zonder platform daarna meteen werkt.
dotnet restore Boekerhouden.slnx --locked-mode
