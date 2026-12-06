# Customer consent (Workshop OS 3.1)

## What shipped
- Owner-managed **terms templates** and **warning templates** (seeded defaults; AU draft labelled for legal review).
- Per-ticket **consent requests** with document snapshot + SHA-256 hash.
- **QR / web signing** at `/consent/:token` (mobile-friendly) and JSON APIs under `/api/public/consent/:token`.
- Tokens are random, stored hashed, expire, and are single-use.

## Staff API
- `GET /api/consent/terms` · `GET /api/consent/warnings` (owner/admin permissions)
- `GET /api/customer-portal` — public consent URL configuration status
- `GET /api/jobs/:id/consents`
- `POST /api/jobs/:id/consents` `{ consentType, method?, deviceCategory?, conditionFlags?, repairServices? }` → includes `signingUrl` + `qrDataUrl` + pricing snapshot on the sealed document
- `POST /api/jobs/:id/consents/terminal` `{ consentType, deviceId?, title?, body?, deviceCategory?, conditionFlags? }` — Square Terminal SIGNATURE, or `mode: "qr_fallback"` with `signingToken`, `signingUrl`, `qrDataUrl`, `reason` when Terminal is unavailable
- `POST /api/consents/:id/terminal-sync` — poll Terminal action; finalises through the same seal/PDF path as QR signing
- `POST /api/consents/:id/cancel`
- `GET /api/consents/:id/pdf` — signed consent PDF

## Public deployment
Set `CUSTOMER_PUBLIC_URL` (preferred) or `CUSTOMER_BASE_URL` to the public HTTPS origin customers open on their phones (for example `https://consent.yourdomain` or a Cloudflare Tunnel URL).

Consent create responses include `signingUrl`, `qrDataUrl`, `publicConfigured`, and `localOnly`. The Windows client shows the QR image and warns when the URL is LAN-only.

Expose only `/consent/*` and `/api/public/consent/*` on the customer hostname (`CUSTOMER_HOST` / public reverse proxy). Keep admin APIs and PostgreSQL private. Prefer HTTPS reverse proxy or an authenticated tunnel when the shop is behind CGNAT/Starlink.

`GET /api/customer-portal` reports whether the public URL is configured. Until it is, QR codes still work for phones on the workshop Wi‑Fi, but not over mobile data.

## Square Terminal
Payment Terminal flows remain from 3.0. Consent uses CreateTerminalAction SIGNATURE when Square is connected and a paired device exists (device auto-picked if omitted). Capability / auth failures and missing hardware fall back to the QR signing link so ordinary intake still completes.

## Repair progress gate (3.1.1)
Status moves into `in_repair` / `testing` and quote approve require a signed **repair authorisation** (or `revised_scope` / `additional_charges`). Signed **intake alone is not enough**. When the job has an issued/approved quote with charges or scope, that consent must reference the quote id.

Legacy escape (pre-consent `terms_delivered_at` only): set env `WOS_ALLOW_LEGACY_TERMS_CONSENT=1` or shop setting `consent_policy.allowLegacyTermsGate: true`. Off by default.

## Legal
Default terms are a **draft**. Have them reviewed before production use. Do not treat acknowledgement as a waiver of Australian Consumer Law rights.
