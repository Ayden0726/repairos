/**
 * Workshop OS 3.1 — training mode uses a separate database so demo workflows
 * never mutate production customers, jobs, quotes, sales, payments, or inventory.
 *
 * Isolation is per-employee and per-app-instance: activating training for one
 * staff member must not redirect production queries for anyone else, and
 * parallel createApp() calls (e.g. vitest) must not share training state.
 * On Postgres, TRAINING_DATABASE_URL is required — a shared in-memory sandbox
 * is never used.
 */
import { AsyncLocalStorage } from "node:async_hooks";
import path from "node:path";
import { mkdir } from "node:fs/promises";
import type { Db } from "./db.js";
import { openPgliteFile } from "./db.js";
import { HttpError, audit, id, nowIso, one, putSetting, setting, str, type Actor } from "./util.js";

export type TrainingModeSettings = {
  enabled: boolean;
  bannerText: string;
  allowLivePayments: boolean;
  allowLiveSms: boolean;
  allowLiveEmail: boolean;
  /** Employees currently routed to the training database (never process-global). */
  trainingEmployeeIds?: string[];
};

export const DEFAULT_TRAINING: TrainingModeSettings = {
  enabled: false,
  bannerText: "TRAINING MODE — demonstration data only. Live payments and customer messages are disabled.",
  allowLivePayments: false,
  allowLiveSms: false,
  allowLiveEmail: false,
  trainingEmployeeIds: [],
};

type IsolationState = {
  production: Db;
  training: Db | null;
  /** Employees whose requests should hit the training DB. */
  trainingEmployees: Set<string>;
  dataDir: string;
  proxy: Db | null;
};

type RequestStore = {
  employeeId: string | null;
  isolation: IsolationState | null;
};

const byProduction = new WeakMap<Db, IsolationState>();
const byProxy = new WeakMap<Db, IsolationState>();
const requestStore = new AsyncLocalStorage<RequestStore>();

/** Last installed isolation — fallback for callers outside a request (legacy tests). */
let latestIsolation: IsolationState | null = null;

function requireState(explicit?: IsolationState | null): IsolationState {
  const state = explicit ?? requestStore.getStore()?.isolation ?? latestIsolation;
  if (!state) throw new Error("Training isolation is not initialised.");
  return state;
}

function resolveDb(state: IsolationState): Db {
  const employeeId = requestStore.getStore()?.employeeId ?? null;
  if (employeeId && state.trainingEmployees.has(employeeId) && state.training) {
    return state.training;
  }
  return state.production;
}

/**
 * Start a request-scoped ALS context (call from Fastify onRequest with done()).
 * Mutate the returned store from actor() — do not rely on enterWith across hooks.
 */
export function runWithTrainingRequestContext<T>(
  isolation: IsolationState | null,
  fn: () => T,
): T {
  return requestStore.run({ employeeId: null, isolation: isolation ?? latestIsolation }, fn);
}

/** Bind the current request store to an employee (store must already exist from runWith…). */
export function bindTrainingEmployee(employeeId: string | null): void {
  const store = requestStore.getStore();
  if (store) {
    store.employeeId = employeeId;
    return;
  }
  // Fallback for direct unit-test calls outside Fastify.
  requestStore.enterWith({
    employeeId,
    isolation: latestIsolation,
  });
}

/** @deprecated Prefer runWithTrainingRequestContext + bindTrainingEmployee. */
export function enterTrainingRequestContext(employeeId: string | null, isolation?: IsolationState | null): void {
  const current = requestStore.getStore();
  if (current) {
    current.employeeId = employeeId;
    if (isolation) current.isolation = isolation;
    return;
  }
  requestStore.enterWith({
    employeeId,
    isolation: isolation ?? latestIsolation,
  });
}

export function currentTrainingEmployeeId(): string | null {
  return requestStore.getStore()?.employeeId ?? null;
}

export function isolationForDb(db: Db): IsolationState | null {
  return byProxy.get(db) ?? byProduction.get(db) ?? null;
}

export function isEmployeeInTraining(employeeId: string, isolation?: IsolationState | null): boolean {
  const state = isolation ?? requestStore.getStore()?.isolation ?? latestIsolation;
  return Boolean(state?.trainingEmployees.has(employeeId));
}

export function isTrainingDbActive(employeeId?: string | null, isolation?: IsolationState | null): boolean {
  const state = isolation ?? requestStore.getStore()?.isolation ?? latestIsolation;
  const id = employeeId === undefined ? currentTrainingEmployeeId() : employeeId;
  if (!id || !state) return false;
  return state.trainingEmployees.has(id) && state.training != null;
}

export function getProductionDb(isolation?: IsolationState | null): Db {
  return requireState(isolation).production;
}

export function getActiveBusinessDb(isolation?: IsolationState | null): Db {
  return resolveDb(requireState(isolation));
}

/** Proxy Db that always routes to the active business database for this request. */
export function createTrainingAwareDb(state: IsolationState): Db {
  const proxy: Db = {
    query: (text, params) => resolveDb(state).query(text, params),
    exec: (text) => resolveDb(state).exec(text),
    tx: (fn) =>
      resolveDb(state).tx(async (inner) => {
        // Inner tx already points at the correct physical DB.
        return fn(inner);
      }),
  };
  state.proxy = proxy;
  byProxy.set(proxy, state);
  byProduction.set(state.production, state);
  return proxy;
}

