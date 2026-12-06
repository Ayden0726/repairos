/**
 * Counter pack — tray audit, loyalty balance, staff roster, marketplace drafts,
 * PO batch labels, quote expiry chase, buy-back grading wizard.
 */
import { can, formatAud } from "@workshop/domain";
import { z } from "zod";
import type { Db } from "./db.js";
import { permits, HttpError,
  assertCan,
  audit,
  brisbaneToday,
  id,
  many,
  nowIso,
  num,
  one,
  putSetting,
  setting,
  str,
  type Actor, } from "./util.js";

export type RosterStation = "counter" | "bench" | "off" | "owner";

export type BuybackGradeRule = {
  grade: string;
  label: string;
  payoutBps: number; // percent of retail guide in basis points (8500 = 85%)
  notes: string;
};

export type CounterPackSettings = {
  loyaltyEarnBps: number; // cents earned per $100 spend → points as cents credit? Use: 100 = $1 credit per $100 spent
  quoteChaseAfterDays: number;
  quoteChaseEnabled: boolean;
  buybackGrades: BuybackGradeRule[];
};

export const DEFAULT_BUYBACK_GRADES: BuybackGradeRule[] = [
  { grade: "A", label: "A — like new", payoutBps: 7000, notes: "No scratches, full kit, battery ≥90%" },
  { grade: "B", label: "B — light wear", payoutBps: 5500, notes: "Light marks, battery ≥80%" },
  { grade: "C", label: "C — fair", payoutBps: 4000, notes: "Visible wear / dull screen, battery ≥70%" },
  { grade: "D", label: "D — parts / locked", payoutBps: 1500, notes: "Faulty, account lock, or heavy damage" },
];

export const DEFAULT_COUNTER_PACK: CounterPackSettings = {
  loyaltyEarnBps: 100, // $1 credit per $100 spent
  quoteChaseAfterDays: 3,
  quoteChaseEnabled: true,
  buybackGrades: DEFAULT_BUYBACK_GRADES,
};

export async function ensureCounterPackSchema(db: Db): Promise<void> {
  await db.exec(`
CREATE TABLE IF NOT EXISTS tray_audits (
  id TEXT PRIMARY KEY,
  started_at TEXT NOT NULL,
  finished_at TEXT,
  actor_id TEXT,
  expected_count INTEGER NOT NULL DEFAULT 0,
  found_count INTEGER NOT NULL DEFAULT 0,
  missing_count INTEGER NOT NULL DEFAULT 0,
  note TEXT NOT NULL DEFAULT ''
);
CREATE TABLE IF NOT EXISTS tray_audit_scans (
  id TEXT PRIMARY KEY,
  audit_id TEXT NOT NULL,
  tray TEXT NOT NULL DEFAULT '',
  job_id TEXT,
  job_number TEXT NOT NULL DEFAULT '',
  scanned_at TEXT NOT NULL,
  actor_id TEXT
);
CREATE TABLE IF NOT EXISTS staff_roster (
  id TEXT PRIMARY KEY,
  day TEXT NOT NULL,
  user_id TEXT NOT NULL,
  station TEXT NOT NULL,
  note TEXT NOT NULL DEFAULT '',
  updated_at TEXT NOT NULL,
  updated_by TEXT
);
CREATE TABLE IF NOT EXISTS loyalty_ledger (
  id TEXT PRIMARY KEY,
  customer_id TEXT NOT NULL,
  at TEXT NOT NULL,
  actor_id TEXT,
  kind TEXT NOT NULL,
  points INTEGER NOT NULL,
  balance_after INTEGER NOT NULL,
  note TEXT NOT NULL DEFAULT '',
  job_id TEXT,
  sale_id TEXT
);
`);
  for (const sql of [
    `ALTER TABLE customers ADD COLUMN IF NOT EXISTS loyalty_points INTEGER NOT NULL DEFAULT 0`,
    `ALTER TABLE customers ADD COLUMN IF NOT EXISTS loyalty_tier TEXT NOT NULL DEFAULT 'standard'`,
  ]) {
    await db.exec(sql);
  }
  const existing = await setting(db, "counter_pack", null as CounterPackSettings | null);
  if (!existing) await putSetting(db, "counter_pack", DEFAULT_COUNTER_PACK);
}

export async function getCounterPackSettings(db: Db): Promise<CounterPackSettings> {
  const cur = await setting(db, "counter_pack", DEFAULT_COUNTER_PACK);
  return {
    ...DEFAULT_COUNTER_PACK,
    ...cur,
    buybackGrades: cur.buybackGrades?.length ? cur.buybackGrades : DEFAULT_BUYBACK_GRADES,
  };
}

