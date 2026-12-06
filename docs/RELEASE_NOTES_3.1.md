# Workshop OS 3.1.0 — Consent & Polish

## Highlights
- **Effective permissions** — employee grant/deny overrides are enforced on the server (`permits` / `assertCan`), not only in the UI.
- **Temporary password hardening** — temps live only in `temp_password_*` with expiration; expired temps cannot authenticate via the primary password hash.
- **Forced setup gate** — sessions with `must_change_password` may only call allowlisted auth endpoints until permanent password setup completes.
- **Customer consent module** — terms templates, configurable warnings, consent requests, secure QR signing (`/consent/:token`), Square Terminal SIGNATURE with QR fallback, WinUI Consent tab, signed PDF + integrity hash.
- **Training isolation** — separate training database with demo seed and reset; live payments/SMS/email blocked; production customer/job rows stay unchanged.
- **Login polish** — optional PIN auto-submit (off by default); accent defaults `#F08460`.
- **Version line** — 3.1.0 Consent & Polish.

## Still in progress
See `docs/WOS31_IMPLEMENTATION_CHECKLIST.md` and `docs/UNRESOLVED_3.1.md` for full visual redesign, quote auto-apply, terms/warnings Settings CRUD, consent status gates, and hardware verification.
