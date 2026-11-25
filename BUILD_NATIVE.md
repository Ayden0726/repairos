# Build the native TechBench NQ app (1.2.45)

**Product shape:** Windows desktop client (WinUI 3) + self-hosted Docker API.

1.2.45 uses Jobs, Customers, Inventory, POS, and Owner, with sub-tabs. Bookings are under Jobs. Promo codes are in Settings.

Full command sheet: [`WINDOWS_CLIENT_1.2.45_REBUILD.txt`](./WINDOWS_CLIENT_1.2.45_REBUILD.txt)

## Server

```bash
cd ~/workshopos && bash ./scripts/get-workshopos.sh --update
```

## Windows client

From the **repo root**:

```powershell
cd C:\Users\ayden\src\repairos
git pull
powershell -ExecutionPolicy Bypass -File .\scripts\rebuild-client-1.2.45.ps1
```

That builds `packaging\dist\WorkshopOS-Setup-1.2.45.exe` and pushes `main` plus tag `v1.2.45` to GitHub.

Install `packaging\dist\WorkshopOS-Setup-1.2.45.exe`.
