# Workshop OS v2 — Fresh Bench (`2.0.1`)

Workshop OS is the counter, bench, inventory, and point-of-sale application for **TechBench NQ** in Townsville. Staff use a native **Windows 11 WinUI 3** client. Counter and bench PCs share one API and one database. Customers open a private link to read or sign documents, approve a quote, or check their own repair.

This is **Workshop OS v2** on the same project lineage as Repair OS / WorkshopOS 1.2.x. Each update is a **named release** (version + codename) with matching **client and server** build artifacts so you can install, compare, and roll back.

| | |
| --- | --- |
| Current | **2.0.1 — Fresh Bench** |
| Client | `WorkshopOS-Setup-2.0.1.exe` / `WorkshopOS-Client-win-x64-v2.0.1.zip` |
| Server | `WorkshopOS-Server-v2.0.1-fresh-bench.tar.gz` (or `.zip` on Windows) |
| API port | **4781** |
| Docs | [Install](docs/INSTALL.md) · [Features](docs/FEATURES.md) · [Releases](docs/RELEASES.md) · [Changelog](CHANGELOG.md) · [Packaging](packaging/README.md) |

The public website and public estimators are not part of this project.

## Quick start (one Windows PC)

1. Clone this repo.
2. Start the API (installs Node LTS via winget if needed):

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\start-server-windows.ps1
```

3. Build or install the WinUI client (`scripts\rebuild-client-2.0.1.ps1` or a Release installer).
4. Open **Workshop OS** → **Use this PC**.
5. Finish the **setup wizard** (shop name → owner email/password → optional PIN → theme). There is **no default account**.

Leave the API window open. Other PCs on the shop Wi‑Fi connect to `http://<this-pc-lan-ip>:4781`.

## Sign-in

- **Email + password** always works once an account exists.
- **PIN** — tap your name, enter 4–6 digits (set in Settings → My PIN).
- New staff are added by the owner in **Settings → People** (no self-register).
- “Those details do not match an active account” means wrong email/password or the user is inactive on **that** server.
- Stuck on leftover local test accounts? On the connect screen use **Erase local accounts and open setup wizard**, or stop the API and run `node scripts/reset-owner.mjs`.

If nothing answers on `127.0.0.1:4781`, the client cannot sign in — start the server first.

## Builds (client + server)

Every named release should ship **both**:

```powershell
# Client (Windows build PC with VS 2022 + .NET 8)
powershell -ExecutionPolicy Bypass -File .\scripts\rebuild-client-2.0.1.ps1

# Server bundle
powershell -ExecutionPolicy Bypass -File .\scripts\publish-server.ps1
# or: bash scripts/publish-server.sh
```

Outputs land in `packaging/dist/`. Tag `v2.0.1` to publish a GitHub Release via `.github/workflows/release.yml`.

Next named update:

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\bump-version.ps1 -Version 2.0.2 -Codename "Counter Calm"
```

## Server options

### A — This PC (PGlite)

`scripts/start-server-windows.ps1` or `npm install && npm run dev`. Data under `./data/pglite`.

### B — Docker (Postgres)

```bash
cp .env.example .env   # set POSTGRES_PASSWORD
docker compose up -d --build
curl http://127.0.0.1:4781/health
```

Firewall: allow **TCP 4781** from the shop LAN only. Keep Square/SMS secrets in `.env` on the server.

## Money and time

Amounts are integer cents. GST-inclusive customer prices when registered. Zone **Australia/Brisbane**; dates **dd/mm/yyyy**. Labour is added once per repair task. Gross profit = revenue − supplier cost of fitted parts.

## Shop features (client)

Waiting board, walk-ins, phone customer lookup, ready SMS, trade-in POS, parts ETA, bay/tray map, owner hub (cash-up, dead stock, tech throughput, price-book CSV), warranty, Brother labels, barcode wedge, one-key intake, notifications, offline cache for notes/tray/checks, customer status links, quote tools, shift checklists, print queue.

## Square and SMS

No Square token → sandbox only. Live Terminal needs production token, owner verification, and a recorded physical Terminal test. SMS without API credentials is simulated only.

## Labels and terms

Brother QL-800 62×29 mm job labels (DK-11209). Repair terms are owner-published after Queensland legal review; the prescribed refurbished-goods notice is fixed by law.

## Develop

```bash
npm install
npm run dev          # API :4781
npm test
npm run typecheck
```

WinUI project: `apps/windows-client`. Solution: `WorkshopOS.sln`. Electron under `desktop/` is an optional preview only.