export function trainingUnavailableOnPostgresMessage(): string {
  return "Training mode requires TRAINING_DATABASE_URL on Postgres deployments. Shared in-memory training is disabled because it is not isolated across sessions.";
}

export function assertTrainingDatabaseConfigured(): void {
  if (process.env.DATABASE_URL?.trim() && !process.env.TRAINING_DATABASE_URL?.trim()) {
    throw new HttpError(503, trainingUnavailableOnPostgresMessage(), {
      code: "training_db_required",
    });
  }
}

async function openTrainingDatabase(dataDir: string): Promise<Db> {
  assertTrainingDatabaseConfigured();
  if (process.env.DATABASE_URL) {
    const trainingUrl = process.env.TRAINING_DATABASE_URL!.trim();
    const { openPostgres } = await import("./db.js");
    return openPostgres(trainingUrl);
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

async function persistTrainingEmployees(state: IsolationState): Promise<void> {
  const current = await setting(state.production, "training_mode", DEFAULT_TRAINING);
  const ids = [...state.trainingEmployees];
  await putSetting(state.production, "training_mode", {
    ...current,
    enabled: ids.length > 0,
    trainingEmployeeIds: ids,
  });
}

async function ensureTrainingDb(state: IsolationState): Promise<Db> {
  if (!state.training) {
    state.training = await openTrainingDatabase(state.dataDir);
  }
  await syncUsersForTraining(state.production, state.training);
  await seedTrainingDemoData(state.training);
  await putSetting(state.training, "training_mode", {
    ...DEFAULT_TRAINING,
    enabled: true,
  });
  return state.training;
}

export async function installTrainingIsolation(production: Db, dataDir: string): Promise<Db> {
  const state: IsolationState = {
    production,
    training: null,
    trainingEmployees: new Set(),
    dataDir,
    proxy: null,
  };
  latestIsolation = state;

  const mode = await setting(production, "training_mode", DEFAULT_TRAINING);
  const restored = Array.isArray(mode.trainingEmployeeIds)
    ? mode.trainingEmployeeIds.map((value) => str(value)).filter(Boolean)
    : [];
  // Legacy shop-wide enabled without employee list: do not flip the whole process
  // onto a shared training DB — wait for an explicit per-employee activation.
  if (restored.length > 0) {
    try {
      await ensureTrainingDb(state);
      for (const employeeId of restored) state.trainingEmployees.add(employeeId);
    } catch (error) {
      // Postgres without TRAINING_DATABASE_URL: leave everyone on production.
      if (!(error instanceof HttpError && error.status === 503)) throw error;
      state.trainingEmployees.clear();
      await putSetting(production, "training_mode", {
        ...mode,
        enabled: false,
        trainingEmployeeIds: [],
      });
    }
  } else if (mode.enabled) {
    // Clear stale process-global training flags from older builds.
    await putSetting(production, "training_mode", {
      ...mode,
      enabled: false,
      trainingEmployeeIds: [],
    });
  }

  return createTrainingAwareDb(state);
}

export async function resetTrainingDatabase(actor: Actor): Promise<{ ok: true; mode: "training" | "production" }> {
  const state = requireState();
  if (actor.role !== "owner" && actor.role !== "admin") {
    throw new HttpError(403, "Only owners/admins can reset training data.");
  }
  // Re-open a fresh training database by discarding the handle and recreating.
  if (!process.env.DATABASE_URL) {
    const dir = path.join(state.dataDir, "training-pglite");
    const { rm } = await import("node:fs/promises");
    await rm(dir, { recursive: true, force: true }).catch(() => undefined);
  }
  state.training = await openTrainingDatabase(state.dataDir);
  await syncUsersForTraining(state.production, state.training);
  await state.training.exec(`DELETE FROM jobs`).catch(() => undefined);
  await state.training.exec(`DELETE FROM customers`).catch(() => undefined);
  await state.training.exec(`DELETE FROM parts`).catch(() => undefined);
  await seedTrainingDemoData(state.training);
  if (state.trainingEmployees.size > 0) {
    await putSetting(state.training, "training_mode", { ...DEFAULT_TRAINING, enabled: true });
  }
  await audit(state.production, actor.id, "training.reset", "settings", "training_mode", {});
  return { ok: true, mode: isEmployeeInTraining(actor.id, state) ? "training" : "production" };
}

export async function applyTrainingModeSwitch(
  production: Db,
  next: TrainingModeSettings,
  actor: Actor,
): Promise<void> {
  const state = byProduction.get(production) ?? requireState();
  if (next.enabled) {
    // Fail closed on Postgres before touching any shared process state.
    assertTrainingDatabaseConfigured();
    await ensureTrainingDb(state);
    state.trainingEmployees.add(actor.id);
  } else {
    state.trainingEmployees.delete(actor.id);
  }
  const ids = [...state.trainingEmployees];
  await putSetting(production, "training_mode", {
    ...next,
    enabled: ids.length > 0,
    trainingEmployeeIds: ids,
    // Hard safety flags stay off while anyone is training.
    allowLivePayments: ids.length > 0 ? false : next.allowLivePayments,
    allowLiveSms: ids.length > 0 ? false : next.allowLiveSms,
    allowLiveEmail: ids.length > 0 ? false : next.allowLiveEmail,
  });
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
