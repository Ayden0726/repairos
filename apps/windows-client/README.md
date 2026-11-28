# Workshop OS Windows client (WinUI 3)

Native Windows 11 x64 staff app. Connects to the workshop API on port **4781**.

Current pin: see root `VERSION.json` (e.g. **2.0.4 - Clean Start**).

## Build Setup.exe

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\build-setup.ps1
```

## First run

1. Start the API (`start-server-windows.ps1` or Linux one-liner)
2. Launch Workshop OS
3. Use this PC, enter a pairing code (`WOS-XXXX`), Find on Wi-Fi, or enter an address
4. Empty server -> setup wizard (your shop name). Erase accounts anytime to re-run setup.
