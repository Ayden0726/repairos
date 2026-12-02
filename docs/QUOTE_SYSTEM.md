# Quote System (2.0.21 — Quote Engine)

Stage 1–2 slice of the Workshop OS quote redesign.

## What shipped

### Repair Catalogue & Pricing (owner / admin)

- Database tables: `repair_services`, `part_qualities`, `labour_overrides`
- Seeded phone/tablet/computer repair defaults and part qualities (Soft OLED, Hard OLED, Genuine, etc.)
- Settings → **Repair Catalogue & Pricing**
  - Repair types (labour $, minutes, enable/disable)
  - Part qualities
  - Device labour overrides (e.g. Apple iPhone 15 Pro screen = $90)

### Central pricing engine

- `server/src/quote-system.ts`
- Markup: buy cost + configurable % (default 10%) → sell price
- Labour precedence: quote override → model override → default service labour
- GST-aware totals for AU registered shops
- Diagnostic / deposit credits reduce **balance**, not the quote total twice
- Issued/accepted quote snapshots remain on existing quote lines (engine used for previews and Quick Quote)

### Quote desk

- Summary cards: draft, awaiting, accepted, declined, expired, outstanding value, acceptance rate
- Searchable quote list with open / print actions
- **Quick Quote**: estimate without creating a customer, reservation, or ticket
- **New quote**: formal floor quote ticket (existing create flow)
- Convert Quick → formal by copying the estimate into the new-quote brief

### APIs

| Method | Path | Purpose |
|--------|------|---------|
| GET | `/api/repair-catalogue` | Full catalogue |
| PUT | `/api/repair-catalogue/services` | Create/update repair type |
| PUT | `/api/repair-catalogue/qualities` | Create/update part quality |
| PUT | `/api/repair-catalogue/labour-overrides` | Model labour override |
| POST | `/api/quotes/preview` | Live pricing math |
| POST | `/api/quotes/quick` | Quick estimate |
| GET | `/api/quotes/stats` | Desk KPIs |
| GET | `/api/public/repair-catalogue` | Website-safe public catalogue (no costs/suppliers) |

## Migrations

`migrate()` in `server/src/db.ts` calls `ensureQuoteSystemDefaults()`. Existing shops get tables + seed rows only when empty. No destructive deletes.

## Remaining (later stages)

- Alternate options persisted on one formal quote document
- Bundles / discount limits / manager approval
- Native Windows print pipeline polish + per-workstation printer map
- Online customer approval tokens + signatures
- Inventory reservation edge cases already partially exist on Approve
- Square deposit-from-quote UX, SMS/email templates for quotes, analytics CSV
- Hardware tests that need a physical printer / Square Terminal

## Tests

```bash
npm run test -w @workshop/server -- --run quote-system
```