export async function saveCounterPackSettings(db: Db, actor: Actor, patch: Partial<CounterPackSettings>) {
  assertCan(actor, "notices.manage");
  const cur = await getCounterPackSettings(db);
  const next: CounterPackSettings = {
    ...cur,
    ...patch,
    loyaltyEarnBps: Math.max(0, Math.min(1000, Number(patch.loyaltyEarnBps ?? cur.loyaltyEarnBps) || 0)),
    quoteChaseAfterDays: Math.max(1, Math.min(30, Number(patch.quoteChaseAfterDays ?? cur.quoteChaseAfterDays) || 3)),
    buybackGrades: patch.buybackGrades?.length ? patch.buybackGrades : cur.buybackGrades,
  };
  await putSetting(db, "counter_pack", next);
  await audit(db, actor.id, "counter_pack.settings", "settings", "counter_pack", next);
  return next;
}

/** Start a tray audit: snapshot all open jobs that have a tray. */
export async function startTrayAudit(db: Db, actor: Actor) {
  const expected = await many(
    db,
    `SELECT id, number, tray, brand, model, status FROM jobs
     WHERE status NOT IN ('collected','cancelled') AND COALESCE(tray,'') <> ''
     ORDER BY tray, number`,
  );
  const auditId = id();
  await db.query(
    `INSERT INTO tray_audits(id, started_at, actor_id, expected_count) VALUES ($1,$2,$3,$4)`,
    [auditId, nowIso(), actor.id, expected.length],
  );
  await audit(db, actor.id, "tray_audit.start", "tray_audit", auditId, { expected: expected.length });
  return {
    id: auditId,
    expectedCount: expected.length,
    expected: expected.map((j) => ({
      jobId: str(j.id),
      number: str(j.number),
      tray: str(j.tray),
      device: `${str(j.brand)} ${str(j.model)}`.trim(),
      status: str(j.status),
    })),
  };
}

export async function scanTrayAudit(
  db: Db,
  actor: Actor,
  auditId: string,
  input: { tray?: string; jobNumber?: string },
) {
  const row = await one(db, `SELECT * FROM tray_audits WHERE id = $1`, [auditId]);
  if (!row) throw new HttpError(404, "Tray audit not found.");
  if (row.finished_at) throw new HttpError(409, "This tray audit is already finished.");

  let job =
    input.jobNumber
      ? await one(db, `SELECT * FROM jobs WHERE number = $1 OR id = $1`, [input.jobNumber.trim()])
      : input.tray
        ? await one(
            db,
            `SELECT * FROM jobs WHERE tray = $1 AND status NOT IN ('collected','cancelled') ORDER BY updated_at DESC LIMIT 1`,
            [input.tray.trim()],
          )
        : null;
  if (!job && input.tray) {
    // Allow scanning empty tray codes as present-but-empty markers
    await db.query(
      `INSERT INTO tray_audit_scans(id, audit_id, tray, job_id, job_number, scanned_at, actor_id) VALUES ($1,$2,$3,NULL,'',$4,$5)`,
      [id(), auditId, input.tray.trim(), nowIso(), actor.id],
    );
    return { ok: true, emptyTray: true, tray: input.tray.trim() };
  }
  if (!job) throw new HttpError(404, "No open job for that tray / number.");

  await db.query(
    `INSERT INTO tray_audit_scans(id, audit_id, tray, job_id, job_number, scanned_at, actor_id) VALUES ($1,$2,$3,$4,$5,$6,$7)`,
    [id(), auditId, str(job.tray || input.tray || ""), str(job.id), str(job.number), nowIso(), actor.id],
  );
  return {
    ok: true,
    jobId: str(job.id),
    number: str(job.number),
    tray: str(job.tray),
    device: `${str(job.brand)} ${str(job.model)}`.trim(),
  };
}

