/**
 * Workshop OS 3.1 — training mode uses a separate database so demo workflows
 * never mutate production customers, jobs, quotes, sales, payments, or inventory.
 */
import path from "node:path";
import { mkdir } from "node:fs/promises";
import type { Db } from "./db.js";
import { openMemory, openPgliteFile } from "./db.js";
import { HttpError, audit, id, nowIso, one, putSetting, setting, str, type Actor } from "./util.js";

export type TrainingModeSettings = {
  enabled: boolean;
  bannerText: string;
  allowLivePayments: boolean;
  allowLiveSms: boolean;
  allowLiveEmail: boolean;
};

export const DEFAULT_TRAINING: TrainingModeSettings = {
  enabled: false,
  bannerText: "TRAINING MODE — demonstration data only. Live payments and customer messages are disabled.",
  allowLivePayments: false,
  allowLiveSms: false,
  allowLiveEmail: false,
};

type IsolationState = {
  production: Db;
  training: Db | null;
  active: "production" | "training";
  dataDir: string;
};

let state: IsolationState | null = null;

function requireState(): IsolationState {
  if (!state) throw new Error("Training isolation is not initialised.");
  return state;
}

export function isTrainingDbActive(): boolean {
  return state?.active === "training";
}

export function getProductionDb(): Db {
  return requireState().production;
}

export function getActiveBusinessDb(): Db {
  const s = requireState();
  if (s.active === "training" && s.training) return s.training;
  return s.production;
}

/** Proxy Db that always routes to the active business database. */
export function createTrainingAwareDb(production: Db): Db {
  const proxy: Db = {
    query: (text, params) => getActiveBusinessDb().query(text, params),
    exec: (text) => getActiveBusinessDb().exec(text),
    tx: (fn) =>
      getActiveBusinessDb().tx(async (inner) => {
        // Inner tx already points at the correct physical DB.
        return fn(inner);
      }),
  };
  return proxy;
}

async function openTrainingDatabase(dataDir: string): Promise<Db> {
  if (process.env.DATABASE_URL) {
    // Postgres deployments: use a dedicated training database URL when provided,
    // otherwise fall back to an in-memory sandbox for this process.
    const trainingUrl = process.env.TRAINING_DATABASE_URL?.trim();
    if (trainingUrl) {
      const { openPostgres } = await import("./db.js");
      return openPostgres(trainingUrl);
    }
    return openMemory();
  }
  const dir = path.join(dataDir, "training-pglite");
  await mkdir(dir, { recursive: true });
  return openPgliteFile(dir);
}

export async function seedTrainingDemoData(db: Db): Promise<void> {
  const existing = await one<{ n: number }>(db, `SELECT COUNT(*)::int AS n FROM customers`);
  if (Number(existing?.n ?? 0) > 0) return;

  const now = nowIso();
  const customerId = id();
  const partId = id();
  const jobId = id();
  const jobNumber = `TRN-${Date.now().toString().slice(-6)}`;

  await db.query(
    `INSERT INTO customers(id, name, phone, email, notes, created_at)
     VALUES ($1,$2,$3,$4,$5,$6)`,
    [customerId, "Demo Customer", "0400000000", "demo@example.com", "Training mode sample customer", now],
  );

  await db.query(
    `INSERT INTO parts(id, sku, barcode, name, cost_cents, manual_sell_cents, on_hand, reserved, active)
     VALUES ($1,$2,$3,$4,2500,7900,5,0,1)`,
    [partId, "TRAIN-LCD-01", `BC-${partId.slice(0, 10)}`, "Demo LCD (training)"],
  );

  await db.query(
    `INSERT INTO jobs(
      id, number, customer_id, device_type, brand, model, fault, intake_mode, status, created_at, updated_at
    ) VALUES ($1,$2,$3,$4,$5,$6,$7,'walk_in','intake',$8,$8)`,
    [jobId, jobNumber, customerId, "phone", "Apple", "iPhone (training)", "Cracked screen (training)", now],
  );

  await putSetting(db, "training_mode", {
    ...DEFAULT_TRAINING,
    enabled: true,
    bannerText: DEFAULT_TRAINING.bannerText,
  });
  await putSetting(db, "shop", {
    name: "TechBench NQ (Training)",
    phone: "",
    email: "",
    address: "",
    abn: "",
    timezone: "Australia/Brisbane",
  }).catch(() => undefined);
}

