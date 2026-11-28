# Put Workshop OS v2 on GitHub

Target repo: **[Ayden0726/repairos](https://github.com/Ayden0726/repairos)** (same GitHub repo as Repair OS 1.2.x).

Workshop OS **v2** is a functional rewrite (WinUI client + Node/Fastify API on port **4781**). Publishing it replaces the default branch tree with v2 while keeping old 1.2.x commits/tags in history.

## On your PC (with GitHub auth)

```bash
# Clone Origin or pull latest workshop-os, then:
cd workshop-os   # or your local path
chmod +x scripts/*.sh

# First v2 publish (replaces main content with this tree):
./scripts/sync-to-github.sh --force-main --tag v2.0.2
```

PowerShell:

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\sync-to-github.ps1 -ForceMain -Tag v2.0.2
```

Auth options: `gh auth login`, GitHub Credential Manager, or a PAT with `repo` scope.

## After push

1. Confirm README on https://github.com/Ayden0726/repairos  
2. Tag `v2.0.2` should trigger `.github/workflows/release.yml` (server tarball + client zip)  
3. On a Windows build PC, run `scripts\build-release.ps1` and upload `WorkshopOS-Setup-2.0.2.exe` to the Release if Actions did not produce the Inno installer  
4. Test the one-liner on a Linux box:

```bash
curl -fsSL https://raw.githubusercontent.com/Ayden0726/repairos/main/scripts/get-workshopos.sh | bash
```

## Later updates

```bash
# bump version + codename
powershell -ExecutionPolicy Bypass -File .\scripts\bump-version.ps1 -Version 2.0.3 -Codename "Tray Tight"

# build artifacts on Windows
powershell -ExecutionPolicy Bypass -File .\scripts\build-release.ps1

# push (no force needed once histories match)
./scripts/sync-to-github.sh --tag v2.0.3
```

## Origin vs GitHub

Day-to-day Cloud Agent work lands on Origin (`ayden-meyer/workshop-os`). GitHub is the public/shop install source. Sync when you want the one-liner and Releases to match what you just shipped.