export async function finishTrayAudit(db: Db, actor: Actor, auditId: string, note?: string) {
  const row = await one(db, `SELECT * FROM tray_audits WHERE id = $1`, [auditId]);
  if (!row) throw new HttpError(404, "Tray audit not found.");
  const expected = await many(
    db,
    `SELECT id, number, tray, brand, model, status FROM jobs
     WHERE status NOT IN ('collected','cancelled') AND COALESCE(tray,'') <> ''`,
  );
  const scans = await many(db, `SELECT * FROM tray_audit_scans WHERE audit_id = $1`, [auditId]);
  const foundIds = new Set(scans.map((s) => str(s.job_id)).filter(Boolean));
  const missing = expected.filter((j) => !foundIds.has(str(j.id)));
  const foundCount = foundIds.size;
  await db.query(
    `UPDATE tray_audits SET finished_at = $2, found_count = $3, missing_count = $4, expected_count = $5, note = $6 WHERE id = $1`,
    [auditId, nowIso(), foundCount, missing.length, expected.length, str(note || "").slice(0, 500)],
  );
  await audit(db, actor.id, "tray_audit.finish", "tray_audit", auditId, {
    found: foundCount,
    missing: missing.length,
  });
  return {
    id: auditId,
    expectedCount: expected.length,
    foundCount,
    missingCount: missing.length,
    missing: missing.map((j) => ({
      jobId: str(j.id),
      number: str(j.number),
      tray: str(j.tray),
      device: `${str(j.brand)} ${str(j.model)}`.trim(),
      status: str(j.status),
    })),
    summaryLine:
      missing.length === 0
        ? `Tray audit clear · ${foundCount}/${expected.length} found`
        : `MISSING ${missing.length} · found ${foundCount}/${expected.length}`,
  };
}

export async function latestTrayAudit(db: Db) {
  const row = await one(db, `SELECT * FROM tray_audits ORDER BY started_at DESC LIMIT 1`);
  if (!row) return { audit: null };
  return {
    audit: {
      id: str(row.id),
      startedAt: str(row.started_at),
      finishedAt: row.finished_at ? str(row.finished_at) : null,
      expectedCount: num(row.expected_count),
      foundCount: num(row.found_count),
      missingCount: num(row.missing_count),
      note: str(row.note),
      open: !row.finished_at,
    },
  };
}

export async function customerLoyalty(db: Db, customerId: string) {
  const customer = await one(db, `SELECT * FROM customers WHERE id = $1`, [customerId]);
  if (!customer) throw new HttpError(404, "Customer not found.");
  const credit = await one<{ n: number }>(
    db,
    `SELECT COALESCE(SUM(amount_cents),0)::int AS n FROM store_credit WHERE customer_id = $1`,
    [customerId],
  );
  const ledger = await many(
    db,
    `SELECT * FROM loyalty_ledger WHERE customer_id = $1 ORDER BY at DESC LIMIT 40`,
    [customerId],
  );
  return {
    customerId,
    name: str(customer.name),
    phone: str(customer.phone),
    loyaltyPoints: num(customer.loyalty_points),
    loyaltyTier: str(customer.loyalty_tier || "standard"),
    storeCreditCents: num(credit?.n),
    ledger: ledger.map((r) => ({
      id: str(r.id),
      at: str(r.at),
      kind: str(r.kind),
      points: num(r.points),
      balanceAfter: num(r.balance_after),
      note: str(r.note),
    })),
  };
}

export async function adjustLoyalty(
  db: Db,
  actor: Actor,
  customerId: string,
  input: { points: number; note?: string; kind?: string },
) {
  if (!permits(actor, "payments.take") && !permits(actor, "refunds.manage")) {
    throw new HttpError(403, "You cannot adjust loyalty.");
  }
  const points = Math.round(Number(input.points));
  if (!Number.isFinite(points) || points === 0) throw new HttpError(400, "Enter a non-zero points change.");
  return db.tx(async (tx) => {
    const customer = await one(tx, `SELECT * FROM customers WHERE id = $1 FOR UPDATE`, [customerId]);
    if (!customer) throw new HttpError(404, "Customer not found.");
    const next = num(customer.loyalty_points) + points;
    if (next < 0) throw new HttpError(409, "Loyalty balance cannot go below zero.");
    await tx.query(`UPDATE customers SET loyalty_points = $2 WHERE id = $1`, [customerId, next]);
    await tx.query(
      `INSERT INTO loyalty_ledger(id, customer_id, at, actor_id, kind, points, balance_after, note) VALUES ($1,$2,$3,$4,$5,$6,$7,$8)`,
      [id(), customerId, nowIso(), actor.id, str(input.kind || (points > 0 ? "earn" : "redeem")), points, next, str(input.note || "").slice(0, 200)],
    );
    return { customerId, loyaltyPoints: next };
  });
}

export async function convertLoyaltyToCredit(db: Db, actor: Actor, customerId: string, points: number) {
  const pts = Math.round(Number(points));
  if (pts <= 0) throw new HttpError(400, "Enter points to convert.");
  // 1 point = 1 cent store credit
  const { issueStoreCredit } = await import("./commands.js");
  await adjustLoyalty(db, actor, customerId, {
    points: -pts,
    note: `Converted ${pts} pts to store credit`,
    kind: "convert",
  });
  await issueStoreCredit(db, actor, customerId, pts, `Loyalty convert ${pts} pts`, undefined);
  return customerLoyalty(db, customerId);
}

