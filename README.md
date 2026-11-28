# Workshop OS v2 — Floor Flow (`2.0.11`)

Native **Windows 11** shop floor app (WinUI 3) + self-hosted **Linux/Docker API** for any repair workshop.

Each update is a **named release** (version + codename) with matching client and server builds.

| | |
| --- | --- |
| Current | **2.0.11 — Floor Flow** |
| Client | `WorkshopOS-Setup-2.0.11.exe` |
| Server | one-command Linux install **or** release tarball |
| API port | **4781** |
| Docs | [Install](docs/INSTALL.md) · [Features](docs/FEATURES.md) · [Waiting board / Pi](docs/WAITING_BOARD.md) · [Releases](docs/RELEASES.md) · [Changelog](CHANGELOG.md) |

---

## Linux server — one command

```bash
curl -fsSL https://raw.githubusercontent.com/Ayden0726/repairos/main/scripts/get-workshopos.sh | bash
```

When install finishes, the script prints the **pairing code** (`WOS-XXXX`). You can also open `http://127.0.0.1:4781/connect`.

## Windows — one command (pull, GitHub, API, Setup.exe)

From the repo folder:

```powershell
git pull origin main; powershell -ExecutionPolicy Bypass -File .\scripts\do-everything.ps1
```

That pulls latest, syncs GitHub, starts the API (prints the **pairing code**), and builds `WorkshopOS-Setup-<version>.exe`.

Connect with **Use this PC**, a **pairing code** (`WOS-XXXX`), Find on Wi-Fi, or an address. First empty server: owner setup wizard (no default password).

## Develop

```bash
npm install
npm run dev
```
