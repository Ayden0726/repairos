import { SCHEMA } from "./schema.js";

export type Row = Record<string, unknown>;

export interface Db {
  query<T = Row>(text: string, params?: unknown[]): Promise<T[]>;
  exec(text: string): Promise<void>;
  tx<T>(fn: (db: Db) => Promise<T>): Promise<T>;
}

export async function migrate(db: Db): Promise<void> {
  await db.exec(SCHEMA);
  await db.exec(`ALTER TABLE payments ADD COLUMN IF NOT EXISTS sandbox INTEGER NOT NULL DEFAULT 0`);
  await db.exec(`UPDATE payments SET sandbox = 1 WHERE sandbox = 0 AND square_payment_id LIKE 'pay_chk_%'`);
  await db.exec(`UPDATE parts AS p SET reserved = p.reserved - r.qty FROM (SELECT part_id, SUM(qty)::int AS qty FROM reservations WHERE status = 'reserved' AND job_id IN (SELECT id FROM jobs WHERE status IN ('collected','cancelled')) GROUP BY part_id) AS r WHERE p.id = r.part_id`);
  await db.exec(`UPDATE reservations SET status = 'released' WHERE status = 'reserved' AND job_id IN (SELECT id FROM jobs WHERE status IN ('collected','cancelled'))`);
  await db.exec(`INSERT INTO sequences(name, value) VALUES ('job', 0) ON CONFLICT (name) DO NOTHING`);
  await db.exec(`ALTER TABLE jobs ADD COLUMN IF NOT EXISTS parts_eta TEXT`);
  await db.exec(`ALTER TABLE jobs ADD COLUMN IF NOT EXISTS parts_eta_note TEXT NOT NULL DEFAULT ''`);
  await db.exec(`ALTER TABLE jobs ADD COLUMN IF NOT EXISTS priority TEXT NOT NULL DEFAULT 'normal'`);
  await db.exec(`ALTER TABLE quotes ADD COLUMN IF NOT EXISTS expires_on TEXT`);
  await db.exec(`ALTER TABLE quotes ADD COLUMN IF NOT EXISTS total_cents INTEGER`);
  await db.exec(`ALTER TABLE quotes ADD COLUMN IF NOT EXISTS gst_cents INTEGER`);
  await db.exec(`ALTER TABLE users ADD COLUMN IF NOT EXISTS pin_hash TEXT`);
  await db.exec(`ALTER TABLE square_devices ADD COLUMN IF NOT EXISTS status TEXT NOT NULL DEFAULT 'paired'`);
  await db.exec(`ALTER TABLE square_devices ADD COLUMN IF NOT EXISTS device_code TEXT`);
  await db.exec(`ALTER TABLE square_devices ADD COLUMN IF NOT EXISTS code_id TEXT`);
  await db.exec(`ALTER TABLE square_devices ADD COLUMN IF NOT EXISTS location_id TEXT`);
  await db.exec(`ALTER TABLE jobs ADD COLUMN IF NOT EXISTS quote_only INTEGER NOT NULL DEFAULT 0`);
  await db.exec(`ALTER TABLE jobs ADD COLUMN IF NOT EXISTS brief TEXT NOT NULL DEFAULT ''`);
  await db.exec(`ALTER TABLE jobs ADD COLUMN IF NOT EXISTS warranty_days INTEGER NOT NULL DEFAULT 90`);
  await db.exec(`ALTER TABLE jobs ADD COLUMN IF NOT EXISTS warranty_starts_on TEXT`);
  await db.exec(`ALTER TABLE jobs ADD COLUMN IF NOT EXISTS bench_sticky TEXT NOT NULL DEFAULT ''`);
  await db.exec(`CREATE TABLE IF NOT EXISTS job_contacts (
    id TEXT PRIMARY KEY,
    job_id TEXT NOT NULL,
    kind TEXT NOT NULL,
    note TEXT NOT NULL DEFAULT '',
    at TEXT NOT NULL,
    actor_id TEXT
  )`);
  await db.exec(`ALTER TABLE jobs ADD COLUMN IF NOT EXISTS lead_source TEXT NOT NULL DEFAULT ''`);
  await db.exec(`ALTER TABLE jobs ADD COLUMN IF NOT EXISTS shop_id TEXT`);
  await db.exec(`ALTER TABLE jobs ADD COLUMN IF NOT EXISTS express_lane TEXT NOT NULL DEFAULT ''`);
  await db.exec(`ALTER TABLE jobs ADD COLUMN IF NOT EXISTS storage_fee_enabled INTEGER NOT NULL DEFAULT 0`);
  await db.exec(`CREATE TABLE IF NOT EXISTS shift_handoffs (
    id TEXT PRIMARY KEY,
    body TEXT NOT NULL,
    job_id TEXT,
    from_actor_id TEXT,
    created_at TEXT NOT NULL,
    ack_at TEXT,
    ack_actor_id TEXT
  )`);
  await db.exec(`CREATE TABLE IF NOT EXISTS uncollected_ladder (
    id TEXT PRIMARY KEY,
    job_id TEXT NOT NULL,
    day_offset INTEGER NOT NULL,
    due_on TEXT NOT NULL,
    sent_at TEXT,
    sent_by TEXT,
    created_at TEXT NOT NULL,
    UNIQUE (job_id, day_offset)
  )`);
  await db.exec(`ALTER TABLE jobs ADD COLUMN IF NOT EXISTS ladder_opt_out INTEGER NOT NULL DEFAULT 0`);
  await db.exec(`ALTER TABLE users ADD COLUMN IF NOT EXISTS commission_bps INTEGER NOT NULL DEFAULT 0`);
  await db.exec(`ALTER TABLE users ADD COLUMN IF NOT EXISTS shop_id TEXT`);
  await db.exec(`ALTER TABLE parts ADD COLUMN IF NOT EXISTS shop_id TEXT`);
  await db.exec(`CREATE TABLE IF NOT EXISTS customer_portals (
    id TEXT PRIMARY KEY,
    job_id TEXT NOT NULL,
    token TEXT NOT NULL UNIQUE,
    created_at TEXT NOT NULL,
    expires_at TEXT NOT NULL,
    created_by TEXT
  )`);
  await db.exec(`CREATE TABLE IF NOT EXISTS part_rmas (
    id TEXT PRIMARY KEY,
    part_id TEXT NOT NULL,
    job_id TEXT,
    qty INTEGER NOT NULL,
    reason TEXT NOT NULL,
    supplier TEXT NOT NULL,
    status TEXT NOT NULL,
    resolution TEXT NOT NULL DEFAULT '',
    created_at TEXT NOT NULL,
    resolved_at TEXT,
    actor_id TEXT
  )`);
  const { ensureQuoteSystemDefaults } = await import("./quote-system.js");
  await ensureQuoteSystemDefaults(db);
  const { ensureQuoteCompleteSchema } = await import("./quote-complete.js");
  await ensureQuoteCompleteSchema(db);
  const { ensureTechBenchNqSchema } = await import("./techbench-nq.js");
  await ensureTechBenchNqSchema(db);
  const { ensureShopFloorPackSchema } = await import("./shop-floor-pack.js");
  await ensureShopFloorPackSchema(db);
  const { ensureCounterPackSchema } = await import("./counter-pack.js");
  await ensureCounterPackSchema(db);
  const { ensureEmployeeV3Schema } = await import("./employees-v3.js");
  await ensureEmployeeV3Schema(db);
  const { ensureCustomRolesSchema } = await import("./custom-roles.js");
  await ensureCustomRolesSchema(db);
  const { ensureApprovalsSchema } = await import("./approvals.js");
  await ensureApprovalsSchema(db);
  const { ensureInventoryLocationsSchema } = await import("./inventory-locations.js");
  await ensureInventoryLocationsSchema(db);
  const { ensureCashRegisterSchema } = await import("./cash-register.js");
  await ensureCashRegisterSchema(db);
  const { ensureWorkstationsSchema } = await import("./workstations.js");
  await ensureWorkstationsSchema(db);
  const { ensureCustomerDisplaySchema } = await import("./customer-display.js");
  await ensureCustomerDisplaySchema(db);
  const { ensureConsentSchema } = await import("./consent.js");
  await ensureConsentSchema(db);
}

