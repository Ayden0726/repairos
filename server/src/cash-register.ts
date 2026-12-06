/**
 * Workshop OS 3.0 — optional cash register / till reconciliation.
 */
import type { Db } from "./db.js";
import { HttpError, audit, can, permits, id, many, nowIso, num, one, putSetting, setting, str, type Actor } from "./util.js";

export type CashRegisterSettings = {
  required: boolean;
};

export type CashSession = {
  id: string;
  locationId: string | null;
  openedBy: string;
  openedAt: string;
  openingFloatCents: number;
  closedBy: string | null;
  closedAt: string | null;
  countedCents: number | null;
  expectedCents: number | null;
  varianceCents: number | null;
  status: "open" | "closed";
  notes: string;
};

export async function ensureCashRegisterSchema(db: Db) {
  await db.exec(`
    CREATE TABLE IF NOT EXISTS cash_sessions (
      id TEXT PRIMARY KEY,
      location_id TEXT,
      opened_by TEXT NOT NULL,
      opened_at TEXT NOT NULL,
      opening_float_cents INTEGER NOT NULL,
      closed_by TEXT,
      closed_at TEXT,
      counted_cents INTEGER,
      expected_cents INTEGER,
      variance_cents INTEGER,
      status TEXT NOT NULL DEFAULT 'open',
      notes TEXT NOT NULL DEFAULT ''
    );
    CREATE TABLE IF NOT EXISTS cash_movements (
      id TEXT PRIMARY KEY,
      session_id TEXT NOT NULL,
      kind TEXT NOT NULL,
      amount_cents INTEGER NOT NULL,
      reason TEXT NOT NULL DEFAULT '',
      actor_id TEXT NOT NULL,
      created_at TEXT NOT NULL,
      payment_id TEXT
    );
  `);
}

export async function getCashRegisterSettings(db: Db): Promise<CashRegisterSettings> {
  return setting(db, "cash_register", { required: false });
}

export async function saveCashRegisterSettings(db: Db, actor: Actor, patch: Partial<CashRegisterSettings>) {
  if (!permits(actor, "users.manage") && actor.role !== "owner") {
    throw new HttpError(403, "Only owners can change cash register settings.");
  }
  const next = { ...(await getCashRegisterSettings(db)), ...patch };
  await putSetting(db, "cash_register", next);
  await audit(db, actor.id, "settings.cash_register", "settings", "cash_register", next);
  return next;
}

function publicSession(row: Record<string, unknown>): CashSession {
  return {
    id: str(row.id),
    locationId: row.location_id == null ? null : str(row.location_id),
    openedBy: str(row.opened_by),
    openedAt: str(row.opened_at),
    openingFloatCents: num(row.opening_float_cents),
    closedBy: row.closed_by == null ? null : str(row.closed_by),
    closedAt: row.closed_at == null ? null : str(row.closed_at),
    countedCents: row.counted_cents == null ? null : num(row.counted_cents),
    expectedCents: row.expected_cents == null ? null : num(row.expected_cents),
    varianceCents: row.variance_cents == null ? null : num(row.variance_cents),
    status: str(row.status) as "open" | "closed",
    notes: str(row.notes ?? ""),
  };
}

export async function getOpenCashSession(db: Db, locationId?: string | null) {
  const row = locationId
    ? await one(db, `SELECT * FROM cash_sessions WHERE status = 'open' AND location_id = $1 ORDER BY opened_at DESC LIMIT 1`, [
        locationId,
      ])
    : await one(db, `SELECT * FROM cash_sessions WHERE status = 'open' ORDER BY opened_at DESC LIMIT 1`);
  return row ? publicSession(row) : null;
}

