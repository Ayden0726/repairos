import { afterAll, beforeAll, describe, expect, it } from "vitest";
import { openMemory } from "../src/db.js";
import type { Db } from "../src/db.js";
import {
  assignPartLocation,
  listLocations,
  upsertLocation,
} from "../src/inventory-locations.js";
import { id } from "../src/util.js";

let db: Db;

beforeAll(async () => {
  db = await openMemory();
});

afterAll(async () => {
  // PGlite memory db drops with process; no explicit close required.
});

describe("inventory-locations", () => {
  it("seeds sample A01-style cabinets when empty", async () => {
    const { locations } = await listLocations(db);
    expect(locations.length).toBeGreaterThanOrEqual(3);
    const codes = locations.map((l) => l.code);
    expect(codes).toContain("A01");
    expect(codes).toContain("A01-01");
    expect(codes).toContain("B02-01");
  });

  it("upserts a location and assigns it to a part", async () => {
    const loc = await upsertLocation(db, {
      code: "c03-01",
      name: "Shelf C03-01",
      kind: "shelf",
    });
    expect(loc.code).toBe("C03-01");
    expect(loc.kind).toBe("shelf");

    const partId = id();
    await db.query(
      `INSERT INTO parts(id, sku, barcode, name, cost_cents, bin, reorder_point, on_hand, reserved, gst_treatment, active)
       VALUES ($1,$2,$3,'Test OLED',1000,'',0,0,0,'inclusive',1)`,
      [partId, `SKU-${partId.slice(0, 8)}`, `BC-${partId.slice(0, 8)}`],
    );

    const assigned = await assignPartLocation(db, partId, loc.id);
    expect(assigned.locationId).toBe(loc.id);
    expect(assigned.locationCode).toBe("C03-01");

    const row = await db.query<{ location_id: string }>(`SELECT location_id FROM parts WHERE id = $1`, [partId]);
    expect(row[0]?.location_id).toBe(loc.id);

    const cleared = await assignPartLocation(db, partId, null);
    expect(cleared.locationId).toBeNull();
    expect(cleared.locationCode).toBeNull();
  });

  it("patches an existing location via upsert", async () => {
    const created = await upsertLocation(db, {
      code: "D10",
      name: "Cabinet D10",
      kind: "cabinet",
    });
    const updated = await upsertLocation(db, {
      id: created.id,
      code: "D10",
      name: "Cabinet D10 (front)",
      kind: "cabinet",
      active: true,
    });
    expect(updated.id).toBe(created.id);
    expect(updated.name).toBe("Cabinet D10 (front)");
  });
});
