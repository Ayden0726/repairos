/**
 * Shop-floor pack — family visits, photo gates, follow-up nudges,
 * refurb ageing / price drops, supplier receive helpers, client update hints.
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
import { APP_VERSION, versionLabel } from "./version.js";

export type ShopFloorSettings = {
  requireHandoverPhotoBeforeReady: boolean;
  requireIntakePhotoBeforeReady: boolean;
  autoFollowUpEnabled: boolean;
  autoFollowUpAfterDays: number;
  autoFollowUpRepeatDays: number;
  clientMinVersion: string;
  clientUpdateNotes: string;
  clientUpdateUrl: string;
};

export const DEFAULT_SHOP_FLOOR: ShopFloorSettings = {
  requireHandoverPhotoBeforeReady: false,
  requireIntakePhotoBeforeReady: false,
  autoFollowUpEnabled: true,
  autoFollowUpAfterDays: 2,
  autoFollowUpRepeatDays: 3,
  clientMinVersion: "",
  clientUpdateNotes: "",
  clientUpdateUrl: "https://github.com/Ayden0726/repairos/releases",
};

export async function ensureShopFloorPackSchema(db: Db): Promise<void> {
  for (const sql of [
    `ALTER TABLE jobs ADD COLUMN IF NOT EXISTS family_visit_id TEXT`,
    `ALTER TABLE jobs ADD COLUMN IF NOT EXISTS family_visit_label TEXT NOT NULL DEFAULT ''`,
    `ALTER TABLE refurbished_units ADD COLUMN IF NOT EXISTS list_dropped_at TEXT`,
    `ALTER TABLE refurbished_units ADD COLUMN IF NOT EXISTS previous_list_cents INTEGER`,
  ]) {
    await db.exec(sql);
  }

  await db.exec(`
CREATE TABLE IF NOT EXISTS family_visits (
  id TEXT PRIMARY KEY,
  customer_id TEXT NOT NULL,
  label TEXT NOT NULL DEFAULT '',
  created_at TEXT NOT NULL,
  created_by TEXT
);
CREATE TABLE IF NOT EXISTS refurb_price_events (
  id TEXT PRIMARY KEY,
  unit_id TEXT NOT NULL,
  from_cents INTEGER,
  to_cents INTEGER NOT NULL,
  reason TEXT NOT NULL DEFAULT '',
  at TEXT NOT NULL,
  actor_id TEXT
);
`);

  const existing = await setting(db, "shop_floor", null as ShopFloorSettings | null);
  if (!existing) {
    await putSetting(db, "shop_floor", {
      ...DEFAULT_SHOP_FLOOR,
      clientMinVersion: APP_VERSION.version,
    } satisfies ShopFloorSettings);
  }
}

export async function getShopFloorSettings(db: Db): Promise<ShopFloorSettings> {
  const cur = await setting(db, "shop_floor", DEFAULT_SHOP_FLOOR);
  return { ...DEFAULT_SHOP_FLOOR, ...cur };
}

export async function saveShopFloorSettings(db: Db, actor: Actor, patch: Partial<ShopFloorSettings>) {
  assertCan(actor, "notices.manage");
  const cur = await getShopFloorSettings(db);
  const next: ShopFloorSettings = {
    ...cur,
    ...patch,
    autoFollowUpAfterDays: Math.max(1, Math.min(30, Number(patch.autoFollowUpAfterDays ?? cur.autoFollowUpAfterDays) || 2)),
    autoFollowUpRepeatDays: Math.max(1, Math.min(30, Number(patch.autoFollowUpRepeatDays ?? cur.autoFollowUpRepeatDays) || 3)),
    clientMinVersion: str(patch.clientMinVersion ?? cur.clientMinVersion).slice(0, 32),
    clientUpdateNotes: str(patch.clientUpdateNotes ?? cur.clientUpdateNotes).slice(0, 500),
    clientUpdateUrl: str(patch.clientUpdateUrl ?? cur.clientUpdateUrl).slice(0, 500),
  };
  await putSetting(db, "shop_floor", next);
  await audit(db, actor.id, "shop_floor.settings", "settings", "shop_floor", next);
  return next;
}

export function compareSemver(a: string, b: string): number {
  const pa = a.split(".").map((n) => Number.parseInt(n, 10) || 0);
  const pb = b.split(".").map((n) => Number.parseInt(n, 10) || 0);
  for (let i = 0; i < 3; i++) {
    const d = (pa[i] ?? 0) - (pb[i] ?? 0);
    if (d !== 0) return d;
  }
  return 0;
}

export async function clientUpdateStatus(db: Db, clientVersion?: string) {
  const floor = await getShopFloorSettings(db);
  const serverVersion = APP_VERSION.version;
  const min = floor.clientMinVersion || serverVersion;
  const current = str(clientVersion || "").trim() || "0.0.0";
  const behindMin = compareSemver(current, min) < 0;
  const behindServer = compareSemver(current, serverVersion) < 0;
  return {
    serverVersion,
    serverLabel: versionLabel(),
    clientVersion: current,
    minClientVersion: min,
    updateAvailable: behindMin || behindServer,
    required: behindMin,
    notes: floor.clientUpdateNotes || `${APP_VERSION.codename} ${APP_VERSION.version}`,
    downloadUrl: floor.clientUpdateUrl,
  };
}

export async function createOrAttachFamilyVisit(
  db: Db,
  actor: Actor,
  input: { customerId: string; visitId?: string; label?: string; jobId: string },
) {
  const customer = await one(db, `SELECT id, name FROM customers WHERE id = $1`, [input.customerId]);
  if (!customer) throw new HttpError(404, "Customer not found.");
  const job = await one(db, `SELECT * FROM jobs WHERE id = $1`, [input.jobId]);
  if (!job) throw new HttpError(404, "Job not found.");
  if (str(job.customer_id) !== str(customer.id)) {
    throw new HttpError(409, "Family visit must stay on the same customer.");
  }

  let visitId = str(input.visitId || "");
  let label = str(input.label || "").trim();
  if (!visitId) {
    visitId = id();
    if (!label) {
      const today = brisbaneToday();
      const count = num(
        (await one<{ n: number }>(
          db,
          `SELECT COUNT(*)::int AS n FROM family_visits WHERE customer_id = $1 AND created_at LIKE $2`,
          [str(customer.id), `${today}%`],
        ))?.n,
      );
      label = `Visit ${today}${count ? ` #${count + 1}` : ""}`;
    }
    await db.query(`INSERT INTO family_visits(id, customer_id, label, created_at, created_by) VALUES ($1,$2,$3,$4,$5)`, [
      visitId,
      str(customer.id),
      label,
      nowIso(),
      actor.id,
    ]);
  } else {
    const visit = await one(db, `SELECT * FROM family_visits WHERE id = $1`, [visitId]);
    if (!visit) throw new HttpError(404, "Family visit not found.");
    if (str(visit.customer_id) !== str(customer.id)) {
      throw new HttpError(409, "That visit belongs to another customer.");
    }
    label = str(visit.label) || label || "Family visit";
  }

  await db.query(`UPDATE jobs SET family_visit_id = $2, family_visit_label = $3, updated_at = $4 WHERE id = $1`, [
    str(job.id),
    visitId,
    label,
    nowIso(),
  ]);
  await audit(db, actor.id, "job.family_visit", "job", str(job.id), { visitId, label });
  return familyVisitDetail(db, visitId);
}

export async function familyVisitDetail(db: Db, visitId: string) {
  const visit = await one(db, `SELECT * FROM family_visits WHERE id = $1`, [visitId]);
  if (!visit) throw new HttpError(404, "Family visit not found.");
  const jobs = await many(
    db,
    `SELECT j.id, j.number, j.status, j.brand, j.model, j.device_type, j.fault, j.family_visit_label
     FROM jobs j WHERE j.family_visit_id = $1 ORDER BY j.created_at`,
    [visitId],
  );
  return {
    id: str(visit.id),
    customerId: str(visit.customer_id),
    label: str(visit.label),
    createdAt: str(visit.created_at),
    jobs: jobs.map((j) => ({
      id: str(j.id),
      number: str(j.number),
      status: str(j.status),
      brand: str(j.brand),
      model: str(j.model),
      deviceType: str(j.device_type),
      fault: str(j.fault),
      label: str(j.family_visit_label),
    })),
  };
}

export async function familyVisitForJob(db: Db, jobId: string) {
  const job = await one(db, `SELECT family_visit_id FROM jobs WHERE id = $1`, [jobId]);
  if (!job?.family_visit_id) return null;
  return familyVisitDetail(db, str(job.family_visit_id));
}

export async function assertReadyPhotoGate(db: Db, jobId: string) {
  const floor = await getShopFloorSettings(db);
  const attachments = await many(db, `SELECT kind FROM attachments WHERE job_id = $1`, [jobId]);
  const kinds = new Set(attachments.map((a) => str(a.kind)));
  if (floor.requireIntakePhotoBeforeReady && ![...kinds].some((k) => k === "intake" || k === "photo" || k.startsWith("intake"))) {
    throw new HttpError(409, "Attach at least one intake photo before marking ready (shop photo checklist).");
  }
  if (floor.requireHandoverPhotoBeforeReady && ![...kinds].some((k) => k === "handover" || k.startsWith("handover"))) {
    throw new HttpError(409, "Attach at least one handover photo before marking ready (shop photo checklist).");
  }
}

export async function runCollectionAutoNudges(db: Db, actor?: Actor) {
  const floor = await getShopFloorSettings(db);
  if (!floor.autoFollowUpEnabled) return { sent: 0, skipped: 0 };
  const today = brisbaneToday();
  const rows = await many(
    db,
    `SELECT f.*, j.number, j.brand, j.model, j.status, c.phone
     FROM collection_followups f
     JOIN jobs j ON j.id = f.job_id
     JOIN customers c ON c.id = j.customer_id
     WHERE j.status = 'ready_for_pickup'
       AND COALESCE(f.owner_decision, '') = ''
       AND f.next_follow_up_on IS NOT NULL
       AND f.next_follow_up_on <= $1
     ORDER BY f.next_follow_up_on
     LIMIT 40`,
    [today],
  );

  const systemActor: Actor = actor ?? {
    id: "system",
    role: "owner",
    name: "Auto follow-up",
    email: "",
  };
  let sent = 0;
  let skipped = 0;
  for (const row of rows) {
    try {
      const { sendJobSms } = await import("./commands.js");
      await sendJobSms(db, systemActor, str(row.job_id), "pickup_nudge");
    } catch {
      try {
        const { sendJobSms } = await import("./commands.js");
        await sendJobSms(db, systemActor, str(row.job_id), "ready");
      } catch {
        /* SMS may be simulated / already sent */
      }
    }
    try {
      const { recordCollectionContact } = await import("./techbench-nq.js");
      await recordCollectionContact(db, systemActor, str(row.job_id), "sms", "Automatic collection nudge");
      const next = addBrisbaneDays(today, floor.autoFollowUpRepeatDays);
      await db.query(`UPDATE collection_followups SET next_follow_up_on = $2, updated_at = $3 WHERE id = $1`, [
        str(row.id),
        next,
        nowIso(),
      ]);
      await db.query(`UPDATE jobs SET next_follow_up_on = $2 WHERE id = $1`, [str(row.job_id), next]);
      sent += 1;
    } catch {
      skipped += 1;
    }
  }
  return { sent, skipped, checked: rows.length };
}

