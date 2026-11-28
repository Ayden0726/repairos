# Workshop OS v2 — Shop Ready (`2.0.2`)

Native **Windows 11** shop floor app (WinUI 3) + self-hosted **Linux/Docker API** for **TechBench NQ**.

This is the functional **v2** of the same product line as Repair OS / WorkshopOS 1.2.x, published on **[github.com/Ayden0726/repairos](https://github.com/Ayden0726/repairos)**. Each update is a **named release** (version + codename) with matching client and server builds so you can install, compare, and roll back.

| | |
| --- | --- |
| Current | **2.0.2 — Shop Ready** |
| Client | `WorkshopOS-Setup-2.0.2.exe` |
| Server | one-command Linux install **or** release tarball |
| API port | **4781** |
| Docs | [Install](docs/INSTALL.md) · [Features](docs/FEATURES.md) · [Releases](docs/RELEASES.md) · [GitHub sync](docs/GITHUB_SYNC.md) · [Changelog](CHANGELOG.md) |

---

## Linux server — one command

On Ubuntu / Debian / Raspberry Pi OS / most Linux boxes (or WSL with Docker):

```bash
curl -fsSL https://raw.githubusercontent.com/Ayden0726/repairos/main/scripts/get-workshopos.sh | bash
```

That installs Git + Docker if needed, clones the repo to `~/workshopos`, writes `.env` secrets, and starts Postgres + API on **4781**.

Update later:

```bash
cd ~/workshopos && ./scripts/get-workshopos.sh --update
# or: ./scripts/restart-workshopos.sh --update
```

Confirm: `curl http://127.0.0.1:4781/health`

---

## Windows client

1. Download **`WorkshopOS-Setup-2.0.2.exe`** from [Releases](https://github.com/Ayden0726/repairos/releases) (preferred), **or** build on a Windows PC (below).
2. Install on each counter / bench PC.
3. Open **Workshop OS** → **Use this PC** or enter `http://<server-lan-ip>:4781`.
4. First empty server → **setup wizard** (no default password). Later: PIN or email sign-in.

### Build the app (Windows PC)

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\build-release.ps1
```

Produces under `packaging\dist\`:

- `WorkshopOS-Setup-2.0.2.exe` (Inno Setup 6 optional)
- `WorkshopOS-Client-win-x64-v2.0.2.zip`
- `WorkshopOS-Server-v2.0.2-shop-ready.zip`

Named helper: `.\scripts\rebuild-client-2.0.2.ps1`

Needs: Visual Studio 2022 (WinUI / Windows App SDK), .NET 8, optional [Inno Setup 6](https://jrsoftware.org/isdl.php).

---

## Single Windows PC (API on the counter)

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\start-server-windows.ps1
```

Installs Node LTS via winget if needed, then runs the API with embedded PGlite.

---

## Put this on GitHub

From a machine where you are logged into GitHub (`gh auth login` or Git Credential Manager):

```bash
# After cloning / pulling this tree
chmod +x scripts/*.sh
./scripts/sync-to-github.sh --force-main --tag v2.0.2
```

PowerShell:

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\sync-to-github.ps1 -ForceMain -Tag v2.0.2
```

`--force-main` replaces the old 1.2.x tree on `main` with Workshop OS v2 (history of 1.2.x remains on GitHub via previous commits/tags). See [docs/GITHUB_SYNC.md](docs/GITHUB_SYNC.md).

---

## Sign-in (functional)

- No shipped account. Setup wizard creates the owner and signs you in.
- Email + password, or PIN (tap your name).
- Staff: **Settings → People**.
- Leftover local test DB: **Erase local accounts** on the connect screen, or `node scripts/reset-owner.mjs`.

## Shop features

Jobs, quotes, trays, waiting board, walk-ins, inventory, POS, trade-in, Square/SMS (sandbox without keys), owner reports, notifications, offline queue for notes/tray/checks, customer signing + status links. Full list: [docs/FEATURES.md](docs/FEATURES.md).

## Money and time

Amounts in integer cents. Australia/Brisbane. Dates dd/mm/yyyy. GST-inclusive customer prices when registered.

## Develop

```bash
npm install
npm run dev          # API :4781
npm test
npm run typecheck
```

WinUI: `apps/windows-client` · Solution: `WorkshopOS.sln`
