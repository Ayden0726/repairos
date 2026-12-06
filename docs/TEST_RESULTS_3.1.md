# Workshop OS 3.1 — test results

Executed in the cloud Linux environment on 2026-12-06 (UTC).

| Suite | Result |
|-------|--------|
| `packages/domain` vitest | **19 passed** (earlier run) |
| `server/test/consent-temp-auth.test.ts` | **4 passed** (temp expiry, deny overrides, QR consent sign + integrity hash + PDF + reuse blocked) |
| `server/test/approvals-training.test.ts` | **5 passed** (approvals, training toggle + isolated DB production-unchanged + payment/SMS 409s, storage locations) |
| `server/test/employees-v3.test.ts` | **5 passed** (earlier run) |
| `server/test/custom-roles.test.ts` | **2 passed** (earlier run) |

Windows WinUI publish and physical Square Terminal tests are **not** claimed here — see `UNRESOLVED_3.1.md`.
