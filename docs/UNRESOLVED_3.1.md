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
- Employee effective permissions wired for assertCan/permits; not every `can(role)` call site audited for response filtering
- Consent QR website shipped; WinUI Consent tab + Terminal action orchestration pending
- Training mode still shares production DB (flag-only isolation)
- ViewModels.cs still monolithic

## Legal
- Default consent terms remain labelled for Australian legal review
