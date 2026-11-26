# Packaging (Workshop OS v2)

Shop installs should use GitHub Release artifacts for a **named** version. This folder is for maintainers who produce those builds.

| File | Purpose |
| --- | --- |
| `build-client.ps1` | Publish WinUI client (win-x64) + zip; optional Inno Setup installer |
| `WorkshopOS-Setup.iss` | Inno Setup 6 script → `WorkshopOS-Setup-<version>.exe` |
| `dist/` | Build outputs (gitignored) |
| `out/` | Intermediate publish folder (gitignored) |

## Client (Windows)

Prerequisites: Visual Studio 2022 (WinUI / Windows App SDK), .NET 8, optional [Inno Setup 6](https://jrsoftware.org/isdl.php).

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\rebuild-client-2.0.1.ps1
# or:
powershell -ExecutionPolicy Bypass -File .\packaging\build-client.ps1 -Version 2.0.1 -Codename "Fresh Bench"
```

## Server

```bash
bash scripts/publish-server.sh
```

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\publish-server.ps1
```

## Version pins

Root `VERSION.json` is the source of truth. `scripts/bump-version.ps1` updates WinUI `ClientBrand`, the `.csproj`, Inno default, package.json, CHANGELOG stub, and a `rebuild-client-<version>.ps1` helper.