export async function getRoster(db: Db, day?: string) {
  const d = day || brisbaneToday();
  const users = await many(db, `SELECT id, name, role, active FROM users WHERE active = 1 ORDER BY name`);
  const rows = await many(db, `SELECT * FROM staff_roster WHERE day = $1`, [d]);
  const byUser = new Map(rows.map((r) => [str(r.user_id), r]));
  return {
    day: d,
    staff: users.map((u) => {
      const r = byUser.get(str(u.id));
      return {
        userId: str(u.id),
        name: str(u.name),
        role: str(u.role),
        station: (r ? str(r.station) : defaultStation(str(u.role))) as RosterStation,
        note: r ? str(r.note) : "",
      };
    }),
  };
}

function defaultStation(role: string): RosterStation {
  if (role === "technician") return "bench";
  if (role === "counter") return "counter";
  if (role === "owner") return "owner";
  return "counter";
}

export async function setRosterEntry(
  db: Db,
  actor: Actor,
  input: { day?: string; userId: string; station: RosterStation; note?: string },
) {
  if (actor.role !== "owner" && actor.role !== "admin") {
    throw new HttpError(403, "Only owner or admin can set the roster.");
  }
  const day = input.day || brisbaneToday();
  const user = await one(db, `SELECT id FROM users WHERE id = $1`, [input.userId]);
  if (!user) throw new HttpError(404, "Staff member not found.");
  const station = input.station;
  if (!["counter", "bench", "off", "owner"].includes(station)) {
    throw new HttpError(400, "Station must be counter, bench, off, or owner.");
  }
  const existing = await one(db, `SELECT id FROM staff_roster WHERE day = $1 AND user_id = $2`, [day, input.userId]);
  if (existing) {
    await db.query(`UPDATE staff_roster SET station = $2, note = $3, updated_at = $4, updated_by = $5 WHERE id = $1`, [
      str(existing.id),
      station,
      str(input.note || "").slice(0, 200),
      nowIso(),
      actor.id,
    ]);
  } else {
    await db.query(
      `INSERT INTO staff_roster(id, day, user_id, station, note, updated_at, updated_by) VALUES ($1,$2,$3,$4,$5,$6,$7)`,
      [id(), day, input.userId, station, str(input.note || "").slice(0, 200), nowIso(), actor.id],
    );
  }
  return getRoster(db, day);
}

export async function marketplaceDraft(db: Db, actor: Actor, unitId: string, channel: "ebay" | "facebook") {
  const { getRefurbUnit } = await import("./techbench-nq.js");
  const detail = await getRefurbUnit(db, actor, unitId);
  const u = (detail.unit ?? detail) as Record<string, unknown>;
  const title = [str(u.brand), str(u.model), str(u.storage), str(u.colour), str(u.cosmetic_grade || u.condition)]
    .filter(Boolean)
    .join(" ");
  const price = u.list_cents != null ? formatAud(num(u.list_cents)) : "POA";
  const listing = str(u.listing_text || "");
  const body =
    channel === "ebay"
      ? [
          title,
          "",
          listing || "Refurbished and tested in-store at TechBench NQ (Townsville).",
          "",
          `Price: ${price} AUD`,
          "Local pickup preferred. Postage available on request.",
          "Includes shop warranty as stated on the device card.",
          `Stock: ${str(u.stock_code || u.barcode || unitId)}`,
        ].join("\n")
      : [
          `📱 ${title}`,
          "",
          listing || "Refurbished · tested in Townsville",
          "",
          `💵 ${price}`,
          "📍 TechBench NQ — local pickup",
          `🔖 ${str(u.stock_code || "")}`,
        ].join("\n");
  return {
    channel,
    title: title.slice(0, 80),
    priceLabel: price,
    body,
    unitId,
  };
}

export async function enqueuePoPartLabels(db: Db, actor: Actor, orderId: string) {
  const order = await one(db, `SELECT * FROM supplier_orders WHERE id = $1`, [orderId]);
  if (!order) throw new HttpError(404, "Supplier order not found.");
  const part = await one(db, `SELECT * FROM parts WHERE id = $1`, [str(order.part_id)]);
  if (!part) throw new HttpError(404, "Part not found.");
  const qty = Math.max(1, num(order.qty_received) || num(order.qty) || 1);
  const path = `/api/parts/${str(part.id)}/label.pdf`;
  const labels = [] as { id: string; label: string }[];
  for (let i = 0; i < Math.min(qty, 40); i++) {
    const printId = id();
    await db.query(
      `INSERT INTO print_queue(id, kind, job_id, path, label, status, attempts, created_at, created_by)
       VALUES ($1,'label',NULL,$2,$3,'queued',0,$4,$5)`,
      [printId, path, `Part ${str(part.sku)} #${i + 1}`, nowIso(), actor.id],
    );
    labels.push({ id: printId, label: `Part ${str(part.sku)} #${i + 1}` });
  }
  await audit(db, actor.id, "print.batch_part_labels", "supplier_order", orderId, { qty: labels.length });
  return { queued: labels.length, partId: str(part.id), sku: str(part.sku), items: labels };
}

