# Workshop OS

Workshop OS is the counter, bench, inventory, and point-of-sale application for TechBench NQ in Townsville. Staff use a Windows desktop window. Counter and bench computers share one server and one database. A customer can open a private link to read a document, sign it, approve a quote, or see their own repair.

The public website, the public repair estimator, and the public phone-selling estimator are not part of this project.

## Native Windows client (WinUI 3)

The staff app for counter and bench PCs is a native **WinUI 3** Windows 11 x64 app under `apps/windows-client`. It talks to the shared workshop API. It is not a browser and not Electron.

### Notifications

The WinUI client shows a **bell** with unread count, animated in-app toasts, and a tray tip. When the Workshop OS window is not the focused / full-screen foreground app, it also raises a Windows toast for ready jobs, walk-ins, low stock, and server offline.

### Shop features in the client

- Waiting board (also at `/board` on the server for a TV)
- Walk-in queue → convert to job
- Customer lookup by phone from the top search box
- Ready-for-pickup SMS with balance owing
- Trade-in / buy phone on POS
- Parts ETA on the ticket, fault presets, bay/tray map
- Owner hub: cash-up, dead stock, tech throughput, uncollected calendar, CSV price-book import
- Warranty claim from a job, Brother label print via the system printer, barcode wedge scanning
- One-key intake (IMEI/model scan + fault chips + promise-load warning + queued label)
- Pinned “who’s next” strip, sound cues, server health (backup / SMS / Square / print queue)
- Customer status link at `/s/:token` (no prices), quote expiry + reissue, contribution margin + plain-English quote explain
- Model knowledge cards, parts conflict warnings, handover rehearsal checklist
- Mid-day cash drift alert, editable SMS templates, morning/evening shift checklists
- Print queue with retry, failover JSON export for a second PC / USB stick

Build it on a Windows 11 PC with Visual Studio 2022 (.NET desktop + Windows App SDK) and .NET 8:

```powershell
.\scripts\build-windows-client.ps1
```

That publishes `packaging\out\client\WorkshopOS.Client.exe`, a zip under `packaging\dist\`, and `WorkshopOS-Setup-2.0.0.exe` when Inno Setup 6 is installed.

An Electron shell under `desktop/` remains as an optional web-based preview. Prefer the WinUI client for shop PCs.

## Money and time

Amounts are integer cents. The server calculates selling prices, GST, and balances. Customer prices are GST-inclusive when the shop is GST registered: an A$80 part with a 10% markup is A$88, then A$50 labour, then A$138 total. GST included in A$138 is A$12.55. Dates and the daily schedule use Australia/Brisbane. The screen shows dates as dd/mm/yyyy.

Labour on a repair quote is added once per repair task and is always the last line before the totals. A standalone sale adds labour only when staff choose a repair service. Labour is included in job revenue and is not deducted as a cost. Gross profit is that revenue minus the supplier cost of parts actually fitted. Bench time is reported beside the result. Business expenses are kept separate.

## First account and sign-in

There is **no shipped account and no default password**. A brand-new server has zero users. **Use this PC** connects to `http://127.0.0.1:4781` and opens the **setup wizard** (shop → owner email/password → optional PIN → theme). That owner publishes repair terms, changes pricing, and opens reports. After the first account exists, setup is closed.

If this PC already has leftover local accounts from testing, **Use this PC** offers **Erase local accounts and open setup wizard** (single-PC / PGlite only — not Docker Postgres unless `ALLOW_LOCAL_RESET=1`).

Sign-in supports:

- **Email + password** (always)
- **PIN** — tap your name, enter 4–6 digits (set in Settings → My PIN)

“Those details do not match an active account” means that email is not an active user on the connected server, or the password is wrong. New staff cannot self-register; the owner adds them in **Settings → People**.

If you are locked out of a **local** PGlite database, stop the API and run:

```bash
node scripts/reset-owner.mjs
# or: node scripts/reset-owner.mjs ./data/pglite
```

Then sign in with the printed email and password `WorkshopOS-Reset-2026`, and set a new password/PIN in Settings.

## Install on Windows (counter and bench PCs)