export async function openCashSession(
  db: Db,
  actor: Actor,
  input: { openingFloatCents: number; locationId?: string | null; notes?: string },
) {
  if (!permits(actor, "payments.take") && !permits(actor, "pos.sell")) {
    throw new HttpError(403, "You do not have permission to open the till.");
  }
  const existing = await getOpenCashSession(db, input.locationId ?? null);
  if (existing) throw new HttpError(409, "A cash session is already open.");
  const floatCents = Math.max(0, Math.floor(input.openingFloatCents));
  const sessionId = id();
  const at = nowIso();
  await db.query(
    `INSERT INTO cash_sessions(id, location_id, opened_by, opened_at, opening_float_cents, status, notes)
     VALUES ($1,$2,$3,$4,$5,'open',$6)`,
    [sessionId, input.locationId ?? null, actor.id, at, floatCents, input.notes ?? ""],
  );
  await db.query(
    `INSERT INTO cash_movements(id, session_id, kind, amount_cents, reason, actor_id, created_at)
     VALUES ($1,$2,'float',$3,'Opening float',$4,$5)`,
    [id(), sessionId, floatCents, actor.id, at],
  );
  await audit(db, actor.id, "cash.open", "cash_session", sessionId, { floatCents });
  return publicSession((await one(db, `SELECT * FROM cash_sessions WHERE id = $1`, [sessionId]))!);
}

export async function recordCashMovement(
  db: Db,
  actor: Actor,
  input: { kind: "sale" | "refund" | "add" | "remove"; amountCents: number; reason?: string; paymentId?: string },
) {
  const session = await getOpenCashSession(db);
  if (!session) throw new HttpError(409, "Open a cash session before recording cash movements.");
  const amount = Math.abs(Math.floor(input.amountCents));
  if (amount <= 0) throw new HttpError(400, "Amount must be greater than zero.");
  const signed = input.kind === "refund" || input.kind === "remove" ? -amount : amount;
  await db.query(
    `INSERT INTO cash_movements(id, session_id, kind, amount_cents, reason, actor_id, created_at, payment_id)
     VALUES ($1,$2,$3,$4,$5,$6,$7,$8)`,
    [id(), session.id, input.kind, signed, input.reason ?? "", actor.id, nowIso(), input.paymentId ?? null],
  );
  await audit(db, actor.id, `cash.${input.kind}`, "cash_session", session.id, { amountCents: signed });
  return { ok: true, sessionId: session.id };
}

export async function expectedCashBalance(db: Db, sessionId: string) {
  const session = await one(db, `SELECT * FROM cash_sessions WHERE id = $1`, [sessionId]);
  if (!session) throw new HttpError(404, "Cash session not found.");
  const rows = await many(db, `SELECT amount_cents FROM cash_movements WHERE session_id = $1`, [sessionId]);
  const total = rows.reduce((sum, row) => sum + num(row.amount_cents), 0);
  return total;
}

export async function closeCashSession(
  db: Db,
  actor: Actor,
  input: { countedCents: number; notes?: string },
) {
  if (!permits(actor, "payments.take") && !permits(actor, "reports.view")) {
    throw new HttpError(403, "You do not have permission to close the till.");
  }
  const session = await getOpenCashSession(db);
  if (!session) throw new HttpError(409, "No open cash session.");
  const expected = await expectedCashBalance(db, session.id);
  const counted = Math.max(0, Math.floor(input.countedCents));
  const variance = counted - expected;
  const at = nowIso();
  await db.query(
    `UPDATE cash_sessions
     SET status = 'closed', closed_by = $2, closed_at = $3, counted_cents = $4, expected_cents = $5, variance_cents = $6, notes = CASE WHEN $7 = '' THEN notes ELSE $7 END
     WHERE id = $1 AND status = 'open'`,
    [session.id, actor.id, at, counted, expected, variance, input.notes ?? ""],
  );
  await audit(db, actor.id, "cash.close", "cash_session", session.id, { expected, counted, variance });
  return publicSession((await one(db, `SELECT * FROM cash_sessions WHERE id = $1`, [session.id]))!);
}