function addBrisbaneDays(isoDate: string, days: number): string {
  const base = Date.parse(`${isoDate}T12:00:00+10:00`);
  const next = new Date(base + days * 86400000);
  const y = next.toLocaleString("en-AU", { timeZone: "Australia/Brisbane", year: "numeric" });
  const m = next.toLocaleString("en-AU", { timeZone: "Australia/Brisbane", month: "2-digit" });
  const d = next.toLocaleString("en-AU", { timeZone: "Australia/Brisbane", day: "2-digit" });
  return `${y}-${m}-${d}`;
}

export async function seedFollowUpSchedule(db: Db, jobId: string) {
  const floor = await getShopFloorSettings(db);
  if (!floor.autoFollowUpEnabled) return;
  const today = brisbaneToday();
  const next = addBrisbaneDays(today, floor.autoFollowUpAfterDays);
  await db.query(
    `UPDATE collection_followups SET next_follow_up_on = COALESCE(next_follow_up_on, $2), updated_at = $3 WHERE job_id = $1`,
    [jobId, next, nowIso()],
  );
  await db.query(`UPDATE jobs SET next_follow_up_on = COALESCE(next_follow_up_on, $2) WHERE id = $1`, [jobId, next]);
}

export async function refurbAgeingReport(db: Db, actor: Actor) {
  assertCan(actor, "reports.view");
  const { listRefurbUnits } = await import("./techbench-nq.js");
  const units = (await listRefurbUnits(db, actor)).units;
  const today = brisbaneToday();
  const bands = {
    d0_30: [] as Record<string, unknown>[],
    d31_60: [] as Record<string, unknown>[],
    d61_90: [] as Record<string, unknown>[],
    d90_plus: [] as Record<string, unknown>[],
  };
  const floorReady = [] as Record<string, unknown>[];

  for (const u of units) {
    const status = str(u.status);
    if (["sold", "parts_only"].includes(status)) continue;
    const acquired = str((u as Record<string, unknown>).acquired_on || (u as Record<string, unknown>).created_at).slice(0, 10);
    const age = acquired
      ? Math.max(0, Math.floor((Date.parse(`${today}T12:00:00+10:00`) - Date.parse(`${acquired}T12:00:00+10:00`)) / 86400000))
      : 0;
    const row = {
      ...u,
      daysInStock: age,
      ageBand: age <= 30 ? "0-30" : age <= 60 ? "31-60" : age <= 90 ? "61-90" : "90+",
    };
    if (age <= 30) bands.d0_30.push(row);
    else if (age <= 60) bands.d31_60.push(row);
    else if (age <= 90) bands.d61_90.push(row);
    else bands.d90_plus.push(row);
    if (status === "ready_for_sale") floorReady.push(row);
  }

  floorReady.sort((a, b) => num(b.daysInStock) - num(a.daysInStock));

  return {
    timezone: "Australia/Brisbane",
    currency: "AUD",
    bands: {
      "0-30": { count: bands.d0_30.length, units: bands.d0_30 },
      "31-60": { count: bands.d31_60.length, units: bands.d31_60 },
      "61-90": { count: bands.d61_90.length, units: bands.d61_90 },
      "90+": { count: bands.d90_plus.length, units: bands.d90_plus },
    },
    floorReadyToday: floorReady,
    summaryLine: `Floor ready ${floorReady.length} · 90+ days ${bands.d90_plus.length} · 61–90 ${bands.d61_90.length}`,
  };
}

