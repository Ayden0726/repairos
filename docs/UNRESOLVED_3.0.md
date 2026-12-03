# Workshop OS 3.0 — unresolved / external verification

Items below are intentionally not marked complete on the master checklist. They require Windows hardware, live third-party credentials, or further UX polish beyond this Linux cloud environment.

## Blocked on Windows / hardware

- Full WinUI MSBuild, packaging, and signed installer
- Visual QA screenshots against supplied mockups (DPI, multi-monitor, touch)
- UX timing validation (PIN login, quick estimate, intake, pickup targets)
- Physical printer / barcode scanner / Square Terminal / signature tablet verification
- Touch target audit across all pages

## Blocked on live integrations

- Live Square payments (sandbox adapters exist; production confirmation needs Terminal + webhooks)
- Live SMS provider send verification
- Live email send verification (Resend/SendGrid/SMTP adapters implemented; need credentials + egress)
- Filebin tip-bundle republish (previously 507 Insufficient Storage)
- Website production cutover for TechBench NQ (contract documented; credentials owner-managed)

## Partial product polish still open

- Full page-by-page layout modernisation vs every mockup screen
- Further ApiClient / create-app modularisation of very large files
- Runtime enforcement of per-employee permission grant/deny overrides on every API call (templates + validation shipped; domain `can()` still role-based)
- Remapping Ctrl+K command palette (fixed accelerator; F-key subset customisable)
- Intake wizard step 6 still uses signing link rather than in-app pad (pickup/ticket pad shipped)
- Multi-location full data model (flag + settings exist)
- Payroll-grade shift/roster compliance (basic roster only)
- Auto-update installer pipeline

## Legal / compliance (owner review)

- Default Australian repair terms and warranty copy — for professional legal review
- GST/tax presentation — accountant review for TechBench NQ registration status
- Uncollected goods workflow notices — confirm against local requirements before relying on automation

## Artifacts available on the agent

- `/opt/cursor/artifacts/wos-3.0.0.bundle` — full git bundle
- `/opt/cursor/artifacts/workshop-os-3.0.0-source.zip` — lean source (~5.1MB, excludes `node_modules` / Electron / build outputs)
