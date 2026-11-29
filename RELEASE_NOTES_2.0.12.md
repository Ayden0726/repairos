# Workshop OS 2.0.12 — Counter Hub

## What’s new

### Home
- New **Home** landing page: today’s calendar, open jobs, ready-for-pickup, and reminders (overdue, low stock, quotes waiting, parts ETA).
- Quick actions: new ticket, soft quote, walk-in, book appointment.

### Tickets
- Clearer intake copy with a short “brief description”.
- Intake photos on the ticket (gallery labels).
- **Tick-box test checklist** with templates (general / screen / battery / liquid) and custom items.
- Checklist usable anytime — not only after quote approve.

### Quotes → ticket
- **Soft quotes** stay off the floor board until you convert them.
- Customer **approve link** (signing link for quote).
- Quote expiry days on create.
- **Convert to ticket** with optional deposit.

### Inventory
- Add / edit parts (SKU, barcode, cost, sell, bin, reorder, supplier, models).
- Receive + count from the list.
- Filter by device/model and low-stock only.
- Stocktake session (count → apply).
- Supplier contacts, part label PDF, dead-stock report.

## Build on Windows

```powershell
cd $HOME\repairos
git pull origin main
powershell -ExecutionPolicy Bypass -File .\scripts\do-everything.ps1
```

Or client only:

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\rebuild-client-2.0.12.ps1
```