export async function dropRefurbListPrice(
  db: Db,
  actor: Actor,
  unitId: string,
  input: { listCents: number; reason?: string },
) {
  if (!permits(actor, "stock.adjust") && !permits(actor, "reports.view")) {
    throw new HttpError(403, "You cannot change refurb list prices.");
  }
  const listCents = Math.round(Number(input.listCents));
  if (!Number.isFinite(listCents) || listCents < 0) throw new HttpError(400, "Enter a valid list price.");
  const unit = await one(db, `SELECT * FROM refurbished_units WHERE id = $1`, [unitId]);
  if (!unit) throw new HttpError(404, "Unit not found.");
  const from = unit.list_cents == null ? null : num(unit.list_cents);
  await db.query(
    `UPDATE refurbished_units SET previous_list_cents = $2, list_cents = $3, list_dropped_at = $4, updated_at = $4 WHERE id = $1`,
    [unitId, from, listCents, nowIso()],
  );
  await db.query(
    `INSERT INTO refurb_price_events(id, unit_id, from_cents, to_cents, reason, at, actor_id) VALUES ($1,$2,$3,$4,$5,$6,$7)`,
    [id(), unitId, from, listCents, str(input.reason || "Price drop").slice(0, 200), nowIso(), actor.id],
  );
  await audit(db, actor.id, "refurb.price_drop", "refurbished_unit", unitId, { from, to: listCents });
  return {
    id: unitId,
    previousListCents: from,
    listCents,
    label: from == null ? formatAud(listCents) : `${formatAud(from)} → ${formatAud(listCents)}`,
  };
}

