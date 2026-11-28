#!/usr/bin/env bash
# Workshop OS v2 — one-command Linux server install
#
#   curl -fsSL https://raw.githubusercontent.com/Ayden0726/repairos/main/scripts/get-workshopos.sh | bash
#
# Installs Git + Docker (Compose v2) on common Linux distros when missing,
# clones this repo, writes .env secrets, and starts Postgres + API.
#
# Options:
#   bash get-workshopos.sh --dir /opt/workshopos --port 4781
#   bash get-workshopos.sh --update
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
BRANCH="${WORKSHOPOS_BRANCH:-main}"
SKIP_DEPS=0
DO_UPDATE=0
PRODUCT_VERSION="2.0.5+"

while [[ $# -gt 0 ]]; do
  case "$1" in
    --dir) INSTALL_DIR="$2"; shift 2 ;;
    --port) API_PORT="$2"; shift 2 ;;
    --repo) REPO_URL="$2"; shift 2 ;;
    --branch) BRANCH="$2"; shift 2 ;;
    --skip-deps) SKIP_DEPS=1; shift ;;
    --update|-u) DO_UPDATE=1; shift ;;
    -h|--help)
      cat <<'HELP'
Workshop OS v2 server setup (Linux / WSL)

Usage:
  curl -fsSL https://raw.githubusercontent.com/Ayden0726/repairos/main/scripts/get-workshopos.sh | bash
  bash get-workshopos.sh [options]

Options:
  --dir PATH       Install directory (default: ~/workshopos)
  --port N         API port (default: 4781)
  --repo URL       Git remote (default: Ayden0726/repairos)
  --branch NAME    Branch to use (default: main)
  --update, -u     Pull latest + rebuild containers
  --skip-deps      Do not auto-install Git/Docker
  -h, --help       Show this help

After the server is up, install the Windows client from GitHub Releases:
  https://github.com/Ayden0726/repairos/releases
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

pull_ff_or_warn() {
  git -C "$INSTALL_DIR" fetch --depth 1 origin "$BRANCH" || warn "git fetch failed — using local tree"
  git -C "$INSTALL_DIR" checkout "$BRANCH" 2>/dev/null || true
  if git -C "$INSTALL_DIR" pull --ff-only origin "$BRANCH"; then
    ok "pulled latest $BRANCH"
  else
    warn "git pull --ff-only failed. Resetting to origin/$BRANCH (keeps .env)."
    git -C "$INSTALL_DIR" reset --hard "origin/$BRANCH" || fail "Could not reset to origin/$BRANCH"
    ok "reset to origin/$BRANCH"
  fi
  [[ -f "$INSTALL_DIR/docker-compose.yml" ]] || fail "Missing docker-compose.yml — clone looks incomplete."
  [[ -f "$INSTALL_DIR/package.json" ]] || fail "Missing package.json — clone looks incomplete."
}

sync_repo() {
  mkdir -p "$(dirname "$INSTALL_DIR")"

  if [[ -d "$INSTALL_DIR/.git" ]]; then
    step "git" "Updating existing install at $INSTALL_DIR"
    pull_ff_or_warn
    return 0
  fi

  if [[ -d "$INSTALL_DIR" ]] && [[ -z "$(ls -A "$INSTALL_DIR" 2>/dev/null || true)" ]]; then
    rmdir "$INSTALL_DIR" 2>/dev/null || true
  fi

  if [[ ! -d "$INSTALL_DIR" ]]; then
    step "git" "Cloning $REPO_URL -> $INSTALL_DIR"
    git clone --depth 1 --branch "$BRANCH" "$REPO_URL" "$INSTALL_DIR"
    ok "cloned"
    return 0
  fi

  if [[ -f "$INSTALL_DIR/docker-compose.yml" ]]; then
    warn "Directory exists without .git but has docker-compose.yml — continuing with local tree"
    return 0
  fi

  fail "Directory $INSTALL_DIR exists but is not a Workshop OS install. Remove it or pass --dir elsewhere."
}

