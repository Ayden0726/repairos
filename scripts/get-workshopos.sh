#!/usr/bin/env bash
# Workshop OS — one-command Linux server install / update
#
#   curl -fsSL https://raw.githubusercontent.com/Ayden0726/repairos/main/scripts/get-workshopos.sh | bash
#
# Installs Git + Docker (Compose v2) on common Linux distros when missing,
# clones this repo, writes .env secrets, and starts Postgres + API.
# Database volumes are always preserved (never docker compose down -v).
#
# Options:
#   bash get-workshopos.sh --dir /opt/workshopos --port 4781
#   bash get-workshopos.sh --update
#   bash get-workshopos.sh --update --version 3.1.1
#   bash get-workshopos.sh --skip-deps
#
# Windows client is NOT built here. Download WorkshopOS-Setup-x.y.z.exe from GitHub Releases
# (or build on a Windows PC with scripts/build-release.ps1).
#
set -euo pipefail

trap 'echo ""; echo "[ERROR] Workshop OS setup failed at line $LINENO (exit $?)."; echo "        Help: https://github.com/Ayden0726/repairos/blob/main/docs/INSTALL.md"; echo ""' ERR

REPO_URL="${WORKSHOPOS_REPO:-https://github.com/Ayden0726/repairos.git}"
INSTALL_DIR="${WORKSHOPOS_HOME:-$HOME/workshopos}"
API_PORT="${API_PORT:-4781}"
DISCOVERY_PORT="${DISCOVERY_PORT:-4782}"
BRANCH="${WORKSHOPOS_BRANCH:-main}"
SKIP_DEPS=0
DO_UPDATE=0
TARGET_VERSION=""
EXPECTED_VERSION=""
EXPECTED_CODENAME=""
EXPECTED_API_COMPAT=""
PRODUCT_NAME="Workshop OS"
GIT_COMMIT=""
CURRENT_VERSION="(unknown)"
CURRENT_CODENAME=""
CURRENT_COMMIT=""

while [[ $# -gt 0 ]]; do
  case "$1" in
    --dir) INSTALL_DIR="$2"; shift 2 ;;
    --port) API_PORT="$2"; shift 2 ;;
    --repo) REPO_URL="$2"; shift 2 ;;
    --branch) BRANCH="$2"; shift 2 ;;
    --version)
      TARGET_VERSION="$2"
      shift 2
      ;;
    --skip-deps) SKIP_DEPS=1; shift ;;
    --update|-u) DO_UPDATE=1; shift ;;
    -h|--help)
      cat <<'HELP'
Workshop OS server setup (Linux / WSL)

Usage:
  curl -fsSL https://raw.githubusercontent.com/Ayden0726/repairos/main/scripts/get-workshopos.sh | bash
  bash get-workshopos.sh [options]

Options:
  --dir PATH         Install directory (default: ~/workshopos)
  --port N           API port (default: 4781)
  --repo URL         Git remote (default: Ayden0726/repairos)
  --branch NAME      Branch to use (default: main)
  --version X.Y.Z    Checkout release tag/commit for that version when possible
  --update, -u       Pull latest (or --version) + rebuild containers
  --skip-deps        Do not auto-install Git/Docker
  -h, --help         Show this help

Database volumes are always preserved. Never uses docker compose down -v.

After the server is up, install the Windows client from GitHub Releases:
  https://github.com/Ayden0726/repairos/releases

Manage later with: ./scripts/workshopos status|doctor|update|...
HELP
      exit 0
      ;;
    *)
      echo "[ERROR] Unknown option: $1"
      echo "        Run with --help for usage."
      exit 1
      ;;
  esac
done

have() { command -v "$1" >/dev/null 2>&1; }
ok() { echo "    OK: $1"; }
warn() { echo "    WARN: $1"; }
fail() { echo "[ERROR] $1" >&2; exit 1; }
step() { echo ""; echo "==> [$1] $2"; }
banner() {
  echo ""
  echo "============================================================"
  echo "  $1"
  echo "============================================================"
  echo ""
}

# Parse a top-level JSON string field (ASCII-safe; no jq required).
json_str() {
  local json="$1" key="$2"
  printf '%s' "$json" | sed -n "s/.*\"${key}\"[[:space:]]*:[[:space:]]*\"\\([^\"]*\\)\".*/\\1/p" | head -1
}

