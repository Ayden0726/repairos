# Workshop OS v2 — Ops Complete (`2.0.16`)

Native **Windows 11** shop floor app (WinUI 3) + self-hosted API for any repair workshop.

| | |
| --- | --- |
| Current | **2.0.16 — Ops Complete** |
| Client | `WorkshopOS-Setup-2.0.16.exe` (or client zip) |
| Server | Windows PGlite **or** Linux one-command install |
| API port | **4781** |
| Docs | [Install](docs/INSTALL.md) · [Features](docs/FEATURES.md) · [Changelog](CHANGELOG.md) |

---

## Windows — build the client and update GitHub

From `C:\Users\Ayden\WorkshopOS` (not System32):

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\build-and-publish.ps1
```

That script will:

1. Install/find **.NET 8** if needed  
2. Build the WinUI client (zip + Setup.exe when Inno Setup 6 is installed)  
3. Log you into GitHub via `gh auth login` if needed  
4. Force-push **main** + tag **v2.0.16** to [Ayden0726/repairos](https://github.com/Ayden0726/repairos)  
5. Create/update the GitHub Release and upload the zip/Setup  

Options: `-SkipBuild`, `-SkipPush`, `-SkipRelease`.

### Full path (API + client + GitHub)

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\do-everything.ps1
```

Works after a **git-bundle** install (no Origin remote). Leave the API window open, then open the client → **Use this PC**.

### API only

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\start-server-windows.ps1
```

---

## Linux server — one command

```bash
curl -fsSL https://raw.githubusercontent.com/Ayden0726/repairos/main/scripts/get-workshopos.sh | bash
```

When install finishes, the script prints the **pairing code** (`WOS-XXXX`). You can also open `http://127.0.0.1:4781/connect`.

---

## Develop

```bash
npm install
npm run dev
```
