# Workshop OS v2 — features and how they work

Staff app is the **WinUI 3 Windows client**. Jobs, stock, and money live on the **API** (port **4781**). Customers use private browser links only.

## Connection and sign-in

- **Connect** — Use this PC (`127.0.0.1:4781`), Find on Wi‑Fi, recent servers, or type an address.
- **Setup wizard** — On an empty server: shop name → owner email/password → optional PIN → theme. No shipped password. Setup returns a session so you land on the shop floor immediately.
- **Sign-in** — Email + password, or PIN (tap your name). Owner adds staff in Settings → People.
- **Erase local accounts** — Single-PC / PGlite only; clears users and reopens setup.
- **Roles** — Owner, admin, counter, technician (server enforces permissions).

## Tickets (jobs) and repairs

- **New ticket** — Guided intake: scan → customer (reuse existing) → device type/make/model/IMEI/serial/damage/accessories → fault chips → promise date → intake mode → **priority** (normal / urgent / same day). Optional label + mark terms given on check-in.
- **One-key intake** — Scan IMEI/model sticker to fill fields and fault chips; returning customers are linked instead of duplicated; promise-day load warning if that Brisbane day is already full.
- **Tickets list** — Human status labels; priority and overdue badges; tray / promise / balance on ready; filters for checked in, diagnosing, approval, parts, in repair, ready, urgent, overdue; search number/name/phone/IMEI/tray.
- **Barcode wedge / shell search** — Scan or type; phone opens Customers, one job opens the ticket.
- **Ticket workspace** — Workflow stage + next action; advance status buttons; notes history + status timeline; tray/bay; priority and promise editors; checks; quote (issue / approve / **decline**); payments; ready; handover; warranty; customer links.
- **Workflow API** — `GET /api/jobs/:id/workflow` returns stage, allowed manual statuses, and suggested next actions.
- **Quotes tab** — Desk KPIs, searchable list, **Quick Quote** (estimate without a customer), and **New quote** formal tickets. Repair Catalogue & Pricing lives under Settings (owner/admin). See [QUOTE_SYSTEM.md](QUOTE_SYSTEM.md).
- **Quote** — Inventory search/scan, quality options, labour, discounts; Issue → Approve (reserves stock); verbal/portal acceptance; Quote PDF / SMS / email; payment summary + deposit; reissue. Print center maps printers per workstation.
- **Quote analytics** — Owner hub conversion stats + CSV export; public website enquiry API.

- **Integrations / API keys** — Owner/admin SMS provider keys (Generic HTTP or Twilio) and IMEI lookup API keys in Settings; new-ticket IMEI Lookup.
- **Services & prices** — Add/edit/delete repair services (labour $ + minutes); shop markup, default labour, GST, diagnostic fee.
- **Square Terminal** — Save Square token on the server, verify account, pair Terminal with a device code, refresh pairing, record physical test before live charges.
- **Print** — Print center + ticket actions for Brother job/test labels and A4 quote / invoice / receipt PDFs. Silent PDF print prefers SumatraPDF or Adobe (Edge alone is unreliable).
- **Ready + SMS** — Mark ready; send ready message (simulated without SMS credentials).
- **Handover** — Collector name + rehearsal checklist; clears tray.
- **Who’s next** — Strip on the shell: oldest walk-in and oldest ready job.
- **Waiting board** — Pi/TV opens `/board`, shows `WB-XXXX`; staff pair the code in the client; board then shows wait times for open jobs (no prices). Layouts: full, pickup-only, bench. Quiet hours dim the board and keep ready jobs only. See [WAITING_BOARD.md](WAITING_BOARD.md).
- **Public wait page** — `/w/:number` for QR/SMS (wait label only — no prices or customer name).
- **Calendar** — Day agenda of appointments + jobs due/ready; book, check in, cancel.
- **Tech board** — Workload by technician, unassigned bench jobs, assign a job to a tech.
- **Deposits / ETA SMS / photos / parts reorder / warranty reopen** — On the ticket workspace.
- **Bay / tray map** — Open jobs that have a tray location.

## Customers

- Search and add by name/phone from Customers (and shell phone search).
- **Merge** duplicate customers (owner/admin) from Customers.
- Full history (jobs, payments, credit, signatures) is on the API; WinUI focuses on lookup and intake.

## Inventory and parts

- Parts list with on-hand / reserved / available and bin.
- Low-stock signals in the inbox/shell.
- Owner hub CSV price-book import (sku, name, cost → shop markup sell).
- Deeper stock ledger, supplier orders, refurbished pipeline, and label PDFs exist on the API (and Electron preview).

## POS and payments

- **POS** — Scan barcodes into a cart; labour only if you choose a repair service; cash pay.
- **Trade-in / buy phone** — Customer, model, IMEI, grade, payout.
- **Job payments** — Diagnostic fee, cash, Square Terminal (sandbox without live tokens).
- Live Square needs production token, owner verify, and a recorded physical Terminal test. Webhooks need a public HTTPS host.

## Owner and reports

- Cash-up, dead stock, tech throughput, uncollected-goods calendar.
- Accounting CSV export (Xero/MYOB-friendly payment rows) from Owner hub.
- Failover JSON export for a second PC / USB stick.
- Cash drift alert and health strip (Square / SMS / backup / print queue).
- Profit and expenses are API/owner-level; labour is revenue, not a cost line.

## Settings

- Theme (system / light / dark), My PIN, connection + client version.
- People & roles (add staff, set role, activate/deactivate, role permission blurbs).
- API keys for SMS and IMEI; Square Terminal pairing; services & prices.
- Shop name/phone, repair terms draft/publish (Queensland legal-review checkbox; prescribed refurbished-goods notice is fixed by law).
- Editable SMS templates (`quote`, `parts_delay`, `eta_update`, `ready`) with `{{shop}}`, `{{wait}}`, etc.
- Fault chips for New ticket (comma-separated list).

## Customer-facing links

- **Signing** `/c/:token` — Intake / quote / pickup; sign or approve/decline; single-use.
- **Status** `/s/:token` — Status, next step, ETA, photos — never prices.
- **Portal** `/p/:token` — Phone link for quote approve + deposit confirmation (longer lived).
- **Customer display** `/d/:token` — Counter tablet / secondary screen for one job: quote review, totals, payment status, terms + signature. Short-lived (~15 min); staff open/clear from Quote builder or ticket Payments. No staff UI, wholesale costs, other customers, or admin controls. Cleared when signed or when staff finishes.
- Prefer HTTPS for SMS links (`CUSTOMER_HOST` can lock customer routes to that host).

## Notifications and ops

- Bell + Windows toast + sounds for ready, walk-ins, low stock, server offline, etc.
- Offline queue for notes, tray moves, and checks; payments and stock need a live server.
- Print queue with retry for Brother labels.
- Morning/evening shift checklists.
- Walk-in queue → convert to job or dismiss.

## Not in this project

Public website and public phone/repair estimators.
