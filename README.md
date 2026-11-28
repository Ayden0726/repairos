# Workshop OS v2 — Clean Start (`2.0.4`)

Native **Windows 11** shop floor app (WinUI 3) + self-hosted **Linux/Docker API** for any repair workshop.

Each update is a **named release** (version + codename) with matching client and server builds.

| | |
| --- | --- |
| Current | **2.0.4 — Clean Start** |
| Client | `WorkshopOS-Setup-2.0.4.exe` |
| Server | one-command Linux install **or** release tarball |
| API port | **4781** |
| Docs | [Install](docs/INSTALL.md) · [Features](docs/FEATURES.md) · [Releases](docs/RELEASES.md) · [Changelog](CHANGELOG.md) |

---

## Linux server — one command

```bash
curl -fsSL https://raw.githubusercontent.com/Ayden0726/repairos/main/scripts/get-workshopos.sh | bash
```

When install finishes, the script prints the **pairing code** (`WOS-XXXX`). You can also open `http://127.0.0.1:4781/connect`.

## Windows — one command (pull, GitHub, API, Setup.exe)

From the repo folder:

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\do-everything.ps1
```

That pulls latest, syncs GitHub, starts the API (prints the **pairing code**), and builds `WorkshopOS-Setup-<version>.exe`.

Connect with **Use this PC**, a **pairing code** (`WOS-XXXX`), Find on Wi-Fi, or an address. First empty server: owner setup wizard (no default password). **Erase accounts** from the connect screen or Settings (owner) to re-run setup — works even if an older API is still running (local database wipe fallback).

## Develop

```bash
npm install
npm run dev
```
