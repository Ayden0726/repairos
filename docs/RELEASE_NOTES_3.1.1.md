# Workshop OS 3.1.1 — Stability & Completion

Release focused on making existing 3.1 functionality reliable for TechBench NQ everyday use.

## Highlights

- **Startup reliability** — deterministic launch lifecycle, safer exception handling, Safe Mode (`--safe-mode`), richer crash diagnostics with rotation.
- **LAN discovery** — UDP discovery on port **4782** (`WOS-DISCOVER` / `WOS-OFFER`) plus controlled scan fallback; Docker publishes UDP 4782.
- **Version coherence** — `VERSION.json` is authoritative **3.1.1**; server, client, installer scripts, and `/health` / `/api/version` aligned.
- **Install verification** — `get-workshopos.sh` and `workshopos` CLI require health `ok`, `service`, matching `version`, and `databaseOk`.
- **Security** — inventory wholesale/cost fields redacted without `inventory.costs` (or equivalent); Postgres training mode requires `TRAINING_DATABASE_URL` (no shared in-memory sandbox).
- **Consent** — Windows Job Consent tab can send to Square Terminal with QR/web fallback, on-screen QR image, pricing snapshot on the signing page, unified QR/Terminal finalisation, and signature image validation. Set `CUSTOMER_PUBLIC_URL` for phone signing off the workshop LAN (`docs/PUBLIC_QR_SIGNING.md`).

## Management

```bash
./scripts/workshopos doctor
./scripts/workshopos update
./scripts/get-workshopos.sh --update
```

Windows rebuild:

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\pull-rebuild-github.ps1
```

## Compatibility

- Client and server API compatibility line: **3.1**
- Discovery port: **4782/udp**
- API port: **4781/tcp**
