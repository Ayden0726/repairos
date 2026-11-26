# Workshop OS Windows client (WinUI 3)

Native Windows 11 x64 staff app for TechBench NQ. Connects to the Node workshop API on port **4781**.

Current pin: see root `VERSION.json` (e.g. **2.0.1 — Fresh Bench**).

## Build

On Windows, from the repo root:

```powershell
.\scripts\rebuild-client-2.0.1.ps1
# or: .\scripts\build-windows-client.ps1
```

Or open `WorkshopOS.sln` in Visual Studio 2022 and run `WorkshopOS.Client` (x64).

## First run

1. Start the API: `powershell -ExecutionPolicy Bypass -File .\scripts\start-server-windows.ps1` (or `npm run dev` / Docker)
2. Launch Workshop OS
3. Tap **Use this PC**, or **Find on this Wi‑Fi** / enter the server URL
4. Empty server → setup wizard creates the owner (no default password). Later launches reconnect; sign in with PIN or email.

## Screens

New repair, Jobs, ticket (device / notes / quote), Customers, Inventory, POS, Settings (connection, people, PIN, appearance, shop, repair terms).
