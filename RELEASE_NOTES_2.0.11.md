# 2.0.11 — Floor Flow

Counter, bench, waiting board, and ops polish for the shop floor.

API / client version `2.0.11`.

## Install

- **Windows client:** `WorkshopOS-Setup-2.0.11.exe` (this release) — install, then connect with **Use this PC**, a pairing code, or Find on Wi‑Fi.
- **Linux server:**  
  `curl -fsSL https://raw.githubusercontent.com/Ayden0726/repairos/main/scripts/get-workshopos.sh | bash`
- **Waiting board (Pi):** open `/board`, enter the `WB-XXXX` code in the client’s Waiting board page.

## Highlights

### Counter
- Deposits (cash / card / transfer) on the ticket
- ETA update SMS + parts-delay SMS (templates in Settings)
- Intake photo attach on the ticket
- Appointment calendar (book / check in / cancel)
- Editable fault chips for New ticket

### Bench
- Tech board with workload + assign
- Parts reorder from the ticket
- Warranty reopen from a collected job
- Tray / job label print

### Waiting board
- Layout URLs: full, pickup-only, bench & parts
- Quiet hours (ready-only + banner after close)
- Public wait page `/w/:number` for QR / SMS (no prices)

### Ops
- Customer merge (owner/admin)
- Accounting CSV export from Owner hub
- Shell experience brief tip
- Clearer offline note queue messaging

## Docs

- [Changelog](CHANGELOG.md)
- [Features](docs/FEATURES.md)
- [Waiting board / Pi](docs/WAITING_BOARD.md)
