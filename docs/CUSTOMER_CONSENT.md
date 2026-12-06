# Customer consent (Workshop OS 3.1)

## What shipped
- Owner-managed **terms templates** and **warning templates** (seeded defaults; AU draft labelled for legal review).
- Per-ticket **consent requests** with document snapshot + SHA-256 hash.
- **QR / web signing** at `/consent/:token` (mobile-friendly) and JSON APIs under `/api/public/consent/:token`.
- Tokens are random, stored hashed, expire, and are single-use.

## Staff API
- `GET /api/consent/terms` · `GET /api/consent/warnings` (owner/admin permissions)
- `GET /api/jobs/:id/consents`
- `POST /api/jobs/:id/consents` `{ consentType, method?, deviceCategory?, conditionFlags? }`
- `POST /api/jobs/:id/consents/terminal` `{ consentType, deviceId?, title?, body?, deviceCategory?, conditionFlags? }` — Square Terminal SIGNATURE, or `mode: "qr_fallback"` with `signingToken` + `reason` when Terminal is unavailable
- `POST /api/consents/:id/terminal-sync` — poll Terminal action; returns `{ consentId, status }` (`signed` when COMPLETED)
- `POST /api/consents/:id/cancel`

## Public deployment
Expose only `/consent/*` and `/api/public/consent/*` on the customer hostname (`CUSTOMER_HOST`). Keep admin APIs private. Prefer HTTPS reverse proxy or authenticated tunnel when the shop is behind CGNAT/Starlink.

## Square Terminal
Payment Terminal flows remain from 3.0. Consent uses CreateTerminalAction SIGNATURE when Square is connected and a paired device exists (device auto-picked if omitted). Capability / auth failures and missing hardware fall back to the QR signing link so ordinary intake still completes.

## Repair progress gate (3.1.1)
Status moves into `in_repair` / `testing` and quote approve require a signed **repair authorisation** (or `revised_scope` / `additional_charges`). Signed **intake alone is not enough**. When the job has an issued/approved quote with charges or scope, that consent must reference the quote id.

Legacy escape (pre-consent `terms_delivered_at` only): set env `WOS_ALLOW_LEGACY_TERMS_CONSENT=1` or shop setting `consent_policy.allowLegacyTermsGate: true`. Off by default.

## Legal
Default terms are a **draft**. Have them reviewed before production use. Do not treat acknowledgement as a waiver of Australian Consumer Law rights.
