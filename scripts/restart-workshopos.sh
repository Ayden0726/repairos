#!/usr/bin/env bash
# Restart Workshop OS API + Postgres (safe ops restart).
#
#   ./scripts/restart-workshopos.sh
#   ./scripts/restart-workshopos.sh --update   # git pull + rebuild then up
#
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
ENV_FILE="$ROOT/.env"
DO_UPDATE=0
API_PORT="${API_PORT:-4781}"

compose_cmd() {
  if [[ -f "$ENV_FILE" ]]; then
    docker compose --env-file "$ENV_FILE" "$@"
  else
    docker compose "$@"
  fi
}

while [[ $# -gt 0 ]]; do
  case "$1" in
    --update|-u) DO_UPDATE=1; shift ;;
    -h|--help)
      echo "Usage: $0 [--update|-u]"
      echo "  (default)  restart api (+ db stays up)"
      echo "  --update   git pull + docker compose up -d --build"
      exit 0
      ;;
    *) echo "[ERROR] Unknown option: $1"; exit 1 ;;
  esac
done

echo ""
echo "============================================================"
echo "  Workshop OS restart"
echo "============================================================"
echo ""

command -v docker >/dev/null 2>&1 || { echo "[ERROR] Docker is required."; exit 1; }
docker compose version >/dev/null 2>&1 || { echo "[ERROR] Docker Compose v2 is required."; exit 1; }
[[ -f "$ROOT/docker-compose.yml" ]] || { echo "[ERROR] docker-compose.yml not found in $ROOT"; exit 1; }

if [[ -f "$ENV_FILE" ]] && grep -q '^PORT=' "$ENV_FILE" 2>/dev/null; then
  API_PORT="$(grep '^PORT=' "$ENV_FILE" | head -1 | cut -d= -f2-)"
  API_PORT="${API_PORT:-4781}"
fi

cd "$ROOT"

if [[ "$DO_UPDATE" -eq 1 ]]; then
  echo "==> [1/3] Updating from git and rebuilding containers"
  if [[ -d .git ]]; then
    if ! git pull --ff-only origin main 2>/dev/null && ! git pull --ff-only; then
      echo "    WARN: git pull --ff-only failed — continuing with current tree"
    else
      echo "    OK: git up to date"
    fi
  else
    echo "    WARN: not a git checkout — skipping pull"
  fi
  compose_cmd pull || true
  export DOCKER_BUILDKIT=1
  export COMPOSE_DOCKER_CLI_BUILD=1
  compose_cmd up -d --build
else
  echo "==> [1/3] Restarting api"
  compose_cmd restart api
fi

echo "==> [2/3] Waiting for health on port ${API_PORT}"
sleep 2
ok=0
for i in $(seq 1 30); do
  if command -v curl >/dev/null 2>&1; then
    if BODY="$(curl -fsS "http://127.0.0.1:${API_PORT}/health" 2>/dev/null)"; then
      echo "    OK: $BODY"
      ok=1
      break
    fi
  fi
  sleep 2
done

if [[ "$ok" != "1" ]]; then
  echo "    WARN: health check did not succeed yet."
  echo "      curl -v http://127.0.0.1:${API_PORT}/health"
  echo "      cd $ROOT && docker compose logs api"
fi

echo "==> [3/3] Done"
echo ""
echo "  Health:   http://127.0.0.1:${API_PORT}/health"
echo "  Board:    http://127.0.0.1:${API_PORT}/board"
echo "  Releases: https://github.com/Ayden0726/repairos/releases"
echo ""
