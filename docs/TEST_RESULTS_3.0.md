# Workshop OS 3.0 — automated test results

Environment: Linux cloud agent (PGlite in-memory). Windows client compile not available here.

## Passing suites (latest run)

| Suite | Result |
| --- | --- |
| `portal-deposit-security.test.ts` | pass |
| `employees-v3.test.ts` | pass |
| `approvals-training.test.ts` | pass |
| `cash-register.test.ts` | pass |
| `inventory-locations.test.ts` | pass |
| `break-even.test.ts` | pass |
| `public-api.test.ts` | pass |
| `qc-gate-discounts.test.ts` | pass |
| `acceptance.test.ts` (ready QC status) | pass |

## Coverage highlights

- Portal deposits stay `pending` until staff confirmation; card path rejected
- Employee temp password, setup, reset, session revoke
- Approvals create/list/decide; no silent replay
- Cash open/move/close variance
- Storage location seed + assign
- Public website estimate/contact with integration token
- Break-even math unit test
- QC gate: post checks, testing status, authorised exception, handover guard
- Discount stacking settings + employee financial limits; store credit audit + non-negative redeem

## Not verified here

- WinUI rendering / DPI / mockup screenshots (requires Windows)
- Live Square Terminal, printers, SMS/email providers
- Filebin tip-bundle publish (Filebin returned 507 Insufficient Storage at time of write)
- Full `npm test` of every legacy suite in one shot after every commit (targeted WOS3 suites green)

Artifact copies on the agent: `wos-3.0.0.bundle`, `workshop-os-3.0.0-source.zip` under `/opt/cursor/artifacts/`.
