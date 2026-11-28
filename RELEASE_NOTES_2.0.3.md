# Workshop OS 2.0.3 - Open Floor

**Tag:** `v2.0.3`

## Highlights

- Erase server accounts from the Windows client (connect screen or Settings)
- Pairing codes (`WOS-XXXX`) via `/connect` and Wi-Fi discovery
- Not locked to one business name - default shop is "Workshop"

## Install

**Server (Linux):**
```bash
curl -fsSL https://raw.githubusercontent.com/Ayden0726/repairos/main/scripts/get-workshopos.sh | bash
```
Then open `http://127.0.0.1:4781/connect` for the pairing code.

**Client build:**
```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\build-setup.ps1
```

**After update on a PC that already runs the API:** stop the API, `git pull`, restart with `start-server-windows.ps1`, then rebuild/reinstall the client so erase and pairing work.
