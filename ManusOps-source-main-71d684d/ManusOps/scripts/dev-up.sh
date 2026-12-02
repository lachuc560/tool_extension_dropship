#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"

if [[ ! -f .env ]]; then
  echo "Missing .env. Copy .env.example to .env first."
  exit 1
fi

export PATH="/opt/homebrew/opt/postgresql@16/bin:/opt/homebrew/opt/dotnet/bin:$PATH"
export DOTNET_ROOT="/opt/homebrew/opt/dotnet/libexec"

start_postgres() {
  if command -v pg_isready >/dev/null 2>&1 && pg_isready -h localhost -p "${POSTGRES_PORT:-5432}" >/dev/null 2>&1; then
    echo "PostgreSQL is already running."
    return
  fi
  if command -v brew >/dev/null 2>&1; then
    brew services start postgresql@16
  fi
}

start_redis() {
  if command -v redis-cli >/dev/null 2>&1 && redis-cli ping >/dev/null 2>&1; then
    echo "Redis is already running."
    return
  fi
  if command -v brew >/dev/null 2>&1; then
    brew services start redis
  fi
}

if command -v docker >/dev/null 2>&1 && docker info >/dev/null 2>&1; then
  docker compose up -d
else
  echo "Docker is not available. Starting local PostgreSQL and Redis via Homebrew."
  start_postgres
  start_redis
fi

set -a
source "$ROOT/.env"
set +a

createuser -h localhost -s "$POSTGRES_USER" 2>/dev/null || true
psql -h localhost -d postgres -c "ALTER USER ${POSTGRES_USER} WITH PASSWORD '${POSTGRES_PASSWORD}';" >/dev/null 2>&1 || true
createdb -h localhost -O "$POSTGRES_USER" "$POSTGRES_DB" 2>/dev/null || true

echo "Infrastructure is ready."
