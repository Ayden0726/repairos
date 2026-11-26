# Install Workshop OS v2

## What you need

| Role | Machine | Software |
| --- | --- | --- |
| Server (one) | Windows counter PC, Linux box, or NAS | Node 22 **or** Docker |
| Staff PCs | Windows 11 x64 | Workshop OS client installer |

API listens on **port 4781**.

## 1. Start the server

### Windows single-PC (recommended for one counter)

From the repo:

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\start-server-windows.ps1
```

This installs **Node.js LTS** with winget if `npm` is missing, runs `npm install`, then `npm run dev`. Leave the window open.

### Docker (shared server / multi-counter)

```bash
cp .env.example .env
# set a long POSTGRES_PASSWORD
docker compose up -d --build
curl http://<server-ip>:4781/health
```

### From a release tarball

Extract `WorkshopOS-Server-v*-*.tar.gz`, then use Option A or B inside that folder (see `README-SERVER.txt`).

## 2. Install the Windows client

1. Download `WorkshopOS-Setup-<version>.exe` from the matching GitHub Release (or build with `scripts/rebuild-client-2.0.1.ps1`).
2. Install on each counter/bench PC.
3. Open **Workshop OS**.

## 3. First connection

1. Tap **Use this PC** if the API runs locally, or **Find on this Wi‑Fi** / enter `http://<server>:4781`.
2. Empty server → **setup wizard** (create owner — no shipped password).
3. Later visits reconnect and show PIN or email sign-in.

## Sign-in problems

| Symptom | Fix |
| --- | --- |
| Nothing answered on 127.0.0.1:4781 | Run `start-server-windows.ps1` (or Docker). Open a **new** PowerShell after installing Node. |
| `npm` / `docker` not recognized | Install Node LTS (`winget install OpenJS.NodeJS.LTS`) or Docker Desktop. |
| Those details do not match | Wrong server, wrong password, or leftover test DB. Erase local accounts from the connect screen, or `node scripts/reset-owner.mjs`. |
| Erase → Not found | API is outdated. Pull latest, restart API, retry erase. |
| Setup already done | Sign in with the owner you created, or reset local (single-PC only). |

## Multi-PC shop

1. One machine hosts the API (Docker preferred).
2. Allow TCP **4781** on the LAN firewall.
3. Every WinUI client points at `http://<server-lan-ip>:4781`.
4. Only the first empty connection runs setup; others sign in.
