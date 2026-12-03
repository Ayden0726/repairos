# Changelog

## 3.0.0 — Foundation (2026-12-04)

- **Workshop OS 3.0** integrated overhaul (in progress — see `docs/WOS3_IMPLEMENTATION_CHECKLIST.md`).
- **Design system:** charcoal dark theme (#10151C / #19212B) with accent #F08460; shared WorkshopStyles.
- **Navigation:** categorised collapsible sidebar (Main / Business / System).
- **Employees v3:** personal accounts, temporary passwords, forced setup, reset password/PIN APIs + tests.
- **Security:** portal deposits no longer auto-confirm; pending staff confirmation; DPAPI-protected access tokens; login Enter-to-submit + busy guard.
- **Quotes:** dedicated `QuoteBuilderViewModel`; diagnostic fee from settings (not hardcoded A$30).
- **Customer display:** short-lived `/d/:token` counter tablet view (quote, totals, payment status, terms/sign); staff open/clear from Quote builder and Payments; no wholesale or staff UI.
- **Operating modes:** `/api/business-mode` for home / small / retail / multi-location module toggles.

## 2.4.0 — Quote Desk (2026-12-03)

- **Quote desk:** dashboard-first Quotes page with KPI filters, search, and per-quote actions (open builder, issue, print, SMS, email, duplicate, archive).
- **Quote builder:** dedicated two-column builder (parts/labour left, sticky summary + Issue / Approve / communications / payments right).
- **Quick estimate:** anonymous pricing with quality alternatives; convert to formal draft without re-entering device/repair.
- **Duplicate quote:** `POST /api/quotes/:id/duplicate` copies customer, device, and lines into a new draft.
- **Accent colour:** configurable in Settings (this PC + quote PDF document accent).
- **Deck data:** quotes list includes fault, created/issued timestamps, and expired status when past expiry.

## 2.3.0 — Counter Pack (2026-12-03)

- **Tray audit:** start/scan/finish on Bay map; missing trays listed.
- **Loyalty / credit:** counter issue store credit, adjust loyalty points, convert pts → credit.
- **Roster:** today’s counter vs bench stations on Tech board.
- **Marketplace drafts:** Facebook / eBay copy text from Refurb stock.
- **PO labels:** batch queue part barcode labels after receive.
- **Quote chase:** Owner hub SMS pass for expired issued quotes.
- **Buy-back wizard:** grade A–D + retail guide → suggested payout on POS.

## 2.2.0 — Shop Floor Pack (2026-12-03)

- **Print:** Sumatra/Adobe health line in Print center; background queue still never opens PDF viewers.
- **Parts / PO:** supplier board with receive/put-away on Parts ETA and tickets.
- **Collection:** configurable auto SMS nudges + Owner hub “Run collection nudges”.
- **Family visits:** link multiple devices for one customer visit at intake or on the ticket.
- **Photos:** shop rule to require handover photo before Mark ready.
- **Refurb:** ageing bands, floor-ready list, list-price drop with history.
- **Timers:** start/pause/resume/stop on the ticket workspace.
- **Backup:** restore-test latest from Owner hub; scheduled backup unchanged.
- **Client updates:** Settings compares client vs server `/api/client-update`.

## 2.1.0 — TechBench NQ (2026-12-03)

- **Intake:** powers-on / unable-to-test, access instructions (no PINs), written notice delivery with saved wording, printable notices PDF.
- **Quotes:** version approval ledger; fresh approval when price/scope changes; labour after parts unchanged.
- **Collection:** Ready for Collection queue with ready date, attempts, next follow-up; owner review notes; never auto-dispose.
- **Refurb stock:** individual units, IMEI uniqueness, seller PII scrubbing, holds, QC checklist, packaging inserts, device cards, listing text.
- **POS:** sell exact unit via linked barcode; idempotent sold marking; returns to review before re-list.
- **Profit:** acquisition/parts/labour/packaging/fees; owner dashboard (AUD, Australia/Brisbane, GST-aware).
- **Settings:** notice templates + refurb holding rules (owner setup markers).
- **Permissions:** `refurb.seller.view`, `notices.manage`.
- API / client version `2.1.0`.

## 2.0.23 — Print Path (2026-12-02)

- **Printing:** PDF jobs try SumatraPDF → Adobe Reader → shell `print`/`printto`; clear error + open PDF if all fail (Edge alone often marks done but never prints).
- Prefer print dialogue always honoured when ticked (not only when printer blank).
- Invoice / receipt queue kinds map to InvoicePrinter / ReceiptPrinter instead of always QuotePrinter.
- API / client version `2.0.23`.

## 2.0.22 — Quote Complete (2026-12-02)

- **Documents:** editable quote document settings; richer A4 PDF with options and acceptance block.
- **Printing:** per-workstation printer map; Windows `print`/`printto`; print history.
- **Options:** seed Soft/Hard OLED style alternatives on a quote; select one before approve.
- **Approvals:** acceptance recording; portal approve always reserves stock via `approveQuote`.
- **Comms / payments:** quote email templates (simulated); payment summary + suggested deposit; Square invoice path unchanged.
- **Analytics:** owner quote report + CSV; public quote enquiries; repair bundles.
- API / client version `2.0.22`.

## 2.0.21 — Quote Engine (2026-12-02)

- **Repair catalogue:** DB-backed repair types, part qualities, and device labour overrides with owner Settings UI.
- **Pricing engine:** shared markup + labour resolution for Quick Quote and preview (`$180 + 10% = $198` + labour).
- **Quote desk:** KPI cards, search, Quick Quote (no customer), formal New Quote, convert estimate → formal.
- **Public API prep:** `/api/public/repair-catalogue` without costs or suppliers.
- API / client version `2.0.21`.

## 2.0.20 — Smart SKU (2026-12-02)

- **Inventory:** blank SKU auto-builds from the name — model + part + variant (e.g. iPhone 15 Pro soft OLED screen → `IP15PSCRSO`). Duplicates get a numeric suffix.
- API / client version `2.0.20`.

## 2.0.19 — Part Markup (2026-12-01)

- **Inventory:** enter buy price and a markup % (e.g. 50 → sell = buy × 1.5). Blank markup uses shop markup from Settings. Optional sell $ override still works.
- Inventory list shows buy, computed sell, and which markup applied.
- API / client version `2.0.19`.

## 2.0.18 — Null Safe (2026-12-01)

- **API:** optional string fields accept `null` from the Windows client (tickets, inventory, settings).
- **Client:** omit null optional fields when calling the API.
- Fixes `Expected string, received null` on check-in and add part.
- API / client version `2.0.18`.

Named Workshop OS **v2** releases. Each update has a version number and a short codename so you can pick a GitHub Release, install that pair of client + server builds, and compare or roll back.

## 2.0.17 — Quote Desk (2026-12-01)

- **Proper quotes:** New quotes are floor tickets (diagnosing + draft quote), not soft/off-floor quotes. Same Issue → Approve → PDF flow, clearer copy.
- **Home:** New Ticket button restored; visual week calendar strip with bookings and due counts.
- **Inventory:** Fresh shops start with no sample parts. SKUs auto-generate (`P-…`) when left blank; search by SKU/name/model/supplier for cost and sell prices.
- **Quote desk:** Search inventory prices on the ticket (or scan barcode), then labour, Issue, Approve.
- API / client version `2.0.17`.

## 2.0.16 — Ops Complete (2026-11-30)

- **SMS polish:** health + recent status labels (sent / failed / simulated) on Owner hub and tickets.
- **Auto uncollected ladder:** hourly day 3/7/14 SMS with quiet hours + per-ticket opt-out.
- **Supplier POs:** printable PO PDF per order + expected-today digest on Parts ETA.
- **Commission sheet:** jobs × rate for staff on Owner hub.
- **Customer portal:** phone link to approve quote and confirm deposit (`/p/...`).
- **Scheduled backup:** auto backup + optional USB/folder copy + restore-test.
- **Multi-shop depth:** per-shop stock/staff summary on Owner hub.
- **Part RMA:** DOA returns with credit/replace/reject.
- **Weekly revenue:** by brand and fault type.
- **Training:** Home tour + seed demo shop.
- API / client version `2.0.16`.

## 2.0.15 — Bench Pack (2026-11-30)

- **Express lanes:** Screen / Battery / Liquid one-tap intake with focused tests + quote template.
- **Parts ETA board:** open supplier orders and ticket ETAs; SMS when parts land.
- **Tech handoffs:** leave notes for the next shift with acknowledge.
- **Uncollected ladder:** day 3 / 7 / 14 SMS plus storage-fee flag on pickup.
- **Counter scripts:** objection cards on Shift (deposit, timing, data, OEM, warranty).
- **Photo compare:** intake vs handover lists on the ticket before sign-off.
- **Referral source:** track on book-in; weekly owner report.
- **Trade-in → stock:** convert graded buybacks into inventory SKUs.
- **Multi-shop day sheet:** Home aggregates open / ready / due per shop site.
- API / client version `2.0.15`.

## 2.0.14 — Floor Ops (2026-11-30)

- **Check-in pack:** one action for terms + customer SMS + label.
- **Quote templates:** brand/model/fault templates that attach parts/labour.
- **Pickup queue:** ready list with SMS nudge, called, and voicemail logging.
- **Warranty window:** days remaining after handover; fitted parts listed.
- **PIN lock:** lock the counter PC and unlock with another staff PIN.
- **Till count:** compare counted cash/card to expected payments.
- **Extras:** bench sticky notes, customer history on ticket, lost & found trays, past-promise nudges on Home.
- API / client version `2.0.14`.

## 2.0.13 — Intake Desk (2026-11-30)

- **Book-in:** brand → model dropdowns (large phone/tablet catalog), required intake photos, pre-repair OK/Fail/N/A function tests.
- **Quotes:** brand/model on soft quotes, attach parts + labour for real costs, print PDF from the quotes list, AU labour guide ranges.
- **Inventory:** Add part is a button/dialog (no always-on form).
- **Home:** Good morning / afternoon / evening greeting with the signed-in name.
- API / client version `2.0.13`.

## 2.0.12 — Counter Hub (2026-11-29)

- **Home:** calendar, open jobs, ready pickup, reminders (overdue / low stock / quotes / parts ETA), quick actions.
- **Tickets:** clearer brief description, tick-box checklists with templates, soft-quote convert to floor ticket.
- **Quotes:** soft quotes off the board, expiry days, customer approve link, optional deposit on convert.
- **Inventory:** add/edit/receive/count, by-device filter, low stock, stocktake, suppliers, labels, dead stock.
- API / client version `2.0.12`.

## 2.0.11 — Floor Flow (2026-11-28)

- **Counter:** deposits (cash/card/transfer), ETA + parts-delay SMS, intake photo attach, appointment calendar, editable fault chips.
- **Bench:** tech workload board with assign, parts reorder from the ticket, tray/job label print, warranty reopen from collected.
- **Board:** layout URLs (full / pickup / bench), quiet hours (ready-only + banner), public wait page `/w/:number` for QR/SMS.
- **Ops:** customer merge, accounting CSV export, shell experience brief tip, offline note queue clarity.
- API / client version `2.0.11`.

## 2.0.10 — Board Pair (2026-11-28)

- **Waiting board pairing:** `/board` shows `WB-XXXX` until staff enter the code in the client; then the Pi shows wait times for open jobs.
- **Wait labels:** Ready now, Due today/tomorrow, ~N days, Parts ETA, On the bench, Awaiting approval.
- **API:** board display table + pair/revoke/session endpoints; staff `/api/board` requires sign-in.
- API / client version `2.0.10`.

## 2.0.9 — Floor Board (2026-11-28)

- **Quotes side tab** on WinUI and Electron: deck of draft/issued/approved quotes; open a ticket to edit.
- **People & roles:** role summaries + permissions catalogue (`GET /api/roles`); set role, activate/deactivate staff from Settings.
- **API keys** section clarified for SMS and IMEI provider keys.
- **Waiting board:** ETA-rich `/board` HTML; Raspberry Pi Ubuntu kiosk install that auto-opens the board on boot (`scripts/install-waiting-board-pi.sh`).
- API / client version `2.0.9`.

## 2.0.8 — Shop Hardware (2026-11-28)

- **Square Terminal:** save access token / location / environment in Settings; verify account; pair with a real Square device code; refresh pairing; list devices; owner physical test gate for live charges.
- **Print center:** nav page to queue job/test labels, quote, invoice, receipt; queue retry/cancel; ticket print buttons for labels + invoice/receipt PDFs.
- **API:** `PUT /api/settings/integrations/square`, `POST /api/square/pair/refresh`, `GET /api/jobs/:id/receipt.pdf`.
- API / client version `2.0.8`.

## 2.0.7 — Counter Keys (2026-11-28)

- **Integrations:** Settings for SMS (Generic HTTP or Twilio) and IMEI lookup API keys; keys stored on the server and masked when read; SMS send uses saved keys (env still works as fallback).
- **IMEI lookup:** `POST /api/imei/lookup` + New ticket **Lookup** fills make/model when configured.
- **Services & prices:** add/edit/delete repair services; WinUI Settings also saves markup, default labour, GST, diagnostic fee.
- Admin can manage pricing alongside the owner.
- API / client version `2.0.7`.

## 2.0.6 — Quote Bench (2026-11-28)

- **Quoting restored on WinUI:** labour chooser, authorised labour, draft line remove/+1 qty, discount, summary (parts/labour/discount/GST/total), expiry/status, Quote PDF + Quote SMS, reissue.
- **API:** `DELETE` / `PATCH` draft quote lines; scan `409` returns `labour_required` choices for the client.
- **Electron ticket:** discount form, remove line, labour prices from the API payload.
- API / client version `2.0.6`.

## 2.0.5 — Ticket Deck (2026-11-28)

- **New ticket intake overhaul:** scan → customer reuse → device type/make/model/IMEI/serial/damage/accessories → fault chips → promise date picker → intake mode → priority; client-side required-field checks; optional terms-on-check-in.
- **Ticketing overhaul:** list shows human status, priority, overdue, tray, promise, balance; more filters; ticket workspace adds workflow stage, status advance, notes history, timeline, decline quote, priority/promise editors.
- **New:** job `priority` (`normal` / `urgent` / `same_day`), `GET /api/jobs/:id/workflow`, `POST /api/jobs/:id/priority`.
- API / client version `2.0.5`.

## 2.0.4 — Clean Start (2026-11-28)

- **Pairing on install/start:** API startup banner and Linux `get-workshopos.sh` print the `WOS-XXXX` pairing code; `/health` exposes `pairingCode` + `features.erase`.
- **Erase without “API too old”:** client tries `/api/setup/erase` (and legacy paths); if the local API is outdated, it wipes `data\pglite` instead of failing with a red “too old” message.
- **Stable Windows start:** `start-server-windows.ps1` uses `npm run start` and tells you where the pairing code appears.
- API / client version `2.0.4`.

## 2.0.3 — Open Floor (2026-11-28)

- **Erase from client:** `POST /api/setup/erase` (and legacy reset paths) wipe accounts so the setup wizard can run; owner can also erase from Settings. Fixes the “missing erase / Not found” connect-screen error when the API is current.
- **Pairing codes:** `WOS-XXXX` via `/api/discovery` and `/connect`; WinUI can pair by code on Wi-Fi; Settings shows/regenerates the code.
- **Not locked to one business:** default shop name is “Workshop”; TechBench NQ removed from client defaults, labels, installer publisher, and connect labels.
- API / client version `2.0.3`.

## 2.0.2 — Shop Ready (2026-11-28)

- **One-command Linux install:** `curl …/get-workshopos.sh | bash` installs Git/Docker, clones, writes `.env`, starts Postgres + API on **4781** (same idea as original Repair OS).
- **Ops scripts:** `restart-workshopos.sh`, `install-server.sh`, Windows `start-server-windows.ps1`.
- **Build Setup.exe:** `scripts/build-setup.ps1` (one command). Full pack: `scripts/build-release.ps1`.
- **GitHub:** sync scripts + docs for [Ayden0726/repairos](https://github.com/Ayden0726/repairos); PowerShell scripts fixed for Windows PowerShell 5.1.
- **Docker polish:** Postgres + API healthchecks, `restart: unless-stopped`, `tsx` in production image.
- API / client version `2.0.2`.

## 2.0.1 — Fresh Bench (2026-11-26)

- **Sign-in / first run:** setup wizard creates the owner and returns a session immediately (no second login hop). Clearer “server not running” guidance pointing at `scripts/start-server-windows.ps1` (installs Node LTS when missing).
- **Windows server start:** `start-server-windows.ps1` / `install-server-windows.ps1` so counter PCs can run the API without guessing npm/Docker.
- **Client + server packaging:** versioned WinUI zip/installer and portable server tarball/zip, matching the old Repair OS release style.
- **Named releases:** `VERSION.json` + CHANGELOG codenames; `scripts/bump-version.ps1` and `scripts/rebuild-client-2.0.1.ps1`; GitHub Actions CI + tagged Release workflow.
- **Docs:** README and install/release guides rewritten for Workshop OS v2 on this repo.
- Health/version endpoints expose `version` + `codename` for compare/rollback.
- API / client version `2.0.1`.

## 2.0.0 — Workshop OS v2 baseline

- Native WinUI 3 Windows client (replaces Electron as the shop floor UI).
- Fastify API on port **4781** with PGlite (single PC) or Postgres (Docker).
- First-run setup wizard, PIN login, light/dark theme, local account erase for single-PC installs.
- Continues the TechBench NQ workshop line after Repair OS / WorkshopOS **1.2.x**.
