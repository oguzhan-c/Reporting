#!/usr/bin/env bash
# PostgreSQL testleri: geçici bir PostgreSQL kapsayıcısı açar, CanFx.Reporting.Postgres.Tests'i çalıştırır, kapsayıcıyı siler.
#
#   build/test-postgres.sh
#
# Docker gerekir. Kendi sunucunla çalıştırmak için: CAN_TEST_POSTGRES="Host=...;Username=...;Password=..." dotnet test ...
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
NAME="canfx-reporting-test-pg"
PORT="${PORT:-54329}"
IMAGE="${IMAGE:-postgres:17-alpine}"

if ! docker info >/dev/null 2>&1; then
  echo "Docker çalışmıyor: Docker Desktop'ı aç ve tekrar dene." >&2
  exit 1
fi

docker rm -f "$NAME" >/dev/null 2>&1 || true
trap 'docker rm -f "$NAME" >/dev/null 2>&1 || true' EXIT

echo "==> PostgreSQL ($IMAGE, port $PORT)"
docker run -d --name "$NAME" -e POSTGRES_PASSWORD=canfx-test -p "127.0.0.1:$PORT:5432" "$IMAGE" >/dev/null

for _ in $(seq 1 60); do
  if docker exec "$NAME" pg_isready -U postgres >/dev/null 2>&1; then ready=1; break; fi
  sleep 1
done
if [[ "${ready:-0}" != 1 ]]; then
  echo "PostgreSQL açılmadı." >&2
  docker logs "$NAME" | tail -20 >&2
  exit 1
fi
sleep 1   # ilk açılışta sunucu bir kez yeniden başlar

echo "==> Testler"
CAN_TEST_POSTGRES="Host=127.0.0.1;Port=$PORT;Username=postgres;Password=canfx-test" \
  dotnet test --project "$ROOT/tests/CanFx.Reporting.Postgres.Tests" -c Release