# Parse a top-level JSON boolean field (true|false).
json_bool() {
  local json="$1" key="$2"
  printf '%s' "$json" | sed -n "s/.*\"${key}\"[[:space:]]*:[[:space:]]*\\(true\\|false\\).*/\\1/p" | head -1
}

read_version_file() {
  local file="$1"
  [[ -f "$file" ]] || return 1
  local raw
  raw="$(cat "$file")"
  EXPECTED_VERSION="$(json_str "$raw" version)"
  EXPECTED_CODENAME="$(json_str "$raw" codename)"
  EXPECTED_API_COMPAT="$(json_str "$raw" apiCompatibility)"
  PRODUCT_NAME="$(json_str "$raw" product)"
  [[ -n "$EXPECTED_VERSION" ]] || return 1
  PRODUCT_NAME="${PRODUCT_NAME:-Workshop OS}"
  return 0
}

load_version_metadata() {
  if [[ -f "$INSTALL_DIR/VERSION.json" ]] && read_version_file "$INSTALL_DIR/VERSION.json"; then
    return 0
  fi
  # Script may live in a checkout before clone completes.
  local script_root
  script_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." 2>/dev/null && pwd || true)"
  if [[ -n "$script_root" ]] && [[ -f "$script_root/VERSION.json" ]] && read_version_file "$script_root/VERSION.json"; then
    return 0
  fi
  EXPECTED_VERSION="${TARGET_VERSION:-}"
  EXPECTED_CODENAME=""
  EXPECTED_API_COMPAT=""
  PRODUCT_NAME="Workshop OS"
}

current_install_snapshot() {
  CURRENT_VERSION="(none)"
  CURRENT_CODENAME=""
  CURRENT_COMMIT=""
  if [[ -f "$INSTALL_DIR/VERSION.json" ]]; then
    local raw
    raw="$(cat "$INSTALL_DIR/VERSION.json")"
    CURRENT_VERSION="$(json_str "$raw" version)"
    CURRENT_CODENAME="$(json_str "$raw" codename)"
    CURRENT_VERSION="${CURRENT_VERSION:-(unknown)}"
  elif [[ -d "$INSTALL_DIR" ]]; then
    CURRENT_VERSION="(unknown)"
  fi
  if [[ -d "$INSTALL_DIR/.git" ]]; then
    CURRENT_COMMIT="$(git -C "$INSTALL_DIR" rev-parse --short HEAD 2>/dev/null || true)"
  fi
}

print_plan() {
  echo "  Current:  ${CURRENT_VERSION}${CURRENT_CODENAME:+ — $CURRENT_CODENAME}${CURRENT_COMMIT:+ (commit $CURRENT_COMMIT)}"
  if [[ -n "$TARGET_VERSION" ]]; then
    echo "  Target:   $TARGET_VERSION (requested via --version)"
  elif [[ -n "$EXPECTED_VERSION" ]]; then
    echo "  Target:   ${EXPECTED_VERSION}${EXPECTED_CODENAME:+ — $EXPECTED_CODENAME}"
  else
    echo "  Target:   latest on $BRANCH"
  fi
  if [[ -n "$GIT_COMMIT" ]]; then
    echo "  Commit:   $GIT_COMMIT"
  elif [[ -n "$CURRENT_COMMIT" ]]; then
    echo "  Commit:   $CURRENT_COMMIT (pre-update)"
  fi
  echo "  Database: preserved (named Docker volumes; never compose down -v)"
  echo ""
}

sudo_run() {
  if [[ "$(id -u)" -eq 0 ]]; then
    "$@"
  elif have sudo; then
    sudo "$@"
  else
    fail "Need root (or sudo) to install packages. Install Docker + Git yourself, or re-run as root."
  fi
}

detect_os() {
  if [[ "$(uname -s)" == "Darwin" ]]; then
    echo "macos"
    return
  fi
  if [[ -f /etc/os-release ]]; then
    # shellcheck disable=SC1091
    . /etc/os-release
    echo "${ID:-linux}"
    return
  fi
  echo "unknown"
}