/** Copy essential auth users into the training DB so staff can still sign in. */
async function syncUsersForTraining(production: Db, training: Db): Promise<void> {
  const users = await production.query(`SELECT * FROM users`);
  for (const row of users) {
    const keys = Object.keys(row).filter((k) => /^[a-z0-9_]+$/i.test(k));
    if (keys.length === 0) continue;
    const placeholders = keys.map((_, i) => `$${i + 1}`).join(",");
    const updates = keys
      .filter((k) => k !== "id")
      .map((k, i) => `${k} = $${i + 2}`)
      .join(", ");
    try {
      await training.query(
        `INSERT INTO users (${keys.join(",")}) VALUES (${placeholders})
         ON CONFLICT (id) DO UPDATE SET ${updates}`,
        keys.map((k) => row[k]),
      );
    } catch {
      try {
        await training.query(`DELETE FROM users WHERE id = $1`, [row.id]);
        await training.query(
          `INSERT INTO users (${keys.join(",")}) VALUES (${placeholders})`,
          keys.map((k) => row[k]),
        );
      } catch {
        /* best-effort sync */
      }
    }
  }

  // Sessions: allow existing bearer tokens to work against training DB.
  const sessions = await production.query(`SELECT * FROM sessions`).catch(() => [] as Record<string, unknown>[]);
  for (const row of sessions) {
    const keys = Object.keys(row).filter((k) => /^[a-z0-9_]+$/i.test(k));
    if (keys.length === 0) continue;
    const placeholders = keys.map((_, i) => `$${i + 1}`).join(",");
    try {
      await training.query(
        `INSERT INTO sessions (${keys.join(",")}) VALUES (${placeholders}) ON CONFLICT DO NOTHING`,
        keys.map((k) => row[k]),
      );
    } catch {
      /* ignore */
    }
  }
}

export async function installTrainingIsolation(production: Db, dataDir: string): Promise<Db> {
  state = {
    production,
    training: null,
    active: "production",
    dataDir,
  };

  const mode = await setting(production, "training_mode", DEFAULT_TRAINING);
  if (mode.enabled) {
    await activateTrainingDb();
  }

  return createTrainingAwareDb(production);
}

async function activateTrainingDb(): Promise<Db> {
  const s = requireState();
  if (!s.training) {
    s.training = await openTrainingDatabase(s.dataDir);
  }
  await syncUsersForTraining(s.production, s.training);
  await seedTrainingDemoData(s.training);
  // Keep the training_mode flag true inside the training DB for UI reads.
  await putSetting(s.training, "training_mode", {
    ...DEFAULT_TRAINING,
    enabled: true,
  });
  s.active = "training";
  return s.training;
}

export async function deactivateTrainingDb(): Promise<void> {
  const s = requireState();
  s.active = "production";
  await putSetting(s.production, "training_mode", {
    ...(await setting(s.production, "training_mode", DEFAULT_TRAINING)),
    enabled: false,
  });
}

export async function resetTrainingDatabase(actor: Actor): Promise<{ ok: true; mode: "training" | "production" }> {
  const s = requireState();
  if (actor.role !== "owner" && actor.role !== "admin") {
    throw new HttpError(403, "Only owners/admins can reset training data.");
  }
  // Re-open a fresh training database by discarding the handle and recreating.
  if (!process.env.DATABASE_URL) {
    const dir = path.join(s.dataDir, "training-pglite");
    const { rm } = await import("node:fs/promises");
    await rm(dir, { recursive: true, force: true }).catch(() => undefined);
  }
  s.training = await openTrainingDatabase(s.dataDir);
  await syncUsersForTraining(s.production, s.training);
  // Force re-seed even if residual rows somehow remain (memory DB).
  await s.training.exec(`DELETE FROM jobs`).catch(() => undefined);
  await s.training.exec(`DELETE FROM customers`).catch(() => undefined);
  await s.training.exec(`DELETE FROM parts`).catch(() => undefined);
  await seedTrainingDemoData(s.training);
  if (s.active === "training") {
    await putSetting(s.training, "training_mode", { ...DEFAULT_TRAINING, enabled: true });
  }
  await audit(s.production, actor.id, "training.reset", "settings", "training_mode", {});
  return { ok: true, mode: s.active };
}

export async function applyTrainingModeSwitch(
  production: Db,
  next: TrainingModeSettings,
): Promise<void> {
  // Always persist the toggle on production so leaving training is possible.
  await putSetting(production, "training_mode", next);
  if (next.enabled) {
    await activateTrainingDb();
  } else {
    await deactivateTrainingDb();
  }
}

export async function assertProductionUnchangedByTraining(
  production: Db,
  snapshot: { customers: number; jobs: number },
): Promise<boolean> {
  const customers = await one<{ n: number }>(production, `SELECT COUNT(*)::int AS n FROM customers`);
  const jobs = await one<{ n: number }>(production, `SELECT COUNT(*)::int AS n FROM jobs`);
  return Number(customers?.n ?? 0) === snapshot.customers && Number(jobs?.n ?? 0) === snapshot.jobs;
}

export async function productionCounts(production: Db): Promise<{ customers: number; jobs: number }> {
  const customers = await one<{ n: number }>(production, `SELECT COUNT(*)::int AS n FROM customers`);
  const jobs = await one<{ n: number }>(production, `SELECT COUNT(*)::int AS n FROM jobs`);
  return { customers: Number(customers?.n ?? 0), jobs: Number(jobs?.n ?? 0) };
}

export function trainingBanner(mode: TrainingModeSettings): string {
  if (!mode.enabled) return "";
  return str(mode.bannerText) || DEFAULT_TRAINING.bannerText;
}
