# Workshop OS

Workshop OS is the counter, bench, inventory, and point-of-sale application for TechBench NQ in Townsville. Staff use a Windows desktop window. Counter and bench computers share one server and one database. A customer can open a private link to read a document, sign it, approve a quote, or see their own repair.

The public website, the public repair estimator, and the public phone-selling estimator are not part of this project.

## Why this is an Electron app

The approved counter layout is a web interface. This project did not already contain a Windows desktop client. Electron with TypeScript reuses that interface in its own window, with context isolation, a sandboxed renderer, and no Node.js in the page. Printing and the saved sign-in are the only native actions exposed.

An older Workshop OS client written with WinUI exists in a separate project. It was not used here. It cannot be built on this environment, and its navigation and custom PC-build work are outside this brief.

## Money and time

Amounts are integer cents. The server calculates selling prices, GST, and balances. Customer prices are GST-inclusive when the shop is GST registered: an A$80 part with a 10% markup is A$88, then A$50 labour, then A$138 total. GST included in A$138 is A$12.55. Dates and the daily schedule use Australia/Brisbane. The screen shows dates as dd/mm/yyyy.

Labour on a repair quote is added once per repair task and is always the last line before the totals. A standalone sale adds labour only when staff choose a repair service. Labour is included in job revenue and is not deducted as a cost. Gross profit is that revenue minus the supplier cost of parts actually fitted. Bench time is reported beside the result. Business expenses are kept separate.

## First account

There is no default password. The first person to open the app creates the owner account. That account publishes repair terms, changes pricing, and opens reports. After that, setup is closed.

## Install on Windows (counter and bench PCs)

Workshop OS is a real Windows 11 x64 desktop app. Staff open it from the Start menu. It is not a browser bookmark.

### Build the client

On a Windows 11 PC with Node.js 22, from the repo root in PowerShell:

```powershell
.\scripts\build-windows-client.ps1
```

That installs dependencies and writes `desktop\release\WorkshopOS-Setup.exe`.

Same thing as a one-liner:

```powershell
npm install; npm run pack:win
```

### Install and first sign-in

1. Run a workshop server once (see below). Every PC points at that same address.
2. Copy `desktop\release\WorkshopOS-Setup.exe` to each counter and bench PC.
3. Run the installer. A **Workshop OS** Start menu shortcut and desktop shortcut are created.
4. Open Workshop OS. If the server is not on this PC, enter its address on the sign-in screen (for example `http://192.168.1.10:4781`), then create the owner account or sign in.
5. Sign-in is stored with Windows protected storage (`safeStorage`). Upgrade by running a newer installer. Uninstall from Windows Settings → Apps.

The build is not code-signed yet, so SmartScreen will warn the first time. Choose More info → Run anyway until a signing certificate is added.

### Offline cache and auto-sync

The installed client does not need the public internet. It talks to your workshop server on the LAN.

If that server (or the network) drops:

- Jobs, customers, and other screens you already opened are shown from a local cache on that PC.
- Notes, tray moves, checks, and timer actions are saved into a local outbox.
- When the server answers again, the outbox is sent automatically. The banner shows Offline, Syncing, or any sync error.

Payments, Square, SMS, quotes, POS, fitting parts, and handover still need a live server so stock and money stay correct.

## Run the workshop server

The Windows app is the staff window only. Jobs, stock, and payments live on the server. Without a server address that answers, sign-in cannot finish.

### Local API for one PC

```bash
npm install
npm run dev
```

The API listens on port 4781. Without `DATABASE_URL` it stores data in a local Postgres-compatible file under `data/`.

For development of the UI itself (not the installed app), in another terminal:

```bash
npm run dev:desktop
```

That opens the same interface in an Electron window, or you can use http://127.0.0.1:4782 in a browser. Browser preview does not use Windows protected storage.

### Shared server on Linux

Copy `.env.example` to `.env`, replace the database password, and do not commit `.env`.

```bash
docker compose up -d --build
```

The API is then on port 4781. Point every Workshop OS window at that address. Database, Square, webhook, and SMS values stay in the server environment. They are not written into the Windows installer.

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
