# Workshop OS 2.0.2 - Shop Ready

**Released:** 2026-11-28  
**Tag:** `v2.0.2`  
**GitHub:** https://github.com/Ayden0726/repairos/releases/tag/v2.0.2

## What this is

Workshop OS **v2** for TechBench NQ: native Windows 11 WinUI client + self-hosted API on port **4781**. Same product line as Repair OS / WorkshopOS 1.2.x, rebuilt to be functional for the shop floor.

## Install

### Linux server (one command)

```bash
curl -fsSL https://raw.githubusercontent.com/Ayden0726/repairos/main/scripts/get-workshopos.sh | bash
```

### Windows client

1. Download **WorkshopOS-Setup-2.0.2.exe**
2. Install on each counter / bench PC
3. Open Workshop OS -> **Use this PC** or enter `http://<server-ip>:4781`
4. Empty server: finish the owner setup wizard (**no default password**)
5. Later: sign in with PIN or email

### Windows single-PC server (no Docker)

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\start-server-windows.ps1
```

## Artifacts

| File | Purpose |
| --- | --- |
| `WorkshopOS-Setup-2.0.2.exe` | Windows installer |
| `WorkshopOS-Client-win-x64-v2.0.2.zip` | Portable client |
| `WorkshopOS-Server-v2.0.2-shop-ready.tar.gz` / `.zip` | Server bundle |

## Changes in 2.0.2

- One-command Linux install (`get-workshopos.sh`) like the original Repair OS flow
- Restart / update scripts for the Docker stack
- `build-setup.ps1` / `build-release.ps1` for named client+server builds
- GitHub sync scripts and docs for [Ayden0726/repairos](https://github.com/Ayden0726/repairos)
- Docker healthchecks and production-ready compose
- Setup returns a session on first account create; clearer sign-in / server-start guidance

## Compare / roll back

Install matching **client + server** for a tag. Health check returns `version` and `codename`:

```bash
curl http://127.0.0.1:4781/health
```
