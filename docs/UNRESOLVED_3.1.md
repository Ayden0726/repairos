# Workshop OS 3.1 — unresolved / external verification

## 3.1.1 remaining gaps
- Windows startup / Safe Mode / Setup.exe matrix still needs hardware verification (code present; see `FEATURE_TRACEABILITY_3.1.1.md`)
- Physical Square Terminal + production OAuth / Devices API still blocked externally
- Public HTTPS for `/consent/:token` on CGNAT/Starlink still undeployed (in-tree: `CUSTOMER_PUBLIC_URL`, QR image, `/api/customer-portal`)
- Visual redesign, POS two-column polish, and remaining ViewModels.cs split still partial (Help / Login / ServerConnect extracted)
- Consent gate fixed in-tree (intake ≠ repair authorisation; quote binding; legacy opt-in only) — shops still on `terms_delivered_at` must set `WOS_ALLOW_LEGACY_TERMS_CONSENT=1` or `consent_policy.allowLegacyTermsGate`
- Checklist: `docs/WOS311_IMPLEMENTATION_CHECKLIST.md`

## Blocked on Windows / hardware
- Full WinUI publish + Setup.exe on Ayden's PC (continue from tip; MSBuild path preferred)
- Visual QA vs mockups
- Physical Square Terminal pairing, payment, CONFIRMATION, SIGNATURE, QR display
- Printer / barcode / signature tablet verification

## Blocked on live integrations
- Square production OAuth + Devices API enablement / custom workflow beta flags
- Live SMS / email consent templates
- Public HTTPS tunnel or reverse proxy for `/consent/:token` on residential / Starlink CGNAT

## Partial in-tree
- Employee effective permissions wired for assertCan/permits; not every list endpoint audited for wholesale/margin filtering
- Training isolation: Postgres requires `TRAINING_DATABASE_URL` (3.1.1); PGlite uses a separate training DB
- ViewModels.cs still large (~9.6k lines after Help/Login/ServerConnect extraction); Settings accent defaults aligned to `#F08460`
- Quote builder auto-apply exists; full visual redesign still pending
- Consent prerequisites on status / quote approve enforced with typed authorisation (3.1.1); legacy terms gate is opt-in only
- Consent document now snapshots quote pricing + repair scope; QR signing page shows itemised charges; Terminal + QR share `finalizeConsentSignature`

## Legal
- Default consent terms remain labelled for Australian legal review
