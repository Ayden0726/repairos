#!/usr/bin/env bash
# Push Workshop OS v2 from this clone to GitHub (Ayden0726/repairos).
#
#   ./scripts/sync-to-github.sh
#   ./scripts/sync-to-github.sh --tag v2.0.2
#   ./scripts/sync-to-github.sh --force-main   # replace GitHub main with this tree (v2 rewrite)
#   ./scripts/sync-to-github.sh --dry-run
#
# Requires GitHub auth on YOUR machine (gh auth login, credential manager, or PAT).
# This Cloud Agent Origin remote is separate — run this script locally after pull/clone.
#
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"

REMOTE_URL="${GITHUB_REPO_URL:-https://github.com/Ayden0726/repairos.git}"
BRANCH="${GITHUB_BRANCH:-main}"
TAG="${GITHUB_TAG:-}"
MESSAGE="${GITHUB_COMMIT_MSG:-}"
FORCE_MAIN=0
SKIP_TAG=0
DRY_RUN=0

while [[ $# -gt 0 ]]; do
  case "$1" in
    --remote) REMOTE_URL="$2"; shift 2 ;;
    --branch) BRANCH="$2"; shift 2 ;;
    --tag) TAG="$2"; shift 2 ;;
    --message) MESSAGE="$2"; shift 2 ;;
    --force-main) FORCE_MAIN=1; shift ;;
    --skip-tag) SKIP_TAG=1; shift ;;
    --dry-run) DRY_RUN=1; shift ;;
    -h|--help)
      sed -n '2,14p' "$0"
      exit 0
      ;;
    *) echo "[ERROR] Unknown option: $1"; exit 1 ;;
  esac
done

if [[ -z "$TAG" && -f VERSION.json ]]; then
  TAG="v$(node -pe "JSON.parse(require('fs').readFileSync('VERSION.json','utf8')).version" 2>/dev/null || true)"
fi
if [[ -z "$MESSAGE" && -f VERSION.json ]]; then
  VER="$(node -pe "JSON.parse(require('fs').readFileSync('VERSION.json','utf8')).version")"
  CODE="$(node -pe "JSON.parse(require('fs').readFileSync('VERSION.json','utf8')).codename")"
  MESSAGE="Workshop OS ${VER} — ${CODE}: functional v2 client/server for TechBench NQ"
fi

echo ""
echo "============================================================"
echo "  Workshop OS v2 → GitHub"
echo "============================================================"
echo "  Root:   $ROOT"
echo "  Remote: $REMOTE_URL"
echo "  Branch: $BRANCH"
echo "  Tag:    ${TAG:-none}"
echo ""

[[ -d .git ]] || { echo "[ERROR] Not a git repo."; exit 1; }

if ! git remote get-url github >/dev/null 2>&1; then
  git remote add github "$REMOTE_URL"
else
  git remote set-url github "$REMOTE_URL"
fi

git add -A
if git diff --cached --quiet && git diff --quiet; then
  echo "  Working tree clean."
else
  git status --short
  if [[ "$DRY_RUN" -eq 1 ]]; then
    echo "  DryRun: skipping commit/push"
    exit 0
  fi
  git commit -m "$MESSAGE"
fi

[[ "$DRY_RUN" -eq 1 ]] && exit 0

echo "  Pushing to github/$BRANCH..."
if [[ "$FORCE_MAIN" -eq 1 ]]; then
  echo "  WARNING: --force-main will replace remote $BRANCH history with this tree."
  git push -u github "HEAD:$BRANCH" --force
else
  if ! git push -u github "HEAD:$BRANCH"; then
    echo ""
    echo "  Push rejected (histories differ — expected when replacing Repair OS 1.2.x with Workshop OS v2)."
    echo "  Re-run with --force-main once you are sure:"
    echo "    ./scripts/sync-to-github.sh --force-main --tag ${TAG:-v2.0.2}"
    exit 1
  fi
fi

if [[ "$SKIP_TAG" -eq 0 && -n "$TAG" ]]; then
  echo "  Tagging $TAG..."
  git tag -f "$TAG"
  git push -f github "$TAG"
  echo "  Release workflow: https://github.com/Ayden0726/repairos/actions"
fi

echo ""
echo "  Done."
echo "  Repo:     https://github.com/Ayden0726/repairos"
echo "  Releases: https://github.com/Ayden0726/repairos/releases"
echo "  Install:  curl -fsSL https://raw.githubusercontent.com/Ayden0726/repairos/main/scripts/get-workshopos.sh | bash"
echo ""
