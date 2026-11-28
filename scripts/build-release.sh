#!/usr/bin/env bash
# Pack server-side release artifacts on Linux/macOS (client must be built on Windows).
#
#   bash scripts/build-release.sh
#   bash scripts/build-release.sh 2.0.2 "Shop Ready"
#
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"

VERSION="${1:-}"
CODENAME="${2:-}"
if [[ -z "$VERSION" || -z "$CODENAME" ]]; then
  if [[ -f VERSION.json ]]; then
    VERSION="${VERSION:-$(node -pe "JSON.parse(require('fs').readFileSync('VERSION.json','utf8')).version")}"
    CODENAME="${CODENAME:-$(node -pe "JSON.parse(require('fs').readFileSync('VERSION.json','utf8')).codename")}"
  fi
fi
VERSION="${VERSION:-2.0.2}"
CODENAME="${CODENAME:-Shop Ready}"

echo ""
echo "============================================================"
echo "  Workshop OS ${VERSION} — ${CODENAME}  (server pack)"
echo "============================================================"
echo ""

bash scripts/publish-server.sh "$VERSION" "$CODENAME"

echo ""
echo "Server artifacts are in packaging/dist/"
echo "Build the Windows client on a Windows PC:"
echo "  powershell -ExecutionPolicy Bypass -File .\\scripts\\build-release.ps1"
echo ""
echo "Tag + push for GitHub Releases:"
echo "  git tag v${VERSION} && git push origin main && git push origin v${VERSION}"
echo ""
