# Workshop OS checklist

Status words: **implemented** (in this build), **tested** (automated or exercised here), **live-verified** (real account, hardware, or a clean Windows machine), **blocked** (cannot be completed in this environment).

Sandbox and simulated results are not live-verified.

## Packaging and architecture

| Requirement | Status |
| --- | --- |
| Windows 11 x64 desktop window, separate from a browser tab | Implemented. Electron shell with context isolation, sandbox, and no Node integration in the renderer. |
| NSIS installer and Start menu shortcut Workshop OS | Implemented. `npm run pack:win` produced `desktop/release/WorkshopOS-Setup.exe` (about 81 MB, NSIS, Windows x64). It is not code-signed. |
| Install, Start menu launch, upgrade, uninstall on a clean Windows machine | Blocked. The installer file was built on Linux. It has not been installed, launched, upgraded, or removed on Windows. |
| Shared backend and database for counter and bench | Implemented. Two signed-in sessions in the API test see the same job. |
| Linux Docker deployment | Implemented. `docker compose up -d --build`. Docker is not installed here, so the image was not booted. |
| Configurable server address | Implemented. Settings → Shop, per PC. |
| Secrets stay on the server | Implemented. Square, SMS, webhook, and database values are environment variables. The installer build does not embed them. |
| Windows protected storage and sign out | Implemented in the Electron main process via `safeStorage`. Browser preview states that it is not protected storage. Not live-verified on Windows. |
| No default owner password | Implemented and tested. A second setup returns 409. |
| Offline state blocks stock, payment, and signature completion | Implemented in the desktop UI. The banner stays up while `/health` fails, and those actions are not marked done without a server response. |
| AUD cents, Brisbane dates, server-side totals | Implemented and tested. |
| Public HTTPS only for customer links and the Square webhook | Implemented. `CUSTOMER_HOST` refuses every other path. |

## Jobs, stock, money, and bench

| Requirement | Status |
| --- | --- |
| Intake for phones, tablets, laptops, and desktops, including manual model entry | Implemented. No custom PC builds. |
| Optional IMEI and serial, accessories, damage, private photos | Implemented. |
| Job number and Code 128 label with no customer details | Implemented and tested. The PDF page is 62 × 29 mm and the decoded text contains the job number, not the phone. |
| Statuses, assignee, promised date, notes, next action, history | Implemented. The open jobs list hides collected and cancelled jobs. Search still finds them. |
| Trays, including B-04, cleared at handover with history kept | Implemented and tested. |
| Appointments and walk-ins on one Brisbane day, convert without double-counting | Implemented and tested. |
| Stock on hand, reserved, and available | Implemented and tested, including two jobs contending for the last unit. |
| Pricing priority and 10% default markup | Implemented and tested. Approved invoice stayed A$138.00 after the shop markup changed. |
| Receiving, counts, adjustments, returns, history, low stock | Implemented. Counts and partial receipts tested. |
| Supplier orders from a ticket, partial receipt allocation | Implemented and tested. A cancelled job received stock into available inventory. |
| Draft quote does not consume stock; approval reserves; fitting deducts; cancel releases | Implemented. Reserve, fit, and cancel covered by the acceptance test. |
| Presets, A$50 default labour, labour once, labour last | Implemented and tested on the iPhone 13 soft OLED quote: parts A$88.00, labour A$50.00, total A$138.00. |
| POS scan adds no labour unless a service is chosen | Implemented and tested. |
| Quote versions and fresh approval | Implemented. A newer issued quote blocks the Square amount. |
| Diagnostic credit, decline, and refund | Implemented and tested. A$30 paid diagnostic left A$108.00 for Square. Refunding it raised the balance by A$30.00. |
| Repair terms draft, legal-review gate, prescribed notice kept separate | Implemented and tested. Publish without confirmation returns 409. A technician cannot publish. |
| Browser signing link scoped to the job, single use, page clears after submit | Implemented and tested. |
| Square Terminal signature | Sandbox path implemented. Live Terminal signing stays off until account verification and a physical test. Not live-verified. |
| Queensland six-month review task only | Implemented and tested. Dispose and voluntary surrender return 409. |
| Repair timer, one active timer per technician | Implemented in the domain tests and the API. Overlap is rejected. |
| Checklists before ready for pickup | Implemented and tested on the four iPhone screen checks. |
| Warranty claim linked to the job | Implemented. |
| Handover before the tray is cleared | Implemented and tested. |
| Square checkout amount from the server, duplicate webhook ignored | Implemented and tested in sandbox. Live Square is blocked until credentials and a Terminal are available. |
| Manual terminal payment flagged for reconciliation | Implemented. |
| Refunds and store credit | Refunds implemented and tested. Store credit ledger implemented. |
| A4 PDF quotes and invoices | Implemented. PDF bytes are produced. Printing through a Windows driver is blocked without a printer. |
| USB keyboard-wedge scanning and manual entry | Implemented. The scan field and a global wedge listener both open a job number or send a SKU to the open ticket or POS. Not live-verified on a scanner. |
| Brother QL-800 29 × 62 mm and 29 × 90 mm labels | PDF geometry implemented. Physical measurement and scanning are blocked. |
| 3uTools attachment and device-test label | Implemented as a private attachment and a 62 × 30 mm PDF. |
| Customer search and history | Implemented. |
| SMS templates with duplicate suppression | Implemented. Without provider credentials the status is simulated, not delivered. Tested. |
| Roles and server-side permissions | Implemented and tested. Technician cannot view profit, publish terms, or refund. |
| Owner reports and separate expenses | Implemented. Labour treatment is stated on the report. |
| Refurbished handsets | Implemented under Inventory. |
| Backup and test restore | Implemented and tested against a throwaway database. The JSON copy covers customers, jobs, quotes, invoices, payments, stock, signatures, and terms. Attachment files remain in the data folder. |

## Acceptance scenario

The same iPhone 13 path was also walked in the staff window in a browser: terms published after the legal-review confirmation, tray B-04, A$88.00 part then A$50.00 labour last, A$138.00 total, A$30.00 diagnostic payment, sandbox checkout of A$108.00 labelled as sandbox, browser signature, ready-for-pickup queue with tray and balance, handover, and a POS sale with no labour. At a 1280px-wide window the three ticket columns fit without a horizontal scrollbar. That browser pass is not a Windows install, a live Square Terminal, or a label printer.

The iPhone 13 soft OLED path was run through the API test, not on a counter PC:

Booked, checked in, terms published after a legal-review confirmation, terms delivered, browser signature saved, label PDF checked, tray B-04, screen plus seal and adhesive scanned, one A$50.00 labour line last, total A$138.00, A$30.00 diagnostic payment applied, Square sandbox checkout A$108.00, duplicate confirm and duplicate webhook ignored, part fitted, post-repair checks passed, ready SMS simulated once, invoice PDF produced, handover recorded, tray cleared. A second session read the same job.

## Still needed before live verification

- A Windows 11 x64 PC to install `WorkshopOS-Setup.exe`, launch it from the Start menu, upgrade it, and uninstall it.
- Two of those PCs pointed at one server, to confirm the shared job on the desktop rather than only through the API.
- `SQUARE_ACCESS_TOKEN`, `SQUARE_LOCATION_ID`, `SQUARE_WEBHOOK_SECRET`, and `SQUARE_ENV=production`, plus a paired Square Terminal.
- An SMS provider URL, key, and sender ID.
- A public HTTPS hostname for customer links and the Square webhook.
- A Brother QL-800 with 29 × 62 mm and 29 × 90 mm labels, a USB barcode scanner, and an A4 printer.
- Queensland legal review before the owner publishes the repair terms.
