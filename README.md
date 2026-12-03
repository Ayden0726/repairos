# Workshop OS v3 — Foundation (`3.0.0`)

Native **Windows 11** shop floor app (WinUI 3) + self-hosted API for TechBench NQ (Townsville) and other repair workshops. Money and dates use **AUD** and **Australia/Brisbane**.

| | |
| --- | --- |
| Current | **3.0.0 — Foundation** (3.0 overhaul in progress) |
| Checklist | [WOS3_IMPLEMENTATION_CHECKLIST.md](docs/WOS3_IMPLEMENTATION_CHECKLIST.md) |
| Client | `WorkshopOS-Setup-3.0.0.exe` (or client zip) |
| API port | **4781** |
| Docs | [Install](docs/INSTALL.md) · [Features](docs/FEATURES.md) · [Quote system](docs/QUOTE_SYSTEM.md) · [Hardware](docs/HARDWARE_SETUP.md) · [Website API](docs/WEBSITE_INTEGRATION.md) · [Permissions](docs/EMPLOYEE_PERMISSIONS.md) · [Personal account migration](docs/PERSONAL_ACCOUNT_MIGRATION.md) · [Backup](docs/BACKUP_RECOVERY.md) · [Unresolved / external](docs/UNRESOLVED_3.0.md) · [Changelog](CHANGELOG.md) |

### Where to find new screens

| Area | Nav |
| --- | --- |
| Guided repair intake + notices | **New Ticket** |
| Ready for collection / owner review | **Pickup** |
| Refurb units, QC, device card, returns | **Refurb stock** |
| Sell exact phone | **POS** (scan unit barcode) |
| Notice templates & refurb hold rules | **Settings** (owner / admin) |
| Profit / stock dashboard | **Refurb stock** (owner) |

---

## Windows — one command

In a normal PowerShell window (not System32):

```powershell
powershell -ExecutionPolicy Bypass -File $env:USERPROFILE\WorkshopOS\scripts\go.ps1
```

That updates from the latest bundle, pushes **GitHub**, starts the **API** (prints the pairing code), and builds the **Windows client**.

First time on this PC (creates `WorkshopOS` if needed) — paste the bootstrap one-liner from the agent chat, or:

```powershell
$d="$env:USERPROFILE\WorkshopOS"; $b="$env:TEMP\wos.bundle"; $u=(Get-Content "$d\scripts\LATEST_BUNDLE.url" -EA SilentlyContinue); if(-not $u){throw "Run the bootstrap one-liner from the agent once first."}; $u=$u.Trim(); New-Item -ItemType Directory -Force -Path $d|Out-Null; curl.exe -L --fail -o $b $u; if(-not(Test-Path "$d\.git")){git -C $d init}; git -C $d fetch $b "+main:main"; git -C $d checkout -f main; Set-Location $d; powershell -ExecutionPolicy Bypass -File .\scripts\go.ps1 -SkipUpdate
```

Leave the API window open → open the client → **Use this PC**.

---

## Linux server

```bash
curl -fsSL https://raw.githubusercontent.com/Ayden0726/repairos/main/scripts/get-workshopos.sh | bash
```

---

## Develop

```bash
npm install
npm run dev
```
