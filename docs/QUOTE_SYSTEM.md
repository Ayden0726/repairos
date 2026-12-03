# Quote System (2.4.0 — Quote Desk)

Stages 1–6 of the Workshop OS quote redesign, plus the Quote Desk UI pass.

## 2.4.0 — Quote Desk UI

- Quotes nav opens a **dashboard** (not a permanent create form): KPI cards filter the table; ⋯ menu for open / issue / print / SMS / email / duplicate / archive.
- **New quote** and **Quick estimate** are modal panels on the desk; create opens the dedicated **Quote builder** page (two columns).
- Quick estimate converts to a formal draft (optional name) without re-entering brand/model/repair.
- `POST /api/quotes/:id/duplicate` copies lines into a new draft ticket.
- Settings → accent colour (workstation + quote PDF).

## Stage 1 — Catalogue & pricing engine

- Tables: `repair_services`, `part_qualities`, `labour_overrides`
- Settings → **Repair Catalogue & Pricing**
- Shared engine: markup + labour precedence + GST + diagnostic/deposit balance math
- APIs: `/api/repair-catalogue`, `/api/quotes/preview`, `/api/quotes/quick`

## Stage 2 — Desk, Quick Quote, formal ticket quote

- Quote KPIs + searchable list
- Quick Quote (no customer / no reservation)
- Formal New Quote + ticket quote editor with inventory search/scan
- Seed / select quality options on a draft quote

## Stage 3 — Documents & Windows printing

- Editable quote document settings (`/api/quote-document`) — validity, footer, warranty, accent
- Professional A4 PDF (light paper, shop details, options, acceptance block)
- Print center: per-workstation printer map (quotes / invoices / labels / receipts)
- Direct local Windows print: SumatraPDF → Adobe Reader → shell `print`/`printto` (Edge alone often fails)
- Print history: `/api/print-queue/history`

**Hardware note:** Install SumatraPDF (or Adobe) on the Windows PC for reliable silent PDF print. Physical USB/network printer behaviour must be verified on that PC.

## Stage 4 — Approvals, options, reservations, conversion

- Alternate repair options on a quote (`quote_options`) — seed from catalogue, select one
- Only the selected option’s parts/labour are written to quote lines
- Acceptance recording (`/api/jobs/:id/quote/accept-record`) — staff / verbal / portal / signature
- Portal approve always calls `approveQuote` (stock reservation) after recording acceptance
- Existing Issue → Approve → invoice + reservation path retained
- Quote-only → ticket convert retained for legacy rows; new quotes are floor tickets

## Stage 5 — Payments, messaging, analytics, public API

- Quote payment summary + suggested deposit on the ticket
- Existing Square Terminal checkout on invoice after approve
- Quote SMS (existing) + quote email templates (simulated until SMTP provider is configured)
- Owner hub quote analytics + CSV export (`/api/reports/quotes`, `/api/reports/quotes.csv`)
- Public catalogue + enquiry: `GET /api/public/repair-catalogue`, `POST /api/public/quote-enquiries`
- Repair bundles in catalogue (`/api/repair-bundles`)

**Hardware note:** Live Square Terminal deposit-from-quote charging still needs a paired terminal on site. Sandbox invoice checkout remains available.

## Stage 6 — Tests & docs

```bash
npm run test -w @workshop/server -- --run quote-system quote-complete
```

Covers markup math, labour overrides, catalogue, options seed/select, PDF, public enquiry, analytics CSV, print history.

## Migrations

`migrate()` calls `ensureQuoteSystemDefaults()` and `ensureQuoteCompleteSchema()`. Safe additive tables/settings; no deletes of shop data.

## Remaining hardware / provider work (cannot finish in cloud)

| Item | Why blocked here |
|------|------------------|
| Physical A4 / label printer | Needs Windows workstation + drivers |
| Live Square Terminal deposit UX | Needs paired hardware + production token |
| Real email delivery | Needs SMTP/API provider keys (templates + simulated send shipped) |
