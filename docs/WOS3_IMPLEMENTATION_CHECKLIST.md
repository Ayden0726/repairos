# Workshop OS 3.0 — Implementation Checklist

Track every master-prompt requirement. Mark **done** only when implemented (not planned).

Legend: `[ ]` pending · `[~]` partial · `[x]` done · `[!]` blocked on hardware/external

## Meta / delivery
- [x] Master checklist created in repo
- [~] Version line 3.0.0 / codename
- [ ] Full Windows client build verified on Windows
- [ ] Release package + Filebin bundle
- [~] Updated README / install / hardware / backup / permissions / website docs
- [x] Test results summary (`docs/TEST_RESULTS_3.0.md`)
- [~] Release artifacts (git bundle + lean source zip in agent artifacts; Filebin upload blocked by 507)

## 1. Architecture
- [~] Retain WinUI + Fastify + Postgres + Square + domain
- [x] Electron (`desktop/`) inspected — legacy counter UI; WinUI is primary; do not dual-maintain business logic
- [~] Split large ViewModels / create QuoteBuilderViewModel
- [~] Feature API modules (employees-v3, …)
- [~] ApiClient / create-app further modularisation (many feature modules extracted: employees-v3, approvals, cash-register, customer-display, custom-roles, system-health, privacy-retention, public-api, …; create-app still large)

