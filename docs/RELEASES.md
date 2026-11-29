# Named releases (Workshop OS v2)

Every update gets a **version**, a **codename**, matching **client + server** artifacts, and a Git tag `v<version>`.

## Current

See [`VERSION.json`](../VERSION.json) and [`CHANGELOG.md`](../CHANGELOG.md).

| Version | Codename | Highlights |
| --- | --- | --- |
| 2.0.12 | Counter Hub | Home, soft quotes→ticket, checklists, inventory |
| 2.0.11 | Floor Flow | Deposits, calendar, tech board, board quiet hours, wait page, accounting CSV |
| 2.0.10 | Board Pair | Waiting board WB-XXXX pairing + open-job wait times |
| 2.0.9 | Floor Board | Quotes side tab, people/roles, Pi waiting-board kiosk |
| 2.0.8 | Shop Hardware | Square Terminal pairing, Print center |
| 2.0.2 | Shop Ready | One-command Linux install, release build command, GitHub sync, Docker health |
| 2.0.1 | Fresh Bench | Setup session token, Windows server start script, named packaging |
| 2.0.0 | v2 baseline | WinUI client + Fastify API |

## Ship a release

```powershell
# 1. Bump
powershell -ExecutionPolicy Bypass -File .\scripts\bump-version.ps1 -Version 2.0.3 -Codename "Tray Tight"

# 2. Build (Windows)
powershell -ExecutionPolicy Bypass -File .\scripts\build-release.ps1

# 3. Push to GitHub
powershell -ExecutionPolicy Bypass -File .\scripts\sync-to-github.ps1 -Tag v2.0.3
```

Linux server pack only:

```bash
bash scripts/build-release.sh
```

## Install a specific older release

1. Open https://github.com/Ayden0726/repairos/releases  
2. Download that tag’s Setup.exe **and** server notes/tarball  
3. On the server: check out that tag (or extract the tarball) and `docker compose up -d --build`  
4. Install the matching client  

Prefer matching client + server tags. Health returns `version` + `codename` for a quick check.
