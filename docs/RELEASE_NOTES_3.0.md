# Workshop OS 3.0 — release notes

Codename: **Foundation** · Version **3.0.0**

## Shipped in this stream

### Shell & UX
- Dark design tokens and shared WinUI styles; light/system theme + accent; compact/comfortable density; reduced-motion preference
- Collapsible categorized sidebar with module-aware visibility (never overrides RBAC)
- Header chrome: Ctrl+K search, notifications, lock, quick-create, open-record tabs, breadcrumbs, pin favourites
- Role-aware home dashboard; system health in Help/Settings; client/server update status surface
- First-run setup wizard (resume-safe); searchable Settings categories
- Technician full-screen bench job sheet; streamlined pickup desk

### People & security
- Personal employee accounts with temporary passwords, mandatory setup, PIN/password login
- MFA optional (TOTP) with login challenge for password and PIN paths
- Expanded roles (manager, inventory, accounts, trainee) with domain permission matrix
- Employee management + My Profile; owner password/PIN reset with session revoke
- Manager approval requests API; training mode disables live payments/SMS/email
- Offline sync hardening (employee-scoped queue/cache; financial denylist; session revalidation)
- DPAPI secure token storage on Windows; weak owner password guard on setup
- Personal account migration guide

### Quotes, repairs, POS
- Quote builder ViewModel; diagnostic fee from settings; QC gate before ready/handover
- Portal deposit security (pending-only + staff confirm) + regression tests
- Customer-facing display sessions (`/d/:token`) for quote review/sign
- Discount stacking rules; store credit audit; cash register open/move/close
- Intake 7-step wizard; kanban board with allowed transitions; pickup desk API

### Inventory & refurb
- Storage locations (A01-style) with part assignment; reorder suggestions API
- Refurb profitability dashboard + marketplace draft / public listings
- Buy-back quote workflows retained

### Integrations & ops
- Website integration settings + public estimate/contact/refurb endpoints
- Email provider settings (Resend/SendGrid HTTP + optional SMTP); quote email records real delivery status
- Notification read/unread tracking; workstation profiles API
- Owner break-even planner; privacy retention policy API
- Customer duplicate detection + safeguarded merge
- Docs: hardware, website, permissions, backup/recovery, migration, master checklist

## Automated verification

Server suite on Linux/PGlite: **70 tests / 25 files passing** (see `docs/TEST_RESULTS_3.0.md`).

## Still external / Windows verification

- Full page-by-page visual match to supplied mockups on a Windows render
- WinUI MSBuild / signed installer on a Windows host
- Live Square Terminal, printers, SMS/email provider credentials and egress
- UX timing targets measured on workshop hardware
- Legal/tax compliance review of default AU repair terms
- Filebin tip-bundle when storage allows (lean source zip + git bundle in agent artifacts)

Do not treat unverified hardware or live payment rails as production-proven until tested on TechBench NQ workstations.
