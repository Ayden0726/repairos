# TechBench Lab channel (optional)

As of **1.2.44**, Lab features ship in main WorkshopOS. The UI is home-first and minimal; `-Channel Prototype` is only for a second install name.

`-Channel Prototype` only changes **install names** so a second copy can sit beside WorkshopOS:

| | WorkshopOS (main) | TechBench Lab (optional) |
|---|---|---|
| Window / Start menu | WorkshopOS | TechBench Lab |
| Exe | `WorkshopOS.Client.exe` | `TechBenchLab.exe` |
| Setup | `WorkshopOS-Setup-*.exe` | `TechBenchLab-Setup-*.exe` |
| Settings folder | `%LOCALAPPDATA%\WorkshopOS\` | `%LOCALAPPDATA%\TechBenchLab\` |

```powershell
cd C:\Users\ayden\src\repairos
powershell -ExecutionPolicy Bypass -File .\packaging\build-client.ps1 -Channel Prototype -Version 1.2.43
```

For normal shop use, build **Release** only — see [`BUILD_NATIVE.md`](../BUILD_NATIVE.md).
