# Workshop OS 3.1 — test results

Executed in the cloud Linux environment on 2026-12-06 (UTC).

| Suite | Result |
|-------|--------|
| `packages/domain` vitest | **19 passed** |
| `server/test/consent-temp-auth.test.ts` | **4 passed** (temp expiry, deny overrides, QR consent sign + reuse blocked) |
| `server/test/employees-v3.test.ts` | **5 passed** |
| `server/test/custom-roles.test.ts` | **2 passed** |

Windows WinUI publish and physical Square Terminal tests are **not** claimed here — see `UNRESOLVED_3.1.md`.