export async function runQuoteExpiryChase(db: Db, actor?: Actor) {
  const pack = await getCounterPackSettings(db);
  if (!pack.quoteChaseEnabled) return { sent: 0, skipped: 0, checked: 0 };
  const today = brisbaneToday();
  const rows = await many(
    db,
    `SELECT q.id AS quote_id, q.job_id, q.expires_on, q.version, j.number, j.status, c.phone, c.name
     FROM quotes q
     JOIN jobs j ON j.id = q.job_id
     JOIN customers c ON c.id = j.customer_id
     WHERE q.status = 'issued'
       AND q.expires_on IS NOT NULL
       AND q.expires_on <= $1
       AND j.status NOT IN ('collected','cancelled','ready_for_pickup')
     ORDER BY q.expires_on
     LIMIT 40`,
    [today],
  );
  const systemActor: Actor = actor ?? { id: "system", role: "owner", name: "Quote chase", email: "" };
  let sent = 0;
  let skipped = 0;
  for (const row of rows) {
    try {
      const { sendJobSms } = await import("./commands.js");
      await sendJobSms(db, systemActor, str(row.job_id), "quote");
      await db.query(`INSERT INTO job_notes(id, job_id, at, actor_id, body) VALUES ($1,$2,$3,$4,$5)`, [
        id(),
        str(row.job_id),
        nowIso(),
        systemActor.id,
        `Quote expiry chase SMS (expired ${str(row.expires_on)})`,
      ]);
      sent += 1;
    } catch {
      skipped += 1;
    }
  }
  return { sent, skipped, checked: rows.length };
}

export async function buybackQuote(
  db: Db,
  actor: Actor,
  input: {
    brand: string;
    model: string;
    storage?: string;
    grade: string;
    guideCents: number;
    imei?: string;
    customerId?: string;
    customerName?: string;
    customerPhone?: string;
    notes?: string;
    createTradeIn?: boolean;
  },
) {
  const pack = await getCounterPackSettings(db);
  const grade = pack.buybackGrades.find((g) => g.grade.toUpperCase() === input.grade.toUpperCase());
  if (!grade) throw new HttpError(400, "Pick a buy-back grade (A–D).");
  const guide = Math.round(Number(input.guideCents));
  if (!Number.isFinite(guide) || guide <= 0) throw new HttpError(400, "Enter a retail guide price.");
  const payoutCents = Math.round((guide * grade.payoutBps) / 10000);
  const result = {
    brand: input.brand.trim(),
    model: input.model.trim(),
    storage: str(input.storage || ""),
    grade: grade.grade,
    gradeLabel: grade.label,
    gradeNotes: grade.notes,
    guideCents: guide,
    payoutCents,
    payoutLabel: formatAud(payoutCents),
    guideLabel: formatAud(guide),
  };
  if (!input.createTradeIn) return { ...result, tradeInId: null as string | null };

  const { createTradeIn } = await import("./shop-features.js");
  let customerName = (input.customerName || "").trim();
  let customerPhone = (input.customerPhone || "").trim();
  if (input.customerId) {
    const customer = await one(db, `SELECT name, phone FROM customers WHERE id = $1`, [input.customerId]);
    if (customer) {
      customerName = customerName || str(customer.name);
      customerPhone = customerPhone || str(customer.phone);
    }
  }
  const trade = await createTradeIn(db, actor, {
    customerName: customerName || "Buy-back customer",
    customerPhone,
    model: [result.brand, result.model, result.storage].filter(Boolean).join(" "),
    imei: input.imei,
    grade: grade.grade,
    payoutCents,
    note: [grade.label, input.notes || ""].filter(Boolean).join(" — "),
  });
  return { ...result, tradeInId: str(trade.id) };
}

export const counterPackSettingsZod = z.object({
  loyaltyEarnBps: z.number().int().min(0).max(1000).optional(),
  quoteChaseAfterDays: z.number().int().min(1).max(30).optional(),
  quoteChaseEnabled: z.boolean().optional(),
});
