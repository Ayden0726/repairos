# TechBench NQ · WorkshopOS 1.2.45

Native **Windows desktop app** (WinUI 3) for TechBench NQ repair shops, plus a self-hosted Docker API.

- **Shop PCs:** `WorkshopOS-Setup-1.2.45.exe`
- **Server:** Docker API on **5088**
- **1.2.45:** Jobs, Customers, Inventory, POS, and Owner, with sub-tabs. Bookings under Jobs. Promo codes in Settings. Loaners removed from the shop nav.

## Build

```powershell
cd C:\Users\ayden\src\repairos
powershell -ExecutionPolicy Bypass -File .\packaging\build-client.ps1 -Channel Release -Version 1.2.45
```

```bash
cd ~/workshopos && bash ./scripts/get-workshopos.sh --update
```

See [BUILD_NATIVE.md](./BUILD_NATIVE.md).
