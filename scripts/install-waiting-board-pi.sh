#!/usr/bin/env bash
# Workshop OS — Raspberry Pi (Ubuntu) waiting-board kiosk
#
# Installs Chromium in kiosk mode and auto-opens the shop waiting board
# (/board) on boot/login. Point it at your workshop API (mini PC or LAN server).
#
#   curl -fsSL https://raw.githubusercontent.com/Ayden0726/repairos/main/scripts/install-waiting-board-pi.sh | bash
#
# Or:
#   bash install-waiting-board-pi.sh --url http://192.168.1.50:4781/board
#   bash install-waiting-board-pi.sh --url http://workshop.local:4781/board --user pi
#
# Inspired by the original Repair OS TV waiting board: no prices, big type,
# auto-refresh, boots straight into the board after install.
#
set -euo pipefail

BOARD_URL="${WORKSHOPOS_BOARD_URL:-}"
KIOSK_USER="${SUDO_USER:-${USER}}"
AUTOLOGIN=1

while [[ $# -gt 0 ]]; do
  case "$1" in
    --url) BOARD_URL="$2"; shift 2 ;;
    --user) KIOSK_USER="$2"; shift 2 ;;
    --no-autologin) AUTOLOGIN=0; shift ;;
    -h|--help)
      cat <<'HELP'
Workshop OS waiting-board kiosk (Raspberry Pi / Ubuntu)

Usage:
  bash install-waiting-board-pi.sh --url http://SERVER:4781/board

Options:
  --url URL         Full waiting board URL (required unless WORKSHOPOS_BOARD_URL is set)
  --user NAME       Linux user that auto-starts the board (default: current user)
  --no-autologin    Do not enable graphical auto-login
  -h, --help        Show help

After install, reboot. The Pi should open Chromium fullscreen on /board.
HELP
      exit 0
      ;;
    *) echo "Unknown option: $1"; exit 1 ;;
  esac
done

if [[ -z "$BOARD_URL" ]]; then
  echo "Enter the waiting board URL from your workshop server"
  echo "Example: http://192.168.1.50:4781/board"
  read -r -p "Board URL: " BOARD_URL
fi

BOARD_URL="${BOARD_URL%/}"
if [[ "$BOARD_URL" != */board ]]; then
  BOARD_URL="${BOARD_URL}/board"
fi

echo ""
echo "============================================================"
echo "  Workshop OS waiting board (Pi kiosk)"
echo "============================================================"
echo "  URL:  $BOARD_URL"
echo "  User: $KIOSK_USER"
echo ""

if [[ "$(id -u)" -ne 0 ]]; then
  echo "Re-running with sudo..."
  exec sudo BOARD_URL="$BOARD_URL" KIOSK_USER="$KIOSK_USER" AUTOLOGIN="$AUTOLOGIN" bash "$0" --url "$BOARD_URL" --user "$KIOSK_USER"
fi

export DEBIAN_FRONTEND=noninteractive
apt-get update -y
apt-get install -y chromium-browser || apt-get install -y chromium
apt-get install -y unclutter xdotool || true

HOME_DIR="$(getent passwd "$KIOSK_USER" | cut -d: -f6)"
if [[ -z "$HOME_DIR" || ! -d "$HOME_DIR" ]]; then
  echo "User $KIOSK_USER not found."
  exit 1
fi

AUTOSTART_DIR="$HOME_DIR/.config/autostart"
mkdir -p "$AUTOSTART_DIR"
mkdir -p /opt/workshopos

cat >/opt/workshopos/waiting-board-kiosk.sh <<EOF
#!/usr/bin/env bash
# Workshop OS waiting board — opens on login
set -euo pipefail
URL="$BOARD_URL"
export DISPLAY="\${DISPLAY:-:0}"
# Give the desktop a moment after login
sleep 5
# Hide the mouse after idle (TV look)
command -v unclutter >/dev/null 2>&1 && unclutter -idle 2 -root &
# Chromium package name differs on Ubuntu vs Raspberry Pi OS
CHROME="chromium-browser"
command -v chromium-browser >/dev/null 2>&1 || CHROME="chromium"
exec "\$CHROME" \\
  --kiosk \\
  --noerrdialogs \\
  --disable-infobars \\
  --disable-session-crashed-bubble \\
  --check-for-update-interval=31536000 \\
  --autoplay-policy=no-user-gesture-required \\
  "\$URL"
EOF
chmod +x /opt/workshopos/waiting-board-kiosk.sh

cat >"$AUTOSTART_DIR/workshopos-waiting-board.desktop" <<EOF
[Desktop Entry]
Type=Application
Name=Workshop OS Waiting Board
Comment=Fullscreen shop floor board with ETAs
Exec=/opt/workshopos/waiting-board-kiosk.sh
X-GNOME-Autostart-enabled=true
EOF
chown -R "$KIOSK_USER:$KIOSK_USER" "$HOME_DIR/.config" /opt/workshopos/waiting-board-kiosk.sh

# Optional: GDM/LightDM/GNOME auto-login for a headless TV Pi
if [[ "$AUTOLOGIN" -eq 1 ]]; then
  if [[ -d /etc/gdm3 ]]; then
    mkdir -p /etc/gdm3
    cat >/etc/gdm3/custom.conf <<EOF
[daemon]
AutomaticLoginEnable=true
AutomaticLogin=$KIOSK_USER
EOF
    echo "    GDM auto-login enabled for $KIOSK_USER"
  elif [[ -d /etc/lightdm ]]; then
    cat >/etc/lightdm/lightdm.conf.d/50-workshopos-autologin.conf <<EOF
[Seat:*]
autologin-user=$KIOSK_USER
autologin-user-timeout=0
EOF
    echo "    LightDM auto-login enabled for $KIOSK_USER"
  else
    echo "    WARN: No GDM/LightDM found — enable auto-login in Settings → Users if needed."
  fi
fi

# Keep screen awake (TV / counter display)
sudo -u "$KIOSK_USER" bash -c 'mkdir -p "$HOME/.config"; cat > "$HOME/.config/workshopos-noblank.sh" << "EOS"
#!/bin/bash
xset s off 2>/dev/null || true
xset -dpms 2>/dev/null || true
xset s noblank 2>/dev/null || true
EOS
chmod +x "$HOME/.config/workshopos-noblank.sh"' || true

cat >"$AUTOSTART_DIR/workshopos-noblank.desktop" <<EOF
[Desktop Entry]
Type=Application
Name=Workshop OS no blank
Exec=$HOME_DIR/.config/workshopos-noblank.sh
X-GNOME-Autostart-enabled=true
EOF
chown "$KIOSK_USER:$KIOSK_USER" "$AUTOSTART_DIR/workshopos-noblank.desktop" 2>/dev/null || true

# Smoke-check the board URL (best effort)
if command -v curl >/dev/null 2>&1; then
  if curl -fsS --max-time 5 "$BOARD_URL" >/dev/null; then
    echo "    OK: board URL responds"
  else
    echo "    WARN: could not reach $BOARD_URL yet — check Wi-Fi / server, then reboot the Pi."
  fi
fi

echo ""
echo "Done. Reboot this Pi to open the waiting board automatically:"
echo "  sudo reboot"
echo ""
echo "Board URL: $BOARD_URL"
echo "Manual start: /opt/workshopos/waiting-board-kiosk.sh"
echo ""
