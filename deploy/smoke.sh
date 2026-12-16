#!/usr/bin/env bash
# Starts the platform and a game host from the image the way Railway runs them, and lets simulated players play a match.
#   docker build -f deploy/Dockerfile -t gielinor . && deploy/smoke.sh gielinor
set -euo pipefail
image=${1:?the image}
export KEY; KEY=$(head -c 32 /dev/urandom | od -An -tx1 | tr -d ' \n')
export Platform__HostKey=$KEY Host__Key=$KEY
stop() { docker logs smoke-platform 2>&1 | tail -20 || true; docker logs smoke-host 2>&1 | tail -20 || true; docker rm -f smoke-platform smoke-host >/dev/null 2>&1 || true; docker network rm smoke >/dev/null 2>&1 || true; }
trap stop EXIT
docker network create smoke >/dev/null
docker run -d --name smoke-platform --network smoke -p 127.0.0.1:5310:5100 -p 127.0.0.1:5311:5101 \
  -e Platform__HostKey -e Platform__InternalBind=0.0.0.0 -e Platform__QueueWaitMs=2000 "$image" >/dev/null
docker run -d --name smoke-host --network smoke -p 127.0.0.1:5320:5200 \
  -e Host__Key -e Host__PlatformUrl=http://smoke-platform:5101 -e Host__PublicUrl='ws://127.0.0.1:5320/m/{match}/ws' \
  "$image" dotnet match-server/Pantheon.Server.dll --host >/dev/null
for _ in $(seq 30); do
  if curl -fs http://127.0.0.1:5310/healthz >/dev/null && curl -fs http://127.0.0.1:5320/healthz >/dev/null; then break; fi
  sleep 1
done
curl -fs http://127.0.0.1:5310/v1/info; echo
dotnet run -c Release --project server/Pantheon.LoadTest -- --matches 2 --seconds 60 --platform http://127.0.0.1:5310 --metrics http://127.0.0.1:5311
# Told to stop, a host without matches goes at once and cleanly.
docker stop -t 30 smoke-platform >/dev/null
