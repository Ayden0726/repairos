/**
 * Workshop OS 3.0 — hierarchical inventory storage locations
 * (store → room → cabinet → shelf/drawer → bin).
 */
import type { Db, Row } from "./db.js";
import { HttpError, id, many, nowIso, num, one, str } from "./util.js";

export const LOCATION_KINDS = ["store", "room", "cabinet", "shelf", "drawer", "bin"] as const;
export type LocationKind = (typeof LOCATION_KINDS)[number];

export type StorageLocation = {
  id: string;
  code: string;
  name: string;
  kind: LocationKind;
  parentId: string | null;
  active: boolean;
  createdAt: string;
};

export type UpsertLocationInput = {
  id?: string;
  code: string;
  name: string;
  kind: LocationKind;
  parentId?: string | null;
  active?: boolean;
};

function publicLocation(row: Row): StorageLocation {
  return {
    id: str(row.id),
    code: str(row.code),
    name: str(row.name),
    kind: str(row.kind) as LocationKind,
    parentId: row.parent_id == null || row.parent_id === "" ? null : str(row.parent_id),
    active: num(row.active) === 1,
    createdAt: str(row.created_at),
  };
}

export async function ensureInventoryLocationsSchema(db: Db): Promise<void> {
  await db.exec(`
    CREATE TABLE IF NOT EXISTS storage_locations (
      id TEXT PRIMARY KEY,
      code TEXT NOT NULL UNIQUE,
      name TEXT NOT NULL,
      kind TEXT NOT NULL,
      parent_id TEXT,
      active INTEGER NOT NULL DEFAULT 1,
      created_at TEXT NOT NULL
    )
  `);
  await db.exec(`ALTER TABLE parts ADD COLUMN IF NOT EXISTS location_id TEXT`);
  await db.exec(`CREATE INDEX IF NOT EXISTS parts_location_id_idx ON parts(location_id)`);
  await seedSampleCabinetsIfEmpty(db);
}

async function seedSampleCabinetsIfEmpty(db: Db): Promise<void> {
  const existing = await one<{ n: number }>(db, `SELECT COUNT(*)::int AS n FROM storage_locations`);
  if (num(existing?.n) > 0) return;

  const at = nowIso();
  const samples: { id: string; code: string; name: string; kind: LocationKind; parentId: string | null }[] = [
    { id: id(), code: "A01", name: "Cabinet A01", kind: "cabinet", parentId: null },
    { id: id(), code: "A01-01", name: "Shelf A01-01", kind: "shelf", parentId: null },
    { id: id(), code: "A01-02", name: "Shelf A01-02", kind: "shelf", parentId: null },
    { id: id(), code: "B02", name: "Cabinet B02", kind: "cabinet", parentId: null },
    { id: id(), code: "B02-01", name: "Drawer B02-01", kind: "drawer", parentId: null },
  ];
  // Wire A01 children after ids exist.
  samples[1]!.parentId = samples[0]!.id;
  samples[2]!.parentId = samples[0]!.id;
  samples[4]!.parentId = samples[3]!.id;

  for (const loc of samples) {
    await db.query(
      `INSERT INTO storage_locations(id, code, name, kind, parent_id, active, created_at)
       VALUES ($1,$2,$3,$4,$5,1,$6)`,
      [loc.id, loc.code, loc.name, loc.kind, loc.parentId, at],
    );
  }
}

export async function listLocations(db: Db, opts?: { activeOnly?: boolean }): Promise<{ locations: StorageLocation[] }> {
  const activeOnly = opts?.activeOnly !== false;
  const rows = activeOnly
    ? await many(db, `SELECT * FROM storage_locations WHERE active = 1 ORDER BY code`)
    : await many(db, `SELECT * FROM storage_locations ORDER BY code`);
  return { locations: rows.map(publicLocation) };
}

export async function upsertLocation(db: Db, input: UpsertLocationInput): Promise<StorageLocation> {
  const code = input.code.trim().toUpperCase();
  const name = input.name.trim();
  const kind = input.kind;
  if (!code) throw new HttpError(400, "Location code is required.");
  if (!name) throw new HttpError(400, "Location name is required.");
  if (!LOCATION_KINDS.includes(kind)) throw new HttpError(400, "Invalid location kind.");

  const parentId = input.parentId === undefined || input.parentId === "" ? null : input.parentId;
  if (parentId) {
    const parent = await one(db, `SELECT id FROM storage_locations WHERE id = $1`, [parentId]);
    if (!parent) throw new HttpError(400, "Parent location not found.");
  }

  const active = input.active === false ? 0 : 1;

  if (input.id) {
    const existing = await one(db, `SELECT * FROM storage_locations WHERE id = $1`, [input.id]);
    if (!existing) throw new HttpError(404, "Location not found.");
    if (parentId === input.id) throw new HttpError(400, "Location cannot be its own parent.");
    const clash = await one(db, `SELECT id FROM storage_locations WHERE code = $1 AND id <> $2`, [code, input.id]);
    if (clash) throw new HttpError(409, "That location code is already in use.");
    await db.query(
      `UPDATE storage_locations SET code = $2, name = $3, kind = $4, parent_id = $5, active = $6 WHERE id = $1`,
      [input.id, code, name, kind, parentId, active],
    );
    const updated = await one(db, `SELECT * FROM storage_locations WHERE id = $1`, [input.id]);
    return publicLocation(updated!);
  }

  const clash = await one(db, `SELECT id FROM storage_locations WHERE code = $1`, [code]);
  if (clash) throw new HttpError(409, "That location code is already in use.");
  const locId = id();
  await db.query(
    `INSERT INTO storage_locations(id, code, name, kind, parent_id, active, created_at)
     VALUES ($1,$2,$3,$4,$5,$6,$7)`,
    [locId, code, name, kind, parentId, active, nowIso()],
  );
  const created = await one(db, `SELECT * FROM storage_locations WHERE id = $1`, [locId]);
  return publicLocation(created!);
}

export async function assignPartLocation(
  db: Db,
  partId: string,
  locationId: string | null,
): Promise<{ partId: string; locationId: string | null; locationCode: string | null }> {
  const part = await one(db, `SELECT id FROM parts WHERE id = $1`, [partId]);
  if (!part) throw new HttpError(404, "Part not found.");

  let locationCode: string | null = null;
  if (locationId) {
    const loc = await one(db, `SELECT id, code FROM storage_locations WHERE id = $1 AND active = 1`, [locationId]);
    if (!loc) throw new HttpError(400, "Location not found or inactive.");
    locationCode = str(loc.code);
  }

  await db.query(`UPDATE parts SET location_id = $2 WHERE id = $1`, [partId, locationId]);
  return { partId, locationId, locationCode };
}
