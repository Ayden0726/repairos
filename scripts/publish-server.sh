#!/usr/bin/env bash
# Pack a portable Workshop OS v2 server distribution (Node API + Docker compose).
# Usage: bash scripts/publish-server.sh [version] [codename]
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
VERSION_JSON="$ROOT/VERSION.json"
VERSION="${1:-}"
CODENAME="${2:-}"
if [[ -z "$VERSION" || -z "$CODENAME" ]]; then
  if [[ -f "$VERSION_JSON" ]]; then
    VERSION="${VERSION:-$(node -pe "JSON.parse(require('fs').readFileSync('$VERSION_JSON','utf8')).version")}"
    CODENAME="${CODENAME:-$(node -pe "JSON.parse(require('fs').readFileSync('$VERSION_JSON','utf8')).codename")}"
  fi
fi
VERSION="${VERSION:-2.0.1}"
CODENAME="${CODENAME:-Fresh Bench}"
SAFE_NAME="$(echo "$CODENAME" | tr '[:upper:]' '[:lower:]' | sed -E 's/[^a-z0-9]+/-/g; s/^-|-$//g')"
OUT="$ROOT/packaging/dist"
STAGING="$OUT/staging"
BUNDLE_NAME="WorkshopOS-Server-v${VERSION}-${SAFE_NAME}"
BUNDLE="$STAGING/$BUNDLE_NAME"

mkdir -p "$OUT"
rm -rf "$STAGING"
mkdir -p "$BUNDLE"

rsync -a --exclude node_modules --exclude '**/bin' --exclude '**/obj' --exclude '.git' \
  --exclude packaging/out --exclude packaging/dist --exclude data --exclude desktop/dist \
  --exclude desktop/release --exclude desktop/dist-electron \
  "$ROOT/server" "$ROOT/packages" "$ROOT/scripts" "$ROOT/docs" \
  "$ROOT/package.json" "$ROOT/package-lock.json" "$ROOT/docker-compose.yml" "$ROOT/Dockerfile" \
  "$ROOT/.dockerignore" "$ROOT/.env.example" "$ROOT/VERSION.json" "$ROOT/README.md" \
  "$ROOT/CHANGELOG.md" "$BUNDLE/" 2>/dev/null || {
  mkdir -p "$BUNDLE"
  cp -a "$ROOT/server" "$ROOT/packages" "$ROOT/scripts" "$BUNDLE/"
  cp "$ROOT/package.json" "$ROOT/package-lock.json" "$ROOT/docker-compose.yml" "$ROOT/Dockerfile" \
    "$ROOT/.dockerignore" "$ROOT/.env.example" "$ROOT/VERSION.json" "$ROOT/README.md" "$BUNDLE/"
  [[ -f "$ROOT/CHANGELOG.md" ]] && cp "$ROOT/CHANGELOG.md" "$BUNDLE/"
  [[ -d "$ROOT/docs" ]] && cp -a "$ROOT/docs" "$BUNDLE/"
}

cat > "$BUNDLE/README-SERVER.txt" <<EOF
Workshop OS Server v${VERSION} — ${CODENAME}

Option A — single Windows/Linux PC (embedded PGlite, no Docker):
  1. Install Node.js 22 LTS
  2. npm install
  3. npm run dev
  API: http://127.0.0.1:4781

Windows helper:
  powershell -ExecutionPolicy Bypass -File .\\scripts\\start-server-windows.ps1

Option B — Docker (Postgres + API):
  1. cp .env.example .env   # set POSTGRES_PASSWORD
  2. docker compose up -d --build
  3. curl http://127.0.0.1:4781/health

Then install WorkshopOS-Setup-${VERSION}.exe on counter/bench PCs and connect.
EOF

cp "$BUNDLE/README-SERVER.txt" "$OUT/RELEASE-SERVER-v${VERSION}-${SAFE_NAME}.txt"
( cd "$STAGING" && tar -czf "$OUT/${BUNDLE_NAME}.tar.gz" "$BUNDLE_NAME" )
rm -rf "$STAGING"
echo "Server bundle: $OUT/${BUNDLE_NAME}.tar.gz"
echo "Notes: $OUT/RELEASE-SERVER-v${VERSION}-${SAFE_NAME}.txt"