## 2. Visual redesign
- [~] Dark theme tokens (#10151C / #19212B / #F08460 …) + Light / System / accent on Settings Appearance
- [~] Shared styles (page title, cards, density-aware control heights via design tokens)
- [ ] Full page-by-page layout modernisation vs mockups
- [~] Compact/comfortable density, high-contrast, reduced motion (Settings Appearance + `UiPreferencesService`; shell toasts respect reduced motion; not all pages restyled)
- [ ] Touch target audit

## 3. Navigation
- [~] Collapsible sidebar categories
- [x] Header: search, notifications, lock (bell unread badge, mark-all + per-user read sync, role-filtered deep links; search/lock unchanged)
- [x] Quick-create menu (header **Create** flyout; RoleAccess + module-aware sidebar)
- [x] Open-record tabs (recent jobs/customers in header strip; persisted in local settings)
- [x] Pin favourites (nav page pins in pane footer; local `client-settings.json`)
- [x] Breadcrumbs (section › page › detail in header chrome)

## 4. Operating modes
- [x] Settings: home / small / retail / multi-location + module toggles
- [x] Enforce module visibility in nav without overriding permissions (Shell `ModuleNav`; RBAC unchanged server-side)

## 5–13. Employees, login, RBAC, approvals, profile
- [x] Personal employee schema + create/reset/setup APIs
- [x] Login Enter-to-submit, staff cards, busy guard
- [x] Mandatory first-login setup screen (client AccountSetupPage)
- [x] Owner reset password UI (EmployeesPage) + session revoke on server
- [x] Expanded roles (manager, inventory, accounts, trainee) in domain
- [x] Custom roles + overrides + financial limits (custom_roles table, Settings → Roles editor, delegation checks; builtin owner fixed; enforcement remains role-based server-side with override payload validation)
- [x] Employee management dashboard (EmployeesPage)
- [~] Manager approval workflow (approval_requests API)
- [x] My Profile page (password/PIN/theme/lock/switch) + `/api/auth/me/password`

## 14. Role dashboards
- [x] Home dashboard role chrome, approvals, profit/stock cards gated by RoleAccess
- [x] Full widget customisation per role (rearrange/hide/restore) — local `client-settings.json` per employee id; role permission gate before fetch; Home **Customize** panel

## 15–17. Search, shortcuts, barcode
- [x] Ctrl+K command palette (Shell overlay + /api/search)
- [x] Global search API (customers/jobs/quotes/parts)
- [x] Shortcut guide in Help + shell F1–F4/F6/F8/F9/F12 handlers; F1–F8 overrides in client-settings.json (F9/F12 locked; Help search + Settings editor)
- [~] Central barcode wedge service (BarcodeWedge)

## 18–26. Catalogue, quotes, pricing, diagnostics, docs
- [~] Existing catalogue retained
- [~] Quotes dashboard (2.4 desk) retained/improved
- [~] Quote builder page; dedicated VM
- [~] Quick estimate convert
- [~] Remove hardcoded A$30 diagnostic UI; use settings fee
- [x] Portal deposit no longer auto-confirms without verification (+ confirm-deposit + tests)
- [x] Issue Quote single action flyout polish (Quote builder + quote desk flyouts; print/PDF/SMS/email/customer display via existing APIs)
- [~] Pricing engine centralisation audit (existing quote-system retained)

## 27–32. Repairs, intake, ticket, tech, QC, pickup
- [~] Job detail TabView
- [x] Kanban repair board (JobsPage board/table toggle; allowed transitions only)
- [x] Intake wizard redesign (7-step New Ticket: customer → device → fault → condition → quote/fee → terms → create)
- [x] Technician full-screen job sheet (`BenchJobSheetPage` reuses `JobDetailViewModel`; tech/trainee routes via `JobNavigation`; manager+ may open; full ticket link)
- [x] QC gate enforcement polish
- [x] Pickup streamlining (`GET /api/pickup-desk`, WinUI pickup desk panel on `PickupPage`: lookup/scan, identity/QC/balance/warranty/parts, payment + signature link + gated handover with balance acknowledgement; server blocks unpaid release without `payments.take` approval)

## 33–36. POS, Square, portal payments, cash
- [~] Existing POS + Square retained
- [x] Portal deposit fallback that inserts confirmed payments removed
- [x] Portal deposit regression tests
- [x] Cash register module (API + Settings/POS WinUI + tests)

## 37–43. Inventory, locations, PO, refurb, buy-back
- [~] Existing inventory/refurb/buy-back retained
- [x] Location bin system (storage_locations + part assign + client picker)
- [~] Auto-reorder suggestions API (`/api/inventory/reorder-suggestions`)
- [x] Supplier workspace polish — **Suppliers** WinUI page (search, directory from `GET /api/suppliers`, open PO summary + receive); Parts ETA search + navigation cross-links
- [x] Refurb profitability + listings — `GET /api/refurb/dashboard` + ageing on **Refurb** page; marketplace draft + generate listing on unit (no new server work this pass)

## 44–52. Customers, bookings, warranty, signatures, portal, website, comms, notifications
- [~] Existing customers/calendar/portal/SMS retained
- [x] Duplicate merge (`GET /api/customers/duplicates` + safeguarded merge)
- [~] Signature capture redesign (WinUI InkCanvas pad on pickup desk + job ticket dialog; `POST /api/jobs/:id/signatures` → existing `saveSignature` / `terms_version_id`; signing links + customer display unchanged; intake wizard step 6 still link-only; not exercised on physical Windows/touch hardware)
- [x] Customer display mode (`/d/:token` short-lived tablet sessions)
- [x] Real email provider wiring (Resend/SendGrid HTTP + optional SMTP/nodemailer; quote email uses delivery status; live provider verification still external)
- [x] Notification centre read/unread + mark-all API (WinUI bell wired to `GET/POST /api/notifications*`; server dedupe on `dedupe_key`; local category mute in Settings)
- [x] Website integration settings API + public estimate/contact/refurb endpoints + contract doc

## 53–57. Expenses, finance, goals, ops reports, credit/promos
- [~] Owner hub / expenses exist
- [x] Break-even calculator API + Settings UI (owner-only; estimates labelled)
- [x] Store credit audit polish
- [x] Discount stacking rules

## 58–62. Hardware, workstations, settings, setup wizard, AU config
- [~] Print centre / printers exist
- [~] Workstation profiles API (owner/front_counter/bench/inventory/kiosk)
- [x] Searchable settings categories (filter box on Settings page)
- [x] First-run wizard refresh
- [~] AUD / Brisbane / ABN / GST settings exist
- [x] Hardware setup guide documented (verification pending on real devices)
- [x] Website integration contract documented

## 63–68. Security, privacy, audit, concurrency, offline, backup
- [~] DPAPI / secure token storage
- [x] Portal payment security fix (no confirmed insert on failed portal deposit; staff confirm + regression tests)
- [x] MFA optional (TOTP enrol/confirm/disable; password and PIN login issue MFA challenge; `/api/auth/mfa/verify`; WinUI login step)
- [x] Retention policies API + owner Settings UI (`GET/PUT /api/privacy/retention`; financial/warranty/audit never auto-deleted)
- [x] Offline sync hardening (employee-scoped queue + cache; denylist for payments/admin; session revalidation before flush; clear on logout/switch)
- [x] Backup & recovery centre in Settings (owner: schedule, backup now, history, restore-test warning, docs/BACKUP_RECOVERY.md link); Owner hub unchanged

## 69–72. Multi-location, shifts, training, help
- [~] Multi-location flag via business-mode (full data model later)
- [~] Roster/shifts partial (Counter Pack)
- [x] Training mode API + Settings UI (disables live payments/SMS/email when enabled)
- [x] Help page scaffold

## 73–80. Performance, health, updates, UX targets, visual QA, tests, migration, delivery
- [~] Pagination / virtualisation audit — `limit`+`offset` on `GET /api/jobs`, `/api/customers`, `/api/parts`, `/api/inventory`, `/api/quotes` (WinUI callers pass defaults); quote deck status filter still in-memory on the fetched page; customer job history / audit log lists still unbounded; WinUI virtualisation not audited
- [x] System health dashboard
- [~] Update UX (Settings + Help: client/server versions, health + client-update API, release notes path, signing note; auto-update/installer still external)
- [ ] UX timing validation on Windows
- [ ] Visual QA screenshots
- [~] Expanded automated tests (employees, portal deposit, QC gate, discount stacking)
- [x] Migration guide for personal accounts (`docs/PERSONAL_ACCOUNT_MIGRATION.md`)
- [~] Final delivery package (git bundle + lean source zip in agent artifacts; `docs/UNRESOLVED_3.0.md`; Windows installer / Filebin still external)
