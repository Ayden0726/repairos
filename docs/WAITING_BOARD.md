# Waiting board (TV / Raspberry Pi)

Public shop-floor display at **`/board`** on the workshop API (port **4781**). No login. No prices. Shows job number, device, tray, promise date, and parts ETA. Auto-refreshes every 15 seconds.

Staff can also open **Waiting board** in the Windows client (shows the same jobs plus the URL to copy).

## Open on a TV browser

1. Put the workshop server on the LAN (`http://SERVER:4781`).
2. On the TV or second screen, open `http://SERVER:4781/board`.
3. Use fullscreen / kiosk mode in the browser if available.

## Raspberry Pi (Ubuntu) — auto-start after install

On the Pi (Ubuntu Desktop or Raspberry Pi OS with a desktop):

```bash
curl -fsSL https://raw.githubusercontent.com/Ayden0726/repairos/main/scripts/install-waiting-board-pi.sh | bash
```

When prompted, enter your board URL, for example:

```text
http://192.168.1.50:4781/board
```

Or pass it directly:

```bash
bash install-waiting-board-pi.sh --url http://192.168.1.50:4781/board
```

What the script does:

1. Installs Chromium
2. Writes `/opt/workshopos/waiting-board-kiosk.sh`
3. Adds a desktop autostart entry so Chromium opens `/board` in kiosk mode after login
4. Enables graphical auto-login when GDM or LightDM is present
5. Disables screen blanking where possible

Then reboot:

```bash
sudo reboot
```

The Pi should land on the waiting board with ready / bench / parts / in-progress columns and ETAs — same idea as the original Repair OS TV board.

## Firewall

Allow **TCP 4781** from the Pi to the workshop server on the shop LAN only.