set_env_kv() {
  local file="$1" key="$2" value="$3" tmp line found=0
  tmp="$(mktemp)" || fail "could not create temp file while writing ${key}"
  if [[ -f "$file" ]]; then
    while IFS= read -r line || [[ -n "$line" ]]; do
      if [[ "$line" == "${key}="* ]]; then
        printf '%s=%s\n' "$key" "$value"
        found=1
      else
        printf '%s\n' "$line"
      fi
    done < "$file" > "$tmp" || { rm -f "$tmp"; fail "failed rewriting ${file}"; }
  fi
  if [[ "$found" -eq 0 ]]; then
    printf '%s=%s\n' "$key" "$value" >> "$tmp" || { rm -f "$tmp"; fail "failed appending ${key}"; }
  fi
  mv "$tmp" "$file" || { rm -f "$tmp"; fail "failed to update ${file}"; }
}

install_curl_if_needed() {
  have curl && { ok "curl present"; return 0; }
  step "deps" "Installing curl"
  local os; os="$(detect_os)"
  case "$os" in
    ubuntu|debian|raspbian|linuxmint|pop)
      sudo_run apt-get update -y
      sudo_run apt-get install -y curl ca-certificates
      ;;
    fedora|rhel|centos|rocky|almalinux)
      if have dnf; then sudo_run dnf install -y curl ca-certificates
      else sudo_run yum install -y curl ca-certificates
      fi
      ;;
    arch|manjaro) sudo_run pacman -Sy --noconfirm curl ca-certificates ;;
    opensuse*|sles) sudo_run zypper install -y curl ca-certificates ;;
    *) fail "Install curl, then re-run." ;;
  esac
  ok "curl installed"
}

install_git_if_needed() {
  have git && { ok "git present ($(git --version))"; return 0; }
  step "deps" "Installing Git"
  local os; os="$(detect_os)"
  case "$os" in
    ubuntu|debian|raspbian|linuxmint|pop)
      sudo_run apt-get update -y
      sudo_run apt-get install -y git
      ;;
    fedora|rhel|centos|rocky|almalinux)
      if have dnf; then sudo_run dnf install -y git; else sudo_run yum install -y git; fi
      ;;
    arch|manjaro) sudo_run pacman -Sy --noconfirm git ;;
    opensuse*|sles) sudo_run zypper install -y git ;;
    macos)
      if have brew; then brew install git
      else fail "Install Git: xcode-select --install"; fi
      ;;
    *) fail "Install Git from https://git-scm.com/downloads" ;;
  esac
  ok "git installed"
}

install_docker_if_needed() {
  if have docker && docker compose version >/dev/null 2>&1; then
    ok "docker present ($(docker --version | head -1))"
    ok "compose present ($(docker compose version 2>/dev/null | head -1))"
    return 0
  fi

  step "deps" "Installing Docker Engine + Compose plugin"
  local os; os="$(detect_os)"
  case "$os" in
    ubuntu|debian|raspbian|linuxmint|pop|fedora|centos|rhel|rocky|almalinux)
      curl -fsSL https://get.docker.com | sudo_run sh
      ;;
    arch|manjaro) sudo_run pacman -Sy --noconfirm docker docker-compose ;;
    opensuse*|sles) curl -fsSL https://get.docker.com | sudo_run sh ;;
    macos)
      fail "Install Docker Desktop for Mac, start it, then re-run: https://docs.docker.com/desktop/"
      ;;
    *)
      fail "Install Docker Engine + Compose: https://docs.docker.com/engine/install/"
      ;;
  esac

  if [[ "$(uname -s)" == "Linux" ]]; then
    if have systemctl; then
      sudo_run systemctl enable --now docker 2>/dev/null || sudo_run service docker start 2>/dev/null || true
    fi
    if [[ "$(id -u)" -ne 0 ]] && have sudo; then
      sudo_run usermod -aG docker "$USER" 2>/dev/null || true
      if ! docker info >/dev/null 2>&1; then
        warn "Docker installed. If you see permission denied, log out/in or: newgrp docker"
      fi
    fi
  fi

  have docker || fail "Docker install finished but 'docker' is not on PATH. Open a new terminal and re-run."
  docker compose version >/dev/null 2>&1 || fail "Docker Compose v2 missing. Install docker-compose-plugin."
  ok "docker + compose ready"
}

