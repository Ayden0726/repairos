# Workshop OS 3.1 — unresolved / external verification

## Blocked on Windows / hardware
- Full WinUI publish + Setup.exe on Ayden's PC (continue from tip; MSBuild path preferred)
- Visual QA vs mockups
- Physical Square Terminal pairing, payment, CONFIRMATION, SIGNATURE, QR display
- Printer / barcode / signature tablet verification

## Blocked on live integrations
- Square production OAuth + Devices API enablement / custom workflow beta flags
- Live SMS / email consent templates
- Public HTTPS tunnel or reverse proxy for `/consent/:token` on residential / Starlink CGNAT

## Partial in-tree
- Employee effective permissions wired for assertCan/permits; not every list endpoint audited for wholesale/margin filtering
- Training isolation uses a separate PGlite (or `TRAINING_DATABASE_URL`); Postgres without that URL uses an in-process memory sandbox
- ViewModels.cs still monolithic; Settings accent defaults aligned to `#F08460`
- Owner Settings UI for terms/warnings CRUD still pending
- Quote builder auto-apply + full visual redesign still pending
- Server-enforced consent prerequisites on status transitions still pending

## Legal
- Default consent terms remain labelled for Australian legal review
