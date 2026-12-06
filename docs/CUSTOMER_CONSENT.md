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
- `POST /api/consents/:id/cancel`

## Public deployment
Expose only `/consent/*` and `/api/public/consent/*` on the customer hostname (`CUSTOMER_HOST`). Keep admin APIs private. Prefer HTTPS reverse proxy or authenticated tunnel when the shop is behind CGNAT/Starlink.

## Square Terminal
Payment Terminal flows remain from 3.0. Terminal CONFIRMATION/SIGNATURE consent actions are next — capability-detect and fall back to this QR page when unavailable.

## Legal
Default terms are a **draft**. Have them reviewed before production use. Do not treat acknowledgement as a waiver of Australian Consumer Law rights.
