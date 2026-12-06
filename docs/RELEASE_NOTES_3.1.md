# Workshop OS 3.1.0 — Consent & Polish

## Highlights
- **Effective permissions** — employee grant/deny overrides are enforced on the server (`permits` / `assertCan`), not only in the UI.
- **Temporary password hardening** — temps live only in `temp_password_*` with expiration; expired temps cannot authenticate via the primary password hash.
- **Customer consent module** — terms templates, configurable warnings, consent requests, secure QR signing website (`/consent/:token`), and public JSON sign APIs.
- **Version line** — 3.1.0 Consent & Polish.

## Still in progress
See `docs/WOS31_IMPLEMENTATION_CHECKLIST.md` and `docs/UNRESOLVED_3.1.md` for Square Terminal consent actions, WinUI Consent tab, training DB isolation, full visual redesign, and hardware verification.
