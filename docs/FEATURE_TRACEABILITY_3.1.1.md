# Workshop OS 3.1.1 — Feature Traceability

Honest status from in-tree code inspection (not hardware QA). Statuses:

| Status | Meaning |
|--------|---------|
| **Implemented and verified** | Code present; automated tests and/or local verification cover the behaviour |
| **Implemented but awaiting external verification** | Code present; needs Windows hardware, Square production, or live network proof |
| **Partially implemented** | Meaningful code exists; gaps remain in coverage, UX, or enforcement |
| **Broken** | Implemented path fails its intended contract without a workaround |
| **Not implemented** | No meaningful delivery for the 3.1.1 intent |

## Traceability matrix

| Area | Status | Evidence / notes |
|------|--------|------------------|
| **Startup reliability** | Partially implemented | `AppStartup` stages, `--safe-mode`, crash log rotation, and connect-screen recovery exist in the Windows client. Full WinUI publish / Setup.exe launch matrix still needs a Windows PC. Uncommitted client polish may still be in flight on some worktrees. |
| **LAN discovery** | Implemented and verified | Server UDP discovery on port **4782** (`WOS-DISCOVER` / `WOS-OFFER`) with rate limiting (`server/src/udp-discovery.ts` + `udp-discovery.test.ts`). Client `ServerDiscovery` and Docker/docs advertise 4782. Physical multi-AP Wi-Fi still needs shop-floor confirmation. |
| **Versioning / health** | Implemented and verified | `VERSION.json` is **3.1.1**; `/health` and `/api/version` expose `apiCompatibility`, build metadata, and discovery port. Server package version aligned. |
| **Install CLI** | Implemented and verified | `scripts/workshopos` (`doctor` / `update`) and `scripts/get-workshopos.sh` require health `ok`, service identity, version match, and `databaseOk`. Docs in `INSTALL.md`. |
| **Auth / security** | Partially implemented | Effective permissions + temp-password expiration + forced-setup allowlist are tested. Inventory cost redaction and Postgres training isolation fixed for 3.1.1. Not every list endpoint is audited for wholesale/margin leakage; financial limits / location restrictions are incomplete. |
| **Inventory costs** | Implemented and verified | `inventory-costs.ts` redacts cost/markup/margin keys without `inventory.costs` (or equivalent); vitest coverage in `inventory-costs.test.ts`. |
| **Training isolation** | Implemented and verified | Postgres path requires `TRAINING_DATABASE_URL` (no shared in-memory sandbox). PGlite still uses a separate training DB. Live payments/SMS/email blocked in training. Covered by `training-isolation.test.ts`. |
| **Consent / Terminal** | Partially implemented | Schema, QR signing with on-screen QR image, pricing snapshot on consent documents, unified `finalizeConsentSignature` (QR + Terminal), signature image validation, PDF/integrity hash, Terminal SIGNATURE with QR fallback, WinUI Consent tab. **3.1.1 gate fix:** intake ≠ repair authorisation; quote auto-bind on authorising consents; legacy terms opt-in only. Physical Terminal + live public HTTPS tunnel still external (`CUSTOMER_PUBLIC_URL` + `docs/PUBLIC_QR_SIGNING.md`). |
| **Public consent URL** | Implemented but awaiting external verification | `CUSTOMER_PUBLIC_URL` / `CUSTOMER_BASE_URL`, `/api/customer-portal`, signingUrl+qrDataUrl on create, Windows Settings hint. Needs shop HTTPS tunnel on CGNAT/Starlink. |
| **Quote builder** | Partially implemented | Auto-compose / template apply and quality suggestions exist in `ViewModels` + `QuoteBuilderPage`. Silent fallback pricing removed. Quick-estimate polish and full visual redesign vs mockups remain open. |
| **POS** | Partially implemented | POS page, cart, cash, and till hooks exist from earlier lines. Two-column polish / redesign called out in 3.1 checklist is not complete. |
| **Square** | Implemented but awaiting external verification | Sandbox checkout, device pairing APIs, Terminal consent fallback, and webhook HMAC paths are in-tree and tested in sandbox mode. Production OAuth, Devices API flags, and physical Terminal acceptance remain blocked on Square + hardware. |
| **Visual redesign** | Partially implemented | Accent `#F08460`, dark tokens, and sidebar navigation partially applied. Full mockup-aligned redesign of every major page is **not** done. ViewModels.cs reduced (~9.6k) after Help/Login/ServerConnect extraction. |

## Consent gate (3.1.1 correction)

`assertConsentAllowsRepairProgress` (used by status → `in_repair` / `testing` and quote approve):

1. Pending intake/diagnostic/authorising consents block progress.
2. Signed **intake alone is insufficient**; require `repair_authorisation`, `revised_scope`, or `additional_charges`.
3. When an issued/approved quote carries scope/charges, the signed authorisation must reference that `quote_id`.
4. Legacy terms delivery is **opt-in only** (env or shop setting), not the default.

Vitest negatives live in `server/test/consent-temp-auth.test.ts`.

## Related docs

- `docs/WOS311_IMPLEMENTATION_CHECKLIST.md` — 3.1.1 checklist
- `docs/UNRESOLVED_3.1.md` — remaining gaps (includes 3.1.1 section)
- `docs/RELEASE_NOTES_3.1.1.md` — release highlights
- `docs/CUSTOMER_CONSENT.md` — consent API surface
