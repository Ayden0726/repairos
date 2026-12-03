# TechBench NQ website integration

Workshop OS exposes a restricted integration surface for the public TechBench NQ website. Do **not** expose the workshop Postgres database or unrestricted internal APIs to the public internet.

## Principles

- Use short-lived or rotatable integration credentials (`website_integration` settings).
- Sign outbound webhooks (HMAC) and verify inbound webhook signatures.
- Treat every public action as untrusted input — validate, rate-limit, and idempotency-key mutations.
- Prefer reverse-proxy routes that only forward `/api/public/*` and `/portal/*` paths.
- Workshops on home internet / Starlink should use outbound polling or a tunnel you control — never open the database port.

## Typical capabilities

| Capability | Direction | Notes |
| --- | --- | --- |
| Online repair estimates | Website → Workshop | Maps to quick-estimate / catalogue pricing; never invent compatibility |
| Device sell / buy-back estimates | Website → Workshop | Preliminary only until staff confirms |
| Booking requests | Website → Workshop | Creates appointment draft; staff converts |
| Contact enquiries | Website → Workshop | Stored as notifications / CRM notes |
| Repair tracking | Customer portal link | Non-guessable tokens with expiry |
| Quote approval | Customer portal | Versioned terms + selected option |
| Refurbished listings | Workshop → Website | Only `ready_for_sale` / `listed`; pull sold/reserved offline |

## Suggested public endpoints (configure carefully)

These names document the intended contract. Enable only what you publish in Settings → Website Integration.

- `POST /api/public/estimates/repair` — brand, model, service, quality → estimated AUD total + duration
- `POST /api/public/estimates/buyback` — model, condition → estimated offer range
- `POST /api/public/bookings` — customer + slot request
- `POST /api/public/contact` — enquiry body
- `GET /api/public/refurb` — published refurbished units (no seller PII, no wholesale costs)
- `GET /portal/:token` — customer portal (existing)

Authentication: `Authorization: Bearer <integration_token>` or signed query for read-only listings.

## Webhook events (Workshop → Website)

| Event | When |
| --- | --- |
| `refurb.listed` / `refurb.unlisted` / `refurb.sold` | Stock availability changes |
| `booking.confirmed` | Staff confirms website booking |
| `quote.issued` | Optional if website hosts quote UX |

Include `idempotencyKey`, `occurredAt`, and HMAC signature header. Retry with backoff on non-2xx; stop after configured attempts and surface an integration failure notification.

## Security checklist

- [ ] HTTPS only
- [ ] Rotate integration tokens after staff changes
- [ ] Separate production vs sandbox credentials
- [ ] No wholesale costs, internal notes, or other customers in public payloads
- [ ] Rate limits on estimate and booking endpoints
- [ ] Portal tokens are not derived from job numbers alone

## Remaining verification

Live website wiring, DNS, and production webhook delivery require TechBench NQ hosting credentials and cannot be fully verified in this development environment.
