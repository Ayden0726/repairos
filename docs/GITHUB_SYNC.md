# Put Workshop OS v2 on GitHub

Target: **[Ayden0726/repairos](https://github.com/Ayden0726/repairos)**.

## One command (Windows)

```powershell
powershell -ExecutionPolicy Bypass -File $env:USERPROFILE\WorkshopOS\scripts\go.ps1
```

Updates from the latest bundle, force-pushes **main** + version tag, starts the API, builds the client, and uploads the GitHub Release.

Auth: first run opens `gh auth login` (HTTPS → browser) if needed.
