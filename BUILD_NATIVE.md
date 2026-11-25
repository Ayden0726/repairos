# Build the native TechBench NQ app (1.2.46)

**Product shape:** Windows desktop client (WinUI 3) + self-hosted Docker API.

1.2.46 adds repairs offered per phone, order lines, booking-to-job, pickup balance, label scan, ready messages, and end-of-day takings.

Full command sheet: [`WINDOWS_CLIENT_1.2.46_REBUILD.txt`](./WINDOWS_CLIENT_1.2.46_REBUILD.txt)

## Server

```bash
cd ~/workshopos && bash ./scripts/get-workshopos.sh --update
```

## Windows client

From the **repo root**:

```powershell
cd C:\Users\ayden\src\repairos
git pull
powershell -ExecutionPolicy Bypass -File .\scripts\rebuild-client-1.2.46.ps1
```

That builds `packaging\dist\WorkshopOS-Setup-1.2.46.exe` and pushes `main` plus tag `v1.2.46` to GitHub.

Install `packaging\dist\WorkshopOS-Setup-1.2.46.exe`.
