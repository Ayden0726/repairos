# Workshop OS 3.1.1 — Implementation Checklist

Stability & Completion over 3.1.0 Consent & Polish. Mark **done** only when implemented (not planned).

Legend: `[ ]` pending · `[~]` partial · `[x]` done · `[!]` blocked on hardware/external

See also: `docs/FEATURE_TRACEABILITY_3.1.1.md`, `docs/UNRESOLVED_3.1.md`, `docs/WOS31_IMPLEMENTATION_CHECKLIST.md` (3.1.0 parent).

## Meta
- [x] VERSION.json → 3.1.1 (Stability & Completion)
- [x] Release notes `docs/RELEASE_NOTES_3.1.1.md`
- [x] Feature traceability `docs/FEATURE_TRACEABILITY_3.1.1.md`
- [ ] Full Windows client build verified on Windows
- [~] Release package + Filebin tip for 3.1.1 (tip refreshed with each source push)
- [x] TEST_RESULTS_3.1.1.md with executed counts (server 101 + domain 20)

## Startup reliability
- [x] Deterministic `AppStartup` stages + Safe Mode (`--safe-mode`)
- [x] Crash log diagnostics with rotation
- [~] Connect / launch recovery paths (code present; Windows matrix pending)
- [!] Setup.exe / WinUI publish verified on Ayden's PC

## LAN discovery
- [x] UDP discovery port **4782** (`WOS-DISCOVER` / `WOS-OFFER`)
- [x] Server unit tests for discovery replies
- [x] Docker / INSTALL docs publish UDP 4782
- [!] Multi-AP shop Wi-Fi confirmation

## Versioning
- [x] Authoritative `VERSION.json` 3.1.1
- [x] `/health` + `/api/version` include `apiCompatibility` + build metadata
- [x] Client / server / scripts aligned on compatibility line **3.1**

## Install CLI
- [x] `scripts/workshopos` doctor / update
- [x] `scripts/get-workshopos.sh` strict health + version + `databaseOk`
- [x] Tip SHA mismatch fails pull-bundle
- [ ] Live VPS install dry-run recorded

## Auth / security
- [x] Inventory cost field redaction without `inventory.costs`
- [x] Postgres training requires `TRAINING_DATABASE_URL` (no shared memory sandbox)
- [~] Wholesale/margin filtering audited on primary inventory endpoints (not every list)
- [ ] Financial limits + location restrictions on every money/location API

## Consent / Terminal
- [x] Intake consent does **not** satisfy repair authorisation
- [x] Authorising types: `repair_authorisation` / `revised_scope` / `additional_charges`
- [x] Quote-bound consent when charges/scope require it
- [x] Legacy `terms_delivered_at` escape opt-in only (`WOS_ALLOW_LEGACY_TERMS_CONSENT` or `consent_policy.allowLegacyTermsGate`)
- [x] Vitest negatives for intake-only, unbound quote, and legacy default-off
- [x] WinUI Consent tab → Terminal API with QR fallback + sync poll
- [x] Consent create returns `signingUrl` + `qrDataUrl`; Windows shows QR image
- [x] `CUSTOMER_PUBLIC_URL` / `CUSTOMER_BASE_URL` + `/api/customer-portal`
- [x] Unified `finalizeConsentSignature` for QR + Terminal (seal + PDF)
- [x] Signature image format / size / blank checks
- [x] Consent document pricing snapshot + mobile signing page itemisation
- [!] Physical Square Terminal SIGNATURE / payment acceptance
- [!] Public HTTPS tunnel for `/consent/:token` on CGNAT/Starlink

## Quote builder / POS / visual
- [~] Quote builder auto-apply suggestions on load
- [ ] Quick estimate ~15s polish
- [ ] POS two-column polish completion
- [ ] Full mockup-aligned visual redesign
- [~] Split ViewModels.cs (Help, Login, ServerConnect extracted; JobDetail/Settings remain)

## Square
- [~] Sandbox payment + device pairing retained
- [x] Terminal consent SIGNATURE with capability-detected QR fallback
- [!] Production OAuth + Devices API / custom workflow flags
- [!] Physical Terminal checklist

## Carry-forward from 3.1.0
Unresolved 3.1.0 items remain in `docs/WOS31_IMPLEMENTATION_CHECKLIST.md` and `docs/UNRESOLVED_3.1.md`.
