# 1.2.45 plan — Devices → repairs → parts → quote approval

**Status:** planned only — not implemented yet.  
**Product goal:** home-shop simple: pick a device, only see repairs you offer for that device, find/add parts fast, and when a part must be ordered put a priced line on the quote for the customer to approve.

---

## Planned features (ship in 1.2.45)

### 1. Settings — “What I repair”
A simple list (Home Settings tab or under Shop) of:

| Device (brand + model / family) | Repairs you offer for it |
|---|---|
| iPhone 13 | Screen, battery, charging port |
| Samsung A54 | Screen, battery |
| … | … |

- Add device (from catalogue or free-text “family”: e.g. “iPhone 13”)
- Tick / add which repair services apply (from your service catalogue)
- Edit / remove without opening the big Services admin screen
- Backed by existing catalogue pieces where possible (`DeviceBrand` / `DeviceModel` + `ServicePricing` / catalogue services); add a **device ↔ service** link table if missing

### 2. New repair — only show matching repairs
When creating a repair:

1. Choose / confirm **device** first  
2. Repair / service picker shows **only** services linked to that device  
3. Optional “Show all services” for edge cases  
4. No hunting the full catalogue every time

### 3. Parts — easy find + add to inventory
On Parts (home) / Inventory:

- Fast search (name, SKU, device fitment)
- One-step **Add part** (name, cost, sell price, qty, optional device fit)
- Prefer fitment-aware results when a repair already has a device on the ticket

### 4. Order-needed part → quote line → customer approval
Flow:

1. On a repair/quote, mark a line as **Needs ordering** (or stock = 0 / “order in”)  
2. App attaches **supplier / product link + price** on the quote line  
3. Quote is sent / shown for **customer approval** (existing quote approval path)  
4. After approval, part stays linked so you can order / receive against that job  

Reuse existing quote lines (`QuoteLineInputDto` already has inventory / service / SKU fields); extend with order URL + “awaiting order” flag if needed.

---

## Ideas only (do **not** build yet)

1. **Photo of the broken device** on intake → suggest device model  
2. **Barcode / AliExpress / supplier paste** — paste a product URL, scrape title+price into the order line  
3. **Saved “kits”** per device (e.g. iPhone 13 screen kit = part + adhesive + tools consumable)  
4. **Low-stock auto “needs ordering”** when qty hits zero on an open job  
5. **Customer SMS** with approve/decline link for the quote  
6. **Price history** — last paid for this part on this device  
7. **Bench tablet mode** — big device buttons (iPhone / Samsung / Other) then repairs  
8. **Supplier shortlist** per part (cheapest / fastest)  
9. **Receive order** one tap → stock in + mark quote line fulfilled  
10. **Warranty template** auto-added when certain repairs are selected  

---

## Build order (when implementing)

1. Device↔repair links + Settings UI (“What I repair”)  
2. Filter New Repair service picker by device  
3. Parts search + quick-add  
4. Needs-ordering quote line + approval handoff  

Keep Home profile simple: one Settings section, short labels, no new pivot sprawl.