export async function supplierOrdersBoard(db: Db) {
  const open = await many(
    db,
    `SELECT o.*, p.name AS part_name, p.sku, j.number AS job_number, j.brand, j.model
     FROM supplier_orders o
     LEFT JOIN parts p ON p.id = o.part_id
     LEFT JOIN jobs j ON j.id = o.job_id
     WHERE o.status NOT IN ('received','cancelled','closed')
     ORDER BY o.created_at DESC
     LIMIT 200`,
  );

  return {
    orders: open.map((o) => ({
      id: str(o.id),
      jobId: o.job_id ? str(o.job_id) : null,
      jobNumber: o.job_number ? str(o.job_number) : "",
      partName: str(o.part_name || ""),
      sku: str(o.sku || ""),
      supplier: str(o.supplier || ""),
      qty: num(o.qty),
      qtyReceived: num(o.qty_received),
      eta: str(o.eta || ""),
      status: str(o.status),
      device: [str(o.brand), str(o.model)].filter(Boolean).join(" "),
      remaining: Math.max(0, num(o.qty) - num(o.qty_received)),
      poPdfPath: `/api/supplier-orders/${str(o.id)}/po.pdf`,
    })),
  };
}

export const shopFloorSettingsZod = z.object({
  requireHandoverPhotoBeforeReady: z.boolean().optional(),
  requireIntakePhotoBeforeReady: z.boolean().optional(),
  autoFollowUpEnabled: z.boolean().optional(),
  autoFollowUpAfterDays: z.number().int().min(1).max(30).optional(),
  autoFollowUpRepeatDays: z.number().int().min(1).max(30).optional(),
  clientMinVersion: z.string().max(32).optional(),
  clientUpdateNotes: z.string().max(500).optional(),
  clientUpdateUrl: z.string().max(500).optional(),
});
