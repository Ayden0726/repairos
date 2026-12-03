/**
 * Per-PC workstation profiles — never grant extra employee permissions.
 */
import type { Db } from "./db.js";
import { HttpError, audit, id, many, nowIso, one, str, type Actor } from "./util.js";

export const WORKSTATION_PROFILES = [
  "owner",
  "front_counter",
  "repair_bench",
  "inventory",
  "customer_kiosk",
] as const;

export type WorkstationProfileKind = (typeof WORKSTATION_PROFILES)[number];

export type WorkstationProfile = {
  id: string;
  name: string;
  kind: WorkstationProfileKind;
  locationId: string | null;
  defaultScreen: string;
  inactivityLockSeconds: number;
  touchscreen: boolean;
  squareTerminalId: string | null;
  printerQuote: string | null;
  printerReceipt: string | null;
  printerLabel: string | null;
  active: boolean;
  createdAt: string;
};

export async function ensureWorkstationsSchema(db: Db) {
  await db.exec(`
    CREATE TABLE IF NOT EXISTS workstations (
      id TEXT PRIMARY KEY,
      name TEXT NOT NULL,
      kind TEXT NOT NULL,
      location_id TEXT,
      default_screen TEXT NOT NULL DEFAULT 'dashboard',
      inactivity_lock_seconds INTEGER NOT NULL DEFAULT 300,
      touchscreen INTEGER NOT NULL DEFAULT 0,
      square_terminal_id TEXT,
      printer_quote TEXT,
      printer_receipt TEXT,
      printer_label TEXT,
      active INTEGER NOT NULL DEFAULT 1,
      created_at TEXT NOT NULL
    );
  `);
}

function publicRow(row: Record<string, unknown>): WorkstationProfile {
  return {
    id: str(row.id),
    name: str(row.name),
    kind: str(row.kind) as WorkstationProfileKind,
    locationId: row.location_id == null ? null : str(row.location_id),
    defaultScreen: str(row.default_screen || "dashboard"),
    inactivityLockSeconds: Number(row.inactivity_lock_seconds ?? 300),
    touchscreen: Number(row.touchscreen ?? 0) === 1,
    squareTerminalId: row.square_terminal_id == null ? null : str(row.square_terminal_id),
    printerQuote: row.printer_quote == null ? null : str(row.printer_quote),
    printerReceipt: row.printer_receipt == null ? null : str(row.printer_receipt),
    printerLabel: row.printer_label == null ? null : str(row.printer_label),
    active: Number(row.active ?? 1) === 1,
    createdAt: str(row.created_at),
  };
}

export async function listWorkstations(db: Db) {
  const rows = await many(db, `SELECT * FROM workstations ORDER BY name`);
  return { workstations: rows.map((row) => publicRow(row)) };
}

export async function upsertWorkstation(
  db: Db,
  actor: Actor,
  input: {
    id?: string;
    name: string;
    kind: WorkstationProfileKind;
    locationId?: string | null;
    defaultScreen?: string;
    inactivityLockSeconds?: number;
    touchscreen?: boolean;
    squareTerminalId?: string | null;
    printerQuote?: string | null;
    printerReceipt?: string | null;
    printerLabel?: string | null;
    active?: boolean;
  },
) {
  if (actor.role !== "owner" && actor.role !== "admin") {
    throw new HttpError(403, "Only owners/admins can manage workstation profiles.");
  }
  if (!WORKSTATION_PROFILES.includes(input.kind)) throw new HttpError(400, "Invalid workstation profile kind.");
  const name = input.name.trim();
  if (!name) throw new HttpError(400, "Workstation name is required.");

  if (input.id) {
    const existing = await one(db, `SELECT id FROM workstations WHERE id = $1`, [input.id]);
    if (!existing) throw new HttpError(404, "Workstation not found.");
    await db.query(
      `UPDATE workstations SET name=$2, kind=$3, location_id=$4, default_screen=$5, inactivity_lock_seconds=$6,
       touchscreen=$7, square_terminal_id=$8, printer_quote=$9, printer_receipt=$10, printer_label=$11, active=$12
       WHERE id=$1`,
      [
        input.id,
        name,
        input.kind,
        input.locationId ?? null,
        input.defaultScreen ?? "dashboard",
        Math.max(30, Math.min(3600, input.inactivityLockSeconds ?? 300)),
        input.touchscreen ? 1 : 0,
        input.squareTerminalId ?? null,
        input.printerQuote ?? null,
        input.printerReceipt ?? null,
        input.printerLabel ?? null,
        input.active === false ? 0 : 1,
      ],
    );
    await audit(db, actor.id, "workstation.update", "workstation", input.id, { kind: input.kind });
    return publicRow((await one(db, `SELECT * FROM workstations WHERE id = $1`, [input.id]))!);
  }

  const wsId = id();
  await db.query(
    `INSERT INTO workstations(id, name, kind, location_id, default_screen, inactivity_lock_seconds, touchscreen,
      square_terminal_id, printer_quote, printer_receipt, printer_label, active, created_at)
     VALUES ($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,1,$12)`,
    [
      wsId,
      name,
      input.kind,
      input.locationId ?? null,
      input.defaultScreen ?? "dashboard",
      Math.max(30, Math.min(3600, input.inactivityLockSeconds ?? 300)),
      input.touchscreen ? 1 : 0,
      input.squareTerminalId ?? null,
      input.printerQuote ?? null,
      input.printerReceipt ?? null,
      input.printerLabel ?? null,
      nowIso(),
    ],
  );
  await audit(db, actor.id, "workstation.create", "workstation", wsId, { kind: input.kind });
  return publicRow((await one(db, `SELECT * FROM workstations WHERE id = $1`, [wsId]))!);
}
