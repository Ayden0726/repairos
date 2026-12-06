# Workshop OS 3.1.1 — automated test results

Fresh run after consent public-URL / QR / finalisation work (not copied from 3.1.0).

## Server (`@workshop/server`)

- Command: `npm run test -w @workshop/server -- --run`
- Result: **33 files, 101 tests passed**
- Includes: UDP discovery, customer public URL, signature validation, consent repair gates, inventory cost redaction, training isolation, system health / version 3.1.1

## Domain (`@workshop/domain`)

- Command: `npm run test -w @workshop/domain -- --run`
- Result: **1 file, 20 tests passed**

## Windows client

- Native WinUI compile / launch / visual QA: **not run in this Linux agent environment**
- Rebuild on Windows: `powershell -ExecutionPolicy Bypass -File .\scripts\pull-rebuild-github.ps1`

## Physical Square Terminal

- Not available in this environment — see `docs/UNRESOLVED_3.1.md`
