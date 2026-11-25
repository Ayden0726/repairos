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

## Run it locally

The API listens on port 4781. Without `DATABASE_URL` it stores data in a local Postgres-compatible file under `data/`.

```bash
npm install
npm run dev
```

In another terminal, start the desktop window (or the same interface in a browser at http://127.0.0.1:4782):

```bash
npm run dev:desktop
```

Set the server address in Settings → Shop on each PC. The default is `http://127.0.0.1:4781`.

Sign out from the sidebar. On Windows the session token is stored with Electron `safeStorage`. A browser preview says so, and it does not use Windows protected storage.

## Shared server on Linux

Copy `.env.example` to `.env`, replace the database password, and do not commit `.env`.

```bash
docker compose up -d --build
```

The API is then on port 4781. Point every Workshop OS window at that address. Database, Square, webhook, and SMS values stay in the server environment. They are not written into the Windows installer.

`CUSTOMER_HOST` is optional. When it is set, that hostname serves only `/c/:token`, `/api/webhooks/square`, and `/health`. Staff screens and the database are not on that host. Use a hosted HTTPS endpoint, or an outbound tunnel from the workshop, so Square webhooks and customer links work behind Starlink CGNAT without opening an inbound port.

## Windows installer

On a machine with Node.js 22, from this repository:

```bash
npm install
npm run pack:win
```

The installer is written to `desktop/release/WorkshopOS-Setup.exe`. It is an NSIS installer for Windows 11 x64. It adds a Start menu shortcut named Workshop OS. The installed app does not need Node.js. Upgrade by running a newer installer. Uninstall from Windows Settings. The build produced here is not code-signed, so Windows SmartScreen will warn until a certificate is added.

The installer file was built on Linux. Installation, Start menu launch, upgrade, and uninstall were not run, because there is no Windows machine here.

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
