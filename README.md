# TechBench NQ · WorkshopOS 1.2.46

Native **Windows desktop app** (WinUI 3) for TechBench NQ repair shops, plus a self-hosted Docker API.

- **Shop PCs:** `WorkshopOS-Setup-1.2.46.exe`
- **Server:** Docker API on **5088**
- **1.2.46:** Repairs offered per phone, order-needed quote lines, booking requests that become jobs, pickup balance and tray, label scan, ready message, low stock on Today, and end-of-day takings.
- **1.2.45:** Jobs, Customers, Inventory, POS, and Owner, with sub-tabs. Bookings under Jobs. Promo codes in Settings. Loaners removed from the shop nav.

## Build

```powershell
cd C:\Users\ayden\src\repairos
powershell -ExecutionPolicy Bypass -File .\scripts\rebuild-client-1.2.46.ps1
```

```bash
cd ~/workshopos && bash ./scripts/get-workshopos.sh --update
```

See [BUILD_NATIVE.md](./BUILD_NATIVE.md).
