# Hardware & printing setup

Workshop OS supports common workshop peripherals. **Support is not claimed as verified** for a specific printer/scanner model unless tested on that hardware.

## Supported categories

| Device | Typical use | Notes |
| --- | --- | --- |
| A4 printer | Quotes, invoices, intake forms | PDF via system print dialog or default printer |
| Thermal receipt printer | POS / pickup receipts | Configure paper width in Hardware & Printing settings |
| Label printer | Repair labels, inventory / bin labels | Barcode payloads use Workshop job/part formats |
| USB barcode scanner | Keyboard-wedge | Client `BarcodeWedge` distinguishes rapid scan bursts |
| Square Terminal | Card payments | Pair per workstation; never simulate confirmed payments in production |
| Customer display / tablet | Quote review, signature | Staff: **Open customer display** on Quote builder or Payments → `/d/:token` (≈15 min). Clear when done. No staff UI |
| Signature tablet / touchscreen | Terms acceptance | Stored with terms version |

## Workstation profiles

Register each PC (front counter, repair bench, inventory, owner, kiosk) with:

- Name and assigned location
- Default landing screen
- Printer defaults
- Scanner settings
- Square Terminal device id (if any)
- Inactivity lock timeout
- Touchscreen density preferences

Workstation profiles **never** grant extra employee permissions. Switching accounts must clear previous employee UI state.

## Barcode scanning

1. Focus is not required for wedge scanners when the shell barcode service is active.
2. Scanning a repair label opens the ticket; scanning a product in POS adds a line; scanning during pickup opens handover.
3. Scans alone must not charge customers, deduct stock, or release devices.

## Square Terminal

1. Owner connects Square OAuth / access token in Settings → Payments.
2. Pair terminal to the workstation profile.
3. Checkout shows pending → processing → confirmed/failed/cancelled from provider state only.
4. Use sandbox credentials for training mode and automated tests.

## Test printing

Use **Hardware & Printing → Test print** for each configured printer. Reprint from document history when a job fails mid-print.

## Unverified in this environment

Physical printers, scanners, Square Terminals, and signature pads were **not** exercised on attached hardware in the cloud build environment. Validate on TechBench NQ workstations before go-live.
