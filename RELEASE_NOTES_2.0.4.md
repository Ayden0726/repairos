# Workshop OS 2.0.4 - Clean Start

**Tag:** `v2.0.4`

## Highlights

- Server install and Windows start scripts show the **pairing code** (`WOS-XXXX`) as soon as the API is healthy.
- **Erase accounts** no longer fails with “This API build is too old for erase.” The client uses API erase when available, otherwise wipes the local `data\pglite` folder (stop the API first if files are locked).
- Health endpoint reports `features.erase` / `features.pairing` for clients.

## Upgrade (Windows single-PC)

```powershell
git pull
# Ctrl+C in the old API window
powershell -ExecutionPolicy Bypass -File .\scripts\start-server-windows.ps1
powershell -ExecutionPolicy Bypass -File .\scripts\rebuild-client-2.0.4.ps1
```

## Upgrade (Linux)

```bash
cd ~/workshopos && ./scripts/get-workshopos.sh --update
```