type PgQueryable = {
  query: (text: string, params?: unknown[]) => Promise<{ rows: Row[] }>;
  exec?: (text: string) => Promise<unknown>;
};

export function wrapQuery(pg: PgQueryable, exec?: (text: string) => Promise<void>, begin?: <T>(fn: (db: Db) => Promise<T>) => Promise<T>): Db {
  const db: Db = {
    async query(text, params = []) {
      const result = await pg.query(text, params);
      return result.rows as never[];
    },
    async exec(text) {
      if (exec) await exec(text);
      else await pg.query(text);
    },
    async tx(fn) {
      if (!begin) throw new Error("transactions are not available");
      return begin(fn);
    },
  };
  return db;
}

export async function openPostgres(databaseUrl: string): Promise<Db> {
  const postgres = (await import("postgres")).default;
  const sql = postgres(databaseUrl, { max: 10, onnotice: () => undefined });
  const db = wrapQuery(
    {
      query: async (text, params = []) => {
        const rows = await sql.unsafe(text, params as never[]);
        return { rows: rows as unknown as Row[] };
      },
    },
    async (text) => {
      await sql.unsafe(text);
    },
    async <T>(fn: (db: Db) => Promise<T>): Promise<T> => {
      const result = await sql.begin(async (tx) => {
        const inner = wrapQuery(
          {
            query: async (text, params = []) => {
              const rows = await tx.unsafe(text, params as never[]);
              return { rows: rows as unknown as Row[] };
            },
          },
          async (text) => {
            await tx.unsafe(text);
          },
          async (nested) => nested(inner),
        );
        return fn(inner);
      });
      return result as T;
    },
  );
  await migrate(db);
  return db;
}

export async function openMemory(): Promise<Db> {
  const { PGlite } = await import("@electric-sql/pglite");
  const pg = new PGlite();
  return fromPglite(pg);
}

export async function openPgliteFile(dir: string): Promise<Db> {
  const { PGlite } = await import("@electric-sql/pglite");
  const pg = new PGlite(dir);
  return fromPglite(pg);
}

async function fromPglite(pg: {
  query: (text: string, params?: unknown[]) => Promise<{ rows: Row[] }>;
  exec: (text: string) => Promise<unknown>;
  transaction: <T>(fn: (tx: { query: (text: string, params?: unknown[]) => Promise<{ rows: Row[] }> }) => Promise<T>) => Promise<T>;
}): Promise<Db> {
  const db = wrapQuery(
    pg,
    async (text) => {
      await pg.exec(text);
    },
    (fn) =>
      pg.transaction(async (tx) => {
        const inner = wrapQuery(
          tx,
          async (text) => {
            await tx.query(text);
          },
          async (nested) => nested(inner),
        );
        return fn(inner);
      }),
  );
  await migrate(db);
  return db;
}
