# Workshop OS 3.0 — automated test results

Environment: Linux cloud agent (PGlite in-memory). Windows client compile not available here.

Last full server run: **28 files / 75 tests passed** (`npm test` in `server/`).

## Passing suites

| Suite | Result |
| --- | --- |
| `acceptance.test.ts` | pass |
| `employees-v3.test.ts` | pass |
| `custom-roles.test.ts` | pass |
| `mfa-login.test.ts` | pass |
| `mfa-optional.test.ts` | pass |
| `portal-deposit-security.test.ts` | pass |
| `approvals-training.test.ts` | pass |
| `cash-register.test.ts` | pass |
| `inventory-locations.test.ts` | pass |
| `break-even.test.ts` | pass |
| `public-api.test.ts` | pass |
| `qc-gate-discounts.test.ts` | pass |
| `customer-display.test.ts` | pass |
| `customer-duplicates.test.ts` | pass |
| `pickup-desk.test.ts` | pass |
| `privacy-retention.test.ts` | pass |
| `job-signature.test.ts` | pass |
| `custom-roles.test.ts` | pass |
| `system-health.test.ts` | pass |
| `quote-system.test.ts` / `quote-complete.test.ts` | pass |
| `experience.test.ts` / `shop-features.test.ts` / `counter-hub.test.ts` | pass |
| `techbench-nq.test.ts` / other unit suites | pass |

## Coverage highlights

- Portal deposits stay `pending` until staff confirmation; card path rejected
- Employee temp password, setup, reset, session revoke; MFA login challenge
- Approvals create/list/decide; training mode blocks live channels
- Cash open/move/close variance
- Storage location seed + assign
- Public website estimate/contact with integration token
- Break-even math; system health detail + weak owner password guard
- QC gate: post checks, testing status, authorised exception, handover guard
- Discount stacking settings + employee financial limits; store credit audit
- Customer display approve/sign with idempotent quote approval
- Customer duplicate detection + safeguarded merge
- Customer display / offline / personal-account migration docs present

## Not verified here

- WinUI rendering / DPI / mockup screenshots (requires Windows)
- Live Square Terminal, printers, SMS/email providers (adapters implemented; live send needs credentials + egress)
- Filebin tip-bundle publish (Filebin returned 507 Insufficient Storage previously)
- Windows client MSBuild / packaging on this Linux host

Artifact copies on the agent: refresh under `/opt/cursor/artifacts/` after packaging steps.