print_success() {
  local primary_ip="$1"
  local health_json="${2:-}"
  local pairing_code=""
  local shop_name=""
  local version_label=""
  local setup_needed=""

  if [[ -n "$health_json" ]]; then
    pairing_code="$(printf '%s' "$health_json" | sed -n 's/.*"pairingCode"[[:space:]]*:[[:space:]]*"\([^"]*\)".*/\1/p' | head -1)"
    shop_name="$(printf '%s' "$health_json" | sed -n 's/.*"shopName"[[:space:]]*:[[:space:]]*"\([^"]*\)".*/\1/p' | head -1)"
    version_label="$(printf '%s' "$health_json" | sed -n 's/.*"versionLabel"[[:space:]]*:[[:space:]]*"\([^"]*\)".*/\1/p' | head -1)"
    setup_needed="$(printf '%s' "$health_json" | sed -n 's/.*"setupNeeded"[[:space:]]*:[[:space:]]*\(true\|false\).*/\1/p' | head -1)"
  fi

  banner "Workshop OS is running (${version_label:-$PRODUCT_VERSION})"
  echo "  API:"
  echo "    http://127.0.0.1:${API_PORT}"
  echo "  Health:"
  echo "    http://127.0.0.1:${API_PORT}/health"
  if [[ -n "$primary_ip" ]]; then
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
  echo "  2. Install on each counter / bench PC (Windows 11 x64)."
  echo "  3. Open Workshop OS and either:"
  echo "       - Use this PC / Find on Wi-Fi, or"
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
  echo "  5. Other PCs: sign in (PIN or email). Add staff in Settings → People."
  echo "  ----------------------------------------------------------"
  echo ""
  echo "  Install dir:  $INSTALL_DIR"
  echo "  Update later: cd $INSTALL_DIR && ./scripts/get-workshopos.sh --update"
  echo "                (or: ./scripts/restart-workshopos.sh --update)"
  echo "  Logs:         cd $INSTALL_DIR && docker compose --env-file .env logs -f api"
  echo "  Stop:         cd $INSTALL_DIR && docker compose --env-file .env down"
  echo "  Docs:         $INSTALL_DIR/docs/INSTALL.md"
  echo ""
}

# ---------------------------------------------------------------------------
# Main
# ---------------------------------------------------------------------------

banner "Workshop OS v2 server setup (${PRODUCT_VERSION})"
echo "  Repo:    $REPO_URL ($BRANCH)"
echo "  Dir:     $INSTALL_DIR"
echo "  Port:    $API_PORT"
if [[ "$DO_UPDATE" -eq 1 ]]; then
  echo "  Mode:    --update (pull + rebuild)"
fi
echo ""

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
  ok "Wrote .env with a random Postgres password"
else
  set_env_kv .env PORT "$API_PORT"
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
    ok "Using existing .env (PORT=$API_PORT)"
  fi
fi

step "4/5" "Building & starting containers"
echo "    (first run can take several minutes)"
export DOCKER_BUILDKIT=1
export COMPOSE_DOCKER_CLI_BUILD=1
if ! compose --env-file .env up -d --build; then
  echo "[ERROR] docker compose up failed."
  echo "  Check: cd $INSTALL_DIR && ${DOCKER[*]} compose --env-file .env logs"
  exit 1
fi
ok "containers started"

step "5/5" "Waiting for API health (up to ~2 min)"
ok_health=0
HEALTH_BODY=""
for i in $(seq 1 60); do
  if HEALTH_BODY="$(curl -fsS "http://127.0.0.1:${API_PORT}/health" 2>/dev/null)"; then
    ok_health=1
    break
  fi
  sleep 2
  if [[ $((i % 10)) -eq 0 ]]; then
    echo "    still waiting... (${i}/60)"
  fi
done

if [[ "$ok_health" != "1" ]]; then
  echo "[ERROR] API did not become healthy on port ${API_PORT}."
  echo "  Check: cd $INSTALL_DIR && ${DOCKER[*]} compose --env-file .env logs api"
  echo "  curl -v http://127.0.0.1:${API_PORT}/health"
  exit 1
fi
ok "API healthy"

LAN_IPS="$(hostname -I 2>/dev/null || true)"
PRIMARY_IP="$(echo "$LAN_IPS" | awk '{print $1}')"
print_success "$PRIMARY_IP" "$HEALTH_BODY"