ensure_docker_usable() {
  if ! docker info >/dev/null 2>&1 && ! { have sudo && sudo docker info >/dev/null 2>&1; }; then
    if grep -qi microsoft /proc/version 2>/dev/null || [[ -n "${WSL_DISTRO_NAME:-}" ]]; then
      step "docker" "Starting Docker daemon (WSL)"
      if have systemctl; then sudo_run systemctl enable --now docker 2>/dev/null || true; fi
      sudo_run service docker start 2>/dev/null || sudo_run dockerd >/tmp/workshopos-dockerd.log 2>&1 &
      for _ in $(seq 1 30); do
        docker info >/dev/null 2>&1 && break
        have sudo && sudo docker info >/dev/null 2>&1 && break
        sleep 1
      done
    fi
  fi

  if docker info >/dev/null 2>&1; then
    DOCKER=(docker)
    ok "Docker daemon reachable"
    return 0
  fi
  if have sudo && sudo docker info >/dev/null 2>&1; then
    warn "Using sudo for Docker (log out/in later so your user is in the docker group)"
    DOCKER=(sudo docker)
    return 0
  fi
  echo "[ERROR] Docker is installed but not usable yet."
  echo "  - Linux: sudo usermod -aG docker \$USER && newgrp docker"
  echo "  - Or: curl -fsSL ... | sudo bash"
  echo "  - WSL: sudo service docker start"
  exit 1
}

assert_clean_git_tree() {
  local dirty
  dirty="$(git -C "$INSTALL_DIR" status --porcelain 2>/dev/null || true)"
  if [[ -n "$dirty" ]]; then
    echo "[ERROR] Working tree at $INSTALL_DIR has local changes."
    echo "        Refusing to pull/reset so your edits and database stay safe."
    echo ""
    echo "  Review:   cd $INSTALL_DIR && git status"
    echo "  Stash:    cd $INSTALL_DIR && git stash push -u -m 'workshopos-pre-update'"
    echo "  Or commit your changes, then re-run:"
    echo "            ./scripts/get-workshopos.sh --update"
    echo ""
    echo "  Never run: docker compose down -v   (that deletes the database)"
    exit 1
  fi
}

resolve_version_ref() {
  # Prefer annotated/release tags matching the version, then v-prefixed, then the bare string.
  local ver="$1"
  local candidates=("v${ver}" "${ver}" "release-${ver}" "WorkshopOS-${ver}")
  local c ref
  for c in "${candidates[@]}"; do
    if git -C "$INSTALL_DIR" rev-parse --verify --quiet "refs/tags/${c}^{commit}" >/dev/null 2>&1 \
      || git -C "$INSTALL_DIR" rev-parse --verify --quiet "refs/tags/${c}" >/dev/null 2>&1; then
      echo "$c"
      return 0
    fi
  done
  # Remote tags after fetch
  for c in "${candidates[@]}"; do
    ref="$(git -C "$INSTALL_DIR" ls-remote --tags origin "refs/tags/${c}" 2>/dev/null | awk '{print $2}' | sed 's#^{}$##' | head -1 || true)"
    if [[ -n "$ref" ]]; then
      echo "$c"
      return 0
    fi
  done
  # Commit SHA prefix
  if [[ "$ver" =~ ^[0-9a-fA-F]{7,40}$ ]]; then
    if git -C "$INSTALL_DIR" rev-parse --verify --quiet "${ver}^{commit}" >/dev/null 2>&1; then
      echo "$ver"
      return 0
    fi
  fi
  return 1
}

