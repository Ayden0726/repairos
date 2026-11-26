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
3. Enter the server URL
4. Create the owner account (no default password)

## Screens

New repair, Jobs, ticket (device / notes / quote), Customers, Inventory, POS, Settings (shop + repair terms).
