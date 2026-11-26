# Workshop OS Windows client (WinUI 3)

Native Windows 11 x64 staff app for TechBench NQ. Connects to the Node workshop API on port 4781.

## Build

On Windows, from the repo root:

```powershell
.\scripts\build-windows-client.ps1
```

Or open `WorkshopOS.sln` in Visual Studio 2022 and run `WorkshopOS.Client` (x64).

## First run

1. Start the API: `npm run dev` or `docker compose up -d --build`
2. Launch Workshop OS
3. The client tries the last server, scans Wi‑Fi, or you tap **Use this PC** / **Find on this Wi‑Fi**. Typing a URL is optional.
4. Create the owner account (no default password). Later launches reconnect and sign you back in when the token is still valid.

## Screens

New repair, Jobs, ticket (device / notes / quote), Customers, Inventory, POS, Settings (shop + repair terms).