pull_ff_only() {
  assert_clean_git_tree
  git -C "$INSTALL_DIR" fetch --tags --depth 1 origin "$BRANCH" 2>/dev/null \
    || git -C "$INSTALL_DIR" fetch --tags origin "$BRANCH" \
    || warn "git fetch failed — using local tree"

  if [[ -n "$TARGET_VERSION" ]]; then
    local ref=""
    # Also fetch all tags so --version can resolve release tags.
    git -C "$INSTALL_DIR" fetch --tags origin 2>/dev/null || true
    if ref="$(resolve_version_ref "$TARGET_VERSION")"; then
      step "git" "Checking out version $TARGET_VERSION (ref $ref)"
      git -C "$INSTALL_DIR" checkout --detach "$ref" \
        || fail "Could not checkout $ref for --version $TARGET_VERSION"
      ok "checked out $ref"
    else
      fail "Could not find tag/commit for --version $TARGET_VERSION. Try a release tag like 3.1.1 or v3.1.1."
    fi
  else
    git -C "$INSTALL_DIR" checkout "$BRANCH" 2>/dev/null || true
    if git -C "$INSTALL_DIR" pull --ff-only origin "$BRANCH"; then
      ok "pulled latest $BRANCH (ff-only)"
    else
      echo "[ERROR] git pull --ff-only failed for origin/$BRANCH."
      echo "        Local branch has diverged or is not fast-forwardable."
      echo "        Resolve manually (do NOT discard work blindly):"
      echo "          cd $INSTALL_DIR"
      echo "          git status"
      echo "          git log --oneline HEAD..origin/$BRANCH"
      echo "        Avoid: git reset --hard  (destroys local commits without backup)"
      echo "        Avoid: docker compose down -v  (deletes the database)"
      exit 1
    fi
  fi

  [[ -f "$INSTALL_DIR/docker-compose.yml" ]] || fail "Missing docker-compose.yml — clone looks incomplete."
  [[ -f "$INSTALL_DIR/package.json" ]] || fail "Missing package.json — clone looks incomplete."
  GIT_COMMIT="$(git -C "$INSTALL_DIR" rev-parse --short HEAD 2>/dev/null || true)"
}

sync_repo() {
  mkdir -p "$(dirname "$INSTALL_DIR")"

  if [[ -d "$INSTALL_DIR/.git" ]]; then
    step "git" "Updating existing install at $INSTALL_DIR"
    pull_ff_only
    return 0
  fi

  if [[ -d "$INSTALL_DIR" ]] && [[ -z "$(ls -A "$INSTALL_DIR" 2>/dev/null || true)" ]]; then
    rmdir "$INSTALL_DIR" 2>/dev/null || true
  fi

  if [[ ! -d "$INSTALL_DIR" ]]; then
    step "git" "Cloning $REPO_URL -> $INSTALL_DIR"
    if [[ -n "$TARGET_VERSION" ]]; then
      git clone --depth 1 "$REPO_URL" "$INSTALL_DIR"
      git -C "$INSTALL_DIR" fetch --tags --depth 1 origin 2>/dev/null || git -C "$INSTALL_DIR" fetch --tags origin || true
      local ref=""
      if ref="$(resolve_version_ref "$TARGET_VERSION")"; then
        git -C "$INSTALL_DIR" checkout --detach "$ref" \
          || fail "Could not checkout $ref for --version $TARGET_VERSION"
        ok "cloned and checked out $ref"
      else
        fail "Could not find tag/commit for --version $TARGET_VERSION after clone."
      fi
    else
      git clone --depth 1 --branch "$BRANCH" "$REPO_URL" "$INSTALL_DIR"
      ok "cloned"
    fi
    GIT_COMMIT="$(git -C "$INSTALL_DIR" rev-parse --short HEAD 2>/dev/null || true)"
    return 0
  fi

  if [[ -f "$INSTALL_DIR/docker-compose.yml" ]]; then
    warn "Directory exists without .git but has docker-compose.yml — continuing with local tree"
    return 0
  fi

  fail "Directory $INSTALL_DIR exists but is not a Workshop OS install. Remove it or pass --dir elsewhere."
}

verify_health_json() {
  local health_json="$1"
  local expected="$2"
  local ok_val service_val version_val db_ok
  local errors=0

  ok_val="$(json_bool "$health_json" ok)"
  service_val="$(json_str "$health_json" service)"
  version_val="$(json_str "$health_json" version)"
  db_ok="$(json_bool "$health_json" databaseOk)"

  if [[ "$ok_val" != "true" ]]; then
    echo "    FAIL: health.ok is '${ok_val:-missing}' (expected true)"
    errors=1
  fi
  if [[ "$service_val" != "workshop-os" ]]; then
    echo "    FAIL: health.service is '${service_val:-missing}' (expected workshop-os)"
    errors=1
  fi
  if [[ -n "$expected" ]] && [[ "$version_val" != "$expected" ]]; then
    echo "    FAIL: health.version is '${version_val:-missing}' (expected $expected from VERSION.json)"
    errors=1
  fi
  if [[ "$db_ok" != "true" ]]; then
    echo "    FAIL: health.databaseOk is '${db_ok:-missing}' (expected true)"
    errors=1
  fi

  if [[ "$errors" -ne 0 ]]; then
    echo "    Body: $health_json"
    return 1
  fi
  return 0
}

