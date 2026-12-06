# Workshop OS 3.1 — Implementation Checklist

Track every 3.1 master-prompt requirement. Mark **done** only when implemented (not planned).

Legend: `[ ]` pending · `[~]` partial · `[x]` done · `[!]` blocked on hardware/external

## Meta
- [x] Checklist created
- [x] Version 3.1.0 / Consent & Polish
- [ ] Full Windows client build verified on Windows
- [ ] Release package + Filebin tip
- [ ] Updated docs (consent, Square pairing, employees, backup)
- [ ] TEST_RESULTS_3.1.md with executed counts

## 1. Inspect / gap map
- [x] Reviewed 3.0 checklist, UNRESOLVED, tests, release notes
- [x] Identified runtime permission gap + temp-password expiration bypass
- [x] Identified consent system as net-new beyond intake link signatures

## 2–4. Permissions, accounts, temp passwords
- [x] Domain `resolveEffectivePermissions` (deny wins)
- [x] Actor carries effective `permissions`; `assertCan` / `permits` honour overrides
- [x] Temp password stored only in `temp_password_*`; primary hash unusable until setup
- [x] Login verifies temp + expiration on every password auth path
- [x] PIN blocked while `must_change_password`
- [ ] Multiple assigned custom roles on one employee (schema still single overrides blob)
- [ ] Financial limits + location restrictions enforced on every money/location API
- [ ] Response filtering for wholesale/margins on every list endpoint audit
- [ ] Regression tests: expired temp, deny overrides, self-elevation blocked

## 5. Login / switching polish
- [~] Enter-to-submit / staff cards exist from 3.0
- [ ] Auto-focus PIN, optional 6-digit auto-submit (off by default), clearer loading

## 6. Training isolation
- [~] Training mode flag disables live payments/SMS/email
- [ ] Isolated training database / resettable demo data (not sharing mutable production rows)

## 7–8. Visual redesign + navigation
- [~] Dark tokens partially applied
- [ ] Full mockup-aligned redesign of every major page
- [~] Collapsible categorized sidebar from 3.0

## 9–10. Quote builder + quick estimate
- [~] Quote builder exists; still has manual apply/search steps
- [ ] Auto labour/parts/duration on model+service select
- [ ] Quick estimate ~15s anonymous flow polish

## 11. Architecture split
- [ ] Split ViewModels.cs into feature files
- [ ] Independent QuoteBuilderViewModel
- [~] Backend feature modules continue

## 12–15. Intake + consent core
- [~] 7-step intake exists
- [x] Consent schema: terms templates, warnings, consent_requests
- [x] Default AU draft terms + example warnings (legal-review labelled)
- [x] Create/list/cancel consent APIs
- [x] QR public signing page `/consent/:token` + JSON APIs
- [ ] Owner Settings UI for terms/warnings CRUD
- [ ] Repair ticket Consent tab in WinUI
- [ ] Mandatory consent gates on status transitions
- [ ] Signed consent PDF generation
- [ ] Integrity hash retained on signed snapshots (hash at request time; re-hash on sign)

## 16–22. Square account / Terminal / consent actions
- [~] Existing Square payment + device pairing retained
- [ ] Guided OAuth / location wizard polish
- [ ] Devices API pairing wizard UX
- [ ] Workstation Terminal assignment polish
- [ ] Terminal CONFIRMATION + SIGNATURE consent actions (capability-detected)
- [ ] Live Terminal consent status panel
- [!] Physical Terminal acceptance tests

## 23–28. QR / fallback / local pad / realtime
- [x] Secure random token (hashed), expiry, one-time use
- [~] Automatic fallback messaging (API ready; WinUI wiring pending)
- [x] Mobile-friendly signing website (basic TechBench-styled page)
- [ ] Public tunnel / reverse-proxy deployment guide
- [ ] Realtime WinUI consent status (poll/events)
- [~] Local pad exists on pickup/ticket; wire to consent_requests

## 29–32. Storage, PDF, ticket tab, requirements
- [~] Immutable document_json + document_hash on request
- [ ] PDF attach/email/print
- [ ] Consent & Documents tab
- [ ] Server-enforced consent prerequisites by service

## 33–40. Payments, POS, inventory, refurb, remaining 3.0, print, comms, backup
- [~] Portal deposit security from 3.0 retained
- [ ] POS two-column polish completion
- [ ] Inventory concurrency + remaining 3.0 gaps
- [ ] Refurb record completeness
- [ ] Printer discovery / consent QR print
- [ ] Consent SMS/email templates
- [ ] Backup includes consent PDFs/signatures — verify restore

## 41–45. Performance, security, settings, setup, packaging
- [ ] Async/perf pass
- [~] Security review in progress (auth/consent tokens)
- [ ] Settings categories for Consent / Square Terminals
- [ ] First-run includes consent + Square steps
- [ ] Packaging / Electron workspace cleanup / CI

## 46–50. Tests + hardware + visual QA + Square docs
- [ ] Automated consent suite
- [ ] Auth/payment/inventory regression suite updated
- [!] Physical Square Terminal checklist execution
- [ ] Windows visual QA screenshots
- [ ] Square setup + consent configuration guides

## Unresolved (carry forward)
See `docs/UNRESOLVED_3.1.md`.
