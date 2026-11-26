# Named releases (Workshop OS v2)

Every update gets:

1. A **semver** version (`2.0.1`, `2.0.2`, …)
2. A short **codename** (“Fresh Bench”, …)
3. Matching **client** and **server** build artifacts
4. A Git **tag** `v<version>` and GitHub Release

That lets you install an older pair, compare behaviour, or roll back the whole shop stack together.

## Current

See root [`VERSION.json`](../VERSION.json) and [`CHANGELOG.md`](../CHANGELOG.md).

## Ship a new named update

1. Pick version + codename:

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\bump-version.ps1 -Version 2.0.2 -Codename "Counter Calm"
```

2. Implement changes; update the CHANGELOG stub with real notes.
3. Build both sides:

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\rebuild-client-2.0.2.ps1
powershell -ExecutionPolicy Bypass -File .\scripts\publish-server.ps1
```

4. Commit, push `main`, tag and push:

```bash
git tag v2.0.2
git push origin main
git push origin v2.0.2
```

5. GitHub Actions (`.github/workflows/release.yml`) attaches server tarball + client zip to the Release. Upload the Inno `WorkshopOS-Setup-*.exe` from your Windows build PC if CI did not produce it (Windows runners skip Inno by default).

## Compare / roll back

- Open GitHub **Releases** and pick the codename you want.
- Install that Release’s **client** and deploy that Release’s **server** bundle together.
- Do not mix a new client with an old server (or the reverse) across large jumps — prefer matching tags.
- Health check: `GET /health` returns `version` and `codename`.

## Artifact names

| Artifact | Example |
| --- | --- |
| Client installer | `WorkshopOS-Setup-2.0.1.exe` |
| Client portable | `WorkshopOS-Client-win-x64-v2.0.1.zip` |
| Server bundle | `WorkshopOS-Server-v2.0.1-fresh-bench.tar.gz` |
| Release notes file | `RELEASE-2.0.1-Fresh-Bench.txt` |