discovery_status() {
  local port="$1"
  # Best-effort: UDP listen via ss/netstat, else compose publish mapping.
  if have ss; then
    if ss -uln 2>/dev/null | grep -qE "[:.]${port}\\b"; then
      echo "listening"
      return 0
    fi
  elif have netstat; then
    if netstat -uln 2>/dev/null | grep -qE "[:.]${port}\\b"; then
      echo "listening"
      return 0
    fi
  fi
  if [[ -f "$INSTALL_DIR/docker-compose.yml" ]] && grep -q "${port}/udp" "$INSTALL_DIR/docker-compose.yml" 2>/dev/null; then
    echo "published (compose)"
    return 0
  fi
  echo "unknown"
}

print_success() {
  local primary_ip="$1"
  local health_json="${2:-}"
  local lan_list="${3:-}"
  local pairing_code=""
  local shop_name=""
  local version_label=""
  local setup_needed=""
  local version_exact=""
  local codename=""
  local api_compat=""
  local disc_status

  if [[ -n "$health_json" ]]; then
    pairing_code="$(json_str "$health_json" pairingCode)"
    shop_name="$(json_str "$health_json" shopName)"
    version_label="$(json_str "$health_json" versionLabel)"
    setup_needed="$(json_bool "$health_json" setupNeeded)"
    version_exact="$(json_str "$health_json" version)"
    codename="$(json_str "$health_json" codename)"
  fi
  version_exact="${version_exact:-$EXPECTED_VERSION}"
  codename="${codename:-$EXPECTED_CODENAME}"
  api_compat="${EXPECTED_API_COMPAT}"
  if [[ -z "$api_compat" ]] && [[ -f "$INSTALL_DIR/VERSION.json" ]]; then
    api_compat="$(json_str "$(cat "$INSTALL_DIR/VERSION.json")" apiCompatibility)"
  fi
  GIT_COMMIT="${GIT_COMMIT:-$(git -C "$INSTALL_DIR" rev-parse --short HEAD 2>/dev/null || true)}"
  disc_status="$(discovery_status "$DISCOVERY_PORT")"

  banner "${PRODUCT_NAME} is running (${version_label:-$version_exact})"
  echo "  Version:          ${version_exact}${codename:+ — $codename}"
  if [[ -n "$GIT_COMMIT" ]]; then
    echo "  Commit:           $GIT_COMMIT"
  fi
  echo "  Client compat:    API ${api_compat:-unknown} (Windows client should match this major.minor line)"
  echo "  API port:         ${API_PORT}"
  echo "  Discovery:        UDP ${DISCOVERY_PORT} (${disc_status})"
  echo ""
  echo "  API:"
  echo "    http://127.0.0.1:${API_PORT}"
  echo "  Health:"
  echo "    http://127.0.0.1:${API_PORT}/health"
  if [[ -n "$lan_list" ]]; then
    echo "  LAN addresses:"
    local ip
    for ip in $lan_list; do
      echo "    http://${ip}:${API_PORT}"
      echo "    http://${ip}:${API_PORT}/health"
    done
  elif [[ -n "$primary_ip" ]]; then
    echo "  LAN:"
    echo "    http://${primary_ip}:${API_PORT}/health"
  fi
  echo "  Pairing page:"
  echo "    http://127.0.0.1:${API_PORT}/connect"
  if [[ -n "$pairing_code" ]]; then
    echo ""
    echo "  **********************************************************"
    echo "  PAIRING CODE:  ${pairing_code}"
    if [[ -n "$shop_name" ]]; then
      echo "  Shop name:     ${shop_name}"
    fi
    if [[ "$setup_needed" == "true" ]]; then
      echo "  Setup needed:  yes (create owner in the Windows app)"
    elif [[ "$setup_needed" == "false" ]]; then
      echo "  Setup needed:  no (sign in)"
    fi
    echo "  **********************************************************"
  fi
  echo ""
  echo "  Waiting board (TV):  http://127.0.0.1:${API_PORT}/board"
  echo ""
  echo "  NEXT STEPS — Windows PCs"
  echo "  ----------------------------------------------------------"
  echo "  1. Download WorkshopOS-Setup-x.y.z.exe from:"
  echo "       https://github.com/Ayden0726/repairos/releases"
  echo "     Prefer a client on the ${api_compat:-same} API compatibility line."
  echo "  2. Install on each counter / bench PC (Windows 11 x64)."
  echo "  3. Open Workshop OS and either:"
  echo "       - Use this PC / Find on Wi-Fi (UDP discovery port ${DISCOVERY_PORT}), or"
  if [[ -n "$pairing_code" ]]; then
    echo "       - Enter pairing code ${pairing_code}"
  else
    echo "       - Enter pairing code shown above (WOS-XXXX)"
  fi
  if [[ -n "$primary_ip" ]]; then
    echo "       - Or address http://${primary_ip}:${API_PORT}"
  else
    echo "       - Or address http://<this-server-lan-ip>:${API_PORT}"
  fi
  echo "  4. First empty server: finish the owner setup wizard (no default password)."
  echo "  5. Other PCs: sign in (PIN or email). Add staff in Settings -> People."
  echo "  ----------------------------------------------------------"
  echo ""
  echo "  Install dir:  $INSTALL_DIR"
  echo "  Manage:       cd $INSTALL_DIR && ./scripts/workshopos status"
  echo "  Update later: cd $INSTALL_DIR && ./scripts/workshopos update"
  echo "                (or: ./scripts/get-workshopos.sh --update)"
  echo "  Logs:         cd $INSTALL_DIR && ./scripts/workshopos logs"
  echo "  Stop:         cd $INSTALL_DIR && docker compose --env-file .env down"
  echo "                (never use: docker compose down -v — that deletes the DB)"
  echo "  Docs:         $INSTALL_DIR/docs/INSTALL.md"
  echo ""
}

