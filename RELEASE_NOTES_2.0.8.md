# Workshop OS 2.0.8 — Shop Hardware

Square Terminal pairing and broader print/receipt tooling for the counter PC.

## Square Terminal

- Save Square **access token**, **location ID**, and sandbox/production in Settings
- **Verify account** against Square Locations
- **Pair Terminal** creates a real Square device code (enter it on the Terminal)
- **Refresh pairing** picks up the device ID after the code is accepted
- Owner records a **physical Terminal test** before live charges unlock
- Sandbox practice Terminal still works with no token

## Print

- New **Print** nav page: queue job label, test label, quote, invoice, receipt by job number
- Ticket actions: job label, test label, quote / invoice / receipt PDF
- Print queue retry / cancel
- New `GET /api/jobs/:id/receipt.pdf`
