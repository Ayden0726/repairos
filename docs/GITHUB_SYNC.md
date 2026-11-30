# Put Workshop OS v2 on GitHub

Target repo: **[Ayden0726/repairos](https://github.com/Ayden0726/repairos)**.

## One command on Windows (recommended)

From `C:\Users\Ayden\WorkshopOS` (works after a git-bundle install — no Origin remote needed):

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\build-and-publish.ps1
```

Builds the client, logs into GitHub if needed (`gh auth login`), force-pushes **main** + tag from `VERSION.json`, and uploads Release assets.

GitHub-only (no build):

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\sync-to-github.ps1 -ForceMain
```

Auth: `gh auth login` (HTTPS + browser), or Git Credential Manager / a PAT with `repo` scope.

## After push

1. Confirm README on https://github.com/Ayden0726/repairos  
2. Tag `v2.0.16` should appear under Releases (or via Actions)  
3. On Windows, install `WorkshopOS-Setup-2.0.16.exe` (or unzip the client zip)  
4. Linux one-liner:

```bash
curl -fsSL https://raw.githubusercontent.com/Ayden0726/repairos/main/scripts/get-workshopos.sh | bash
```

## Origin vs GitHub

Day-to-day Cloud Agent work lands on Origin. GitHub is the public/shop install source. Run `build-and-publish.ps1` on your Windows PC when you want GitHub + client artifacts to match what you just shipped.