1. Run a workshop server once (see below). Every PC points at that same address.
2. On a Windows 11 build PC:

```powershell
cd $env:USERPROFILE
origin repo clone ayden-meyer/workshop-os
cd workshop-os
powershell -ExecutionPolicy Bypass -File .\scripts\build-windows-client.ps1
```

3. Copy `packaging\dist\WorkshopOS-Setup-2.0.0.exe` (or the zip) to each counter and bench PC and install.
4. Open **Workshop OS**, connect to the server, then finish the setup wizard or sign in (PIN or email). Choose light or dark in Settings → Appearance.

### Offline cache and auto-sync

The WinUI client talks to your workshop server on the LAN. It does not need the public internet.

If the server drops: recent screens come from a local cache; notes, tray moves, and checks queue locally and sync when the server answers again. Payments, Square, SMS, quotes, POS, and handover need a live server.

## Install the workshop server

The Windows app is the staff window only. Jobs, stock, and payments live on the server. Without a server address that answers, sign-in cannot finish.

### Option A — One PC (counter PC also hosts the API)

On that Windows or Linux machine, in the repo:

```bash
npm install
npm run dev
```

The API listens on **port 4781**. Without `DATABASE_URL` it stores data under `./data/pglite`. Other PCs on Wi‑Fi use `http://<this-pc-lan-ip>:4781`.

Leave that terminal running, or install Node as a Windows service / `pm2` if you want it always on.

### Option B — Shared Linux box or NAS (recommended for more than one counter)

1. Copy the repo onto the server (or clone with Origin).
2. Copy `.env.example` to `.env`, set a long `POSTGRES_PASSWORD`, and do not commit `.env`.
3. Start:

```bash
docker compose up -d --build
```

4. Confirm `http://<server-ip>:4781/health` returns `"ok": true`.
5. On each Windows PC, open Workshop OS → enter `http://<server-ip>:4781` (or use Find on this Wi‑Fi).
6. First PC through setup creates the owner; other PCs only sign in.

Firewall: allow **TCP 4781** from the shop LAN only. Keep Square and SMS secrets in `.env` on the server — never in the Windows installer.

`CUSTOMER_HOST` is optional. When it is set, that hostname serves only `/c/:token`, `/api/webhooks/square`, and `/health`. Staff screens and the database are not on that host. Use a hosted HTTPS endpoint, or an outbound tunnel from the workshop, so Square webhooks and customer links work behind Starlink CGNAT without opening an inbound port.

## Square and SMS

With no Square token, checkouts and signatures stay in sandbox. The screen says when a result is sandbox. Sandbox confirmation is not a live charge and not a signature from the physical Terminal.

Live Terminal payment and the Square `SIGNATURE` action turn on only when all of these are true: `SQUARE_ACCESS_TOKEN` is set, `SQUARE_ENV=production`, the owner has verified the account from Settings → Square, and the owner has recorded a test on the physical Terminal.

SMS without `SMS_API_URL` and `SMS_API_KEY` is saved as simulated. It is not delivered. Customer links in SMS require `https`.

## Labels

Job, bin, part, and accessory labels are 62 × 29 mm, which is the Brother QL-800 29 × 62 mm die (DK-11209) turned so the roll feeds the 62 mm side. Refurbished stock labels are 90 × 29 mm. A short device-test label for 62 mm continuous stock is 62 × 30 mm. Each label carries a Code 128 of the job number or SKU and no customer name, phone, or IMEI. Measure a printed label and scan it on the QL-800 before relying on the size. That hardware check has not been done.

## Repair terms

Settings → Repair Terms is owner-only. The shipped text is a draft for Queensland legal review. Publishing requires the owner to confirm that review. The prescribed notice from regulation 91(2) of the Competition and Consumer Regulations 2010 is shown separately and is not editable:

> Goods presented for repair may be replaced by refurbished goods of the same type rather than being repaired. Refurbished parts may be used to repair the goods.

Reaching the six-month review date after a formal uncollected-goods notice creates an owner task only. The app does not erase, recycle, dismantle, sell, or move the device into stock. Voluntary surrender stays disabled until the wording and process have been legally reviewed.
