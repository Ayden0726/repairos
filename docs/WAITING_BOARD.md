# Waiting board (TV / Raspberry Pi)

Public shop-floor display at **`/board`** on the workshop API (port **4781**). No prices. Shows job number, device, and **wait times** for open jobs after you pair it.

## Pairing flow

1. Open `http://SERVER:4781/board` on the Pi / TV (or install the kiosk script below).
2. The board shows a pairing code like **`WB-XXXX`**.
3. On a staff PC, open **Waiting board** in Workshop OS.
4. Enter the code → **Pair board**.
5. The Pi unlocks within a few seconds and shows wait times (Ready now, Due today, ~2 days, Parts Fri, On the bench, …).

Unpair from the same Waiting board page if you need a fresh code.

## Raspberry Pi (Ubuntu) — auto-start after install

```bash
curl -fsSL https://raw.githubusercontent.com/Ayden0726/repairos/main/scripts/install-waiting-board-pi.sh | bash
```

When prompted, enter:

```text
http://192.168.1.50:4781/board
```

Or:

```bash
bash install-waiting-board-pi.sh --url http://192.168.1.50:4781/board
```

Then reboot. The Pi opens Chromium kiosk on `/board`, shows **WB-XXXX**, and waits for you to pair it from the client.

## Firewall

Allow **TCP 4781** from the Pi to the workshop server on the shop LAN only.