# ---------------------------------------------------------------------------
# Main
# ---------------------------------------------------------------------------

current_install_snapshot
load_version_metadata

banner "${PRODUCT_NAME} server setup${EXPECTED_VERSION:+ ($EXPECTED_VERSION)}"
echo "  Repo:    $REPO_URL ($BRANCH)"
echo "  Dir:     $INSTALL_DIR"
echo "  Port:    $API_PORT (API) / $DISCOVERY_PORT (UDP discovery)"
if [[ "$DO_UPDATE" -eq 1 ]]; then
  echo "  Mode:    --update (pull + rebuild; database preserved)"
fi
print_plan

if [[ "$SKIP_DEPS" -eq 0 ]]; then
  step "1/5" "Checking / installing dependencies"
  install_curl_if_needed
  install_git_if_needed
  install_docker_if_needed
  ensure_docker_usable
else
  step "1/5" "Checking dependencies (--skip-deps)"
  have curl || fail "Missing curl"
  have git || fail "Missing git"
  have docker || fail "Missing docker"
  docker compose version >/dev/null 2>&1 || fail "Missing docker compose"
  DOCKER=(docker)
  ok "deps present"
fi

compose() { "${DOCKER[@]}" compose "$@"; }

step "2/5" "Syncing source"
sync_repo
cd "$INSTALL_DIR" || fail "missing install dir $INSTALL_DIR"

# Re-read VERSION.json after sync so expected version matches the tree we will run.
load_version_metadata
GIT_COMMIT="$(git -C "$INSTALL_DIR" rev-parse --short HEAD 2>/dev/null || true)"
if [[ -n "$TARGET_VERSION" ]] && [[ -n "$EXPECTED_VERSION" ]] && [[ "$EXPECTED_VERSION" != "$TARGET_VERSION" ]]; then
  warn "VERSION.json reports $EXPECTED_VERSION after checkout of --version $TARGET_VERSION"
