#!/bin/bash
# Start (of herstart) de voorbeeldhost van de app voor ondernemers op http://localhost:5100, met verzonnen gegevens en
# een vaste klok (19-12-2026 10:24). Eerst bouwen: dotnet build src/Boekerhouden.App.Voorbeeld. Het ontwerpbord met alle
# schermen in telefoonkaders: http://localhost:5100/ontwerp.html
set -e
cd "$(dirname "$0")/../.."
for p in $(pgrep -af "net10.0/Boekerhouden.App.Voorbeeld" | grep -v "Tests" | cut -d" " -f1 || true); do kill "$p" 2>/dev/null || true; done
for p in $(pgrep -af "run --project src/Boekerhouden.App.Voorbeeld" | cut -d" " -f1 || true); do kill "$p" 2>/dev/null || true; done
sleep 1
nohup dotnet run --project src/Boekerhouden.App.Voorbeeld --no-build > /tmp/app-voorbeeld.log 2>&1 &
for i in $(seq 1 40); do sleep 1; curl -s -o /dev/null http://localhost:5100/welkom && break; done
echo "klaar: http://localhost:5100/ontwerp.html (log in /tmp/app-voorbeeld.log)"
