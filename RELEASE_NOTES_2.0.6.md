# Workshop OS 2.0.6 — Quote Bench

Restores the full counter quoting flow on WinUI (matching the Electron ticket) and tightens it.

## Quote bench (WinUI job detail)

- Scan part → labour chooser when more than one repair service matches (or none)
- Authorised labour entry for owners/admins
- Line list with kind labels, +1 qty, and remove on draft quotes
- Live summary: parts, labour, discount, GST, total
- Discount line (dollars) on drafts
- Issue / approve / decline with clearer status copy (version + expiry)
- Quote PDF queue and Quote SMS
- Reissue from the quote panel
- Fresh-approval banner when the issued quote outruns the last approval

## API

- `DELETE /api/jobs/:id/quote/lines/:lineId` — remove a draft line
- `PATCH /api/jobs/:id/quote/lines/:lineId` — bump part/consumable qty
- Scan 409 responses now include `code: labour_required`, matching `choices`, and the barcode

## Desktop (Electron)

- Same labour choices from the API payload
- Discount form + remove line on drafts
- Discount shown in the totals