fi
echo "  Using tree version: ${EXPECTED_VERSION:-unknown}${EXPECTED_CODENAME:+ — $EXPECTED_CODENAME}${GIT_COMMIT:+ ($GIT_COMMIT)}"
echo "  Database will be preserved."

step "3/5" "Preparing .env"
if [[ ! -f .env ]]; then
  cp .env.example .env || fail "could not copy .env.example -> .env"
  if have openssl; then
    PW="$(openssl rand -base64 32 | tr -d '\n=/+' | cut -c1-28)"
  else
    PW="change-me-$(date +%s)-workshop"
  fi
  set_env_kv .env POSTGRES_PASSWORD "$PW"
  set_env_kv .env DATABASE_URL "postgres://workshop:${PW}@db:5432/workshop"
  set_env_kv .env PORT "$API_PORT"
  set_env_kv .env HOST "0.0.0.0"
  set_env_kv .env DISCOVERY_PORT "$DISCOVERY_PORT"
  ok "Wrote .env with a random Postgres password"
else
  set_env_kv .env PORT "$API_PORT"
  if ! grep -q '^DISCOVERY_PORT=' .env 2>/dev/null; then
    set_env_kv .env DISCOVERY_PORT "$DISCOVERY_PORT"
  else
    DISCOVERY_PORT="$(grep '^DISCOVERY_PORT=' .env | head -1 | cut -d= -f2-)"
    DISCOVERY_PORT="${DISCOVERY_PORT:-4782}"
  fi
  # Keep existing password; refresh DATABASE_URL password segment only if still a placeholder.
  if grep -q 'replace-with-a-long-password' .env 2>/dev/null; then
    if have openssl; then
      PW="$(openssl rand -base64 32 | tr -d '\n=/+' | cut -c1-28)"
    else
      PW="change-me-$(date +%s)-workshop"
    fi
    set_env_kv .env POSTGRES_PASSWORD "$PW"
    set_env_kv .env DATABASE_URL "postgres://workshop:${PW}@db:5432/workshop"
    ok "Replaced placeholder Postgres password"
  else
    ok "Using existing .env (PORT=$API_PORT, DISCOVERY_PORT=$DISCOVERY_PORT)"
  fi
fi

step "4/5" "Building & starting containers"
echo "    (first run can take several minutes; database volumes are kept)"
export DOCKER_BUILDKIT=1
export COMPOSE_DOCKER_CLI_BUILD=1
# Intentionally never: compose down -v
if ! compose --env-file .env up -d --build; then
  echo "[ERROR] docker compose up failed."
  echo "  Check: cd $INSTALL_DIR && ${DOCKER[*]} compose --env-file .env logs"
  exit 1
fi
ok "containers started"

step "5/5" "Verifying API health JSON (up to ~2 min)"
ok_health=0
HEALTH_BODY=""
VERIFY_FAIL=0
for i in $(seq 1 60); do
  if HEALTH_BODY="$(curl -fsS "http://127.0.0.1:${API_PORT}/health" 2>/dev/null)"; then
    if verify_health_json "$HEALTH_BODY" "$EXPECTED_VERSION"; then
      ok_health=1
      break
    else
      VERIFY_FAIL=1
      # Keep waiting briefly in case DB is still warming; last failure reported below.
    fi
  fi
  sleep 2
  if [[ $((i % 10)) -eq 0 ]]; then
    echo "    still waiting... (${i}/60)"
  fi
done

if [[ "$ok_health" != "1" ]]; then
  echo "[ERROR] API health verification failed on port ${API_PORT}."
  if [[ "$VERIFY_FAIL" == "1" ]]; then
    echo "  Required: ok=true, service=workshop-os, version=${EXPECTED_VERSION:-from VERSION.json}, databaseOk=true"
  else
    echo "  No successful HTTP response from /health."
  fi
  echo "  Check: cd $INSTALL_DIR && ${DOCKER[*]} compose --env-file .env logs api"
  echo "  curl -v http://127.0.0.1:${API_PORT}/health"
  exit 1
fi
ok "API healthy (ok, service, version, databaseOk)"

LAN_IPS="$(hostname -I 2>/dev/null || true)"
PRIMARY_IP="$(echo "$LAN_IPS" | awk '{print $1}')"
print_success "$PRIMARY_IP" "$HEALTH_BODY" "$LAN_IPS"
