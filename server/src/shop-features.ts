import { can, formatAud, resolveSellPrice } from "@workshop/domain";
import type { Db } from "./db.js";
import { jobBundle } from "./readmodel.js";
import {
  DEFAULT_PRICING,
  DEFAULT_SHOP,
  HttpError,
  audit,
  brisbaneToday,
  id,
  many,
  nowIso,
  num,
  one,
  setting,
  str,
  type Actor,
} from "./util.js";

export async function pushNotification(
  db: Db,
  input: { kind: string; title: string; body: string; href?: string; dedupeKey?: string },
) {
  if (input.dedupeKey) {
    const existing = await one(db, `SELECT id FROM staff_notifications WHERE dedupe_key = $1`, [input.dedupeKey]);
    if (existing) return { id: str(existing.id), duplicate: true };
  }
  const notificationId = id();
  await db.query(
    `INSERT INTO staff_notifications(id, kind, title, body, href, dedupe_key, created_at) VALUES ($1,$2,$3,$4,$5,$6,$7)`,
    [notificationId, input.kind, input.title, input.body, input.href ?? null, input.dedupeKey ?? null, nowIso()],
  );
  return { id: notificationId, duplicate: false };
}

export async function listNotifications(db: Db, since?: string) {
  const rows = since
    ? await many(db, `SELECT * FROM staff_notifications WHERE created_at > $1 ORDER BY created_at DESC LIMIT 100`, [since])
    : await many(db, `SELECT * FROM staff_notifications ORDER BY created_at DESC LIMIT 100`);
  return {
    notifications: rows.map((row) => ({
      id: str(row.id),
      kind: str(row.kind),
      title: str(row.title),
      body: str(row.body),
      href: row.href ? str(row.href) : null,
      createdAt: str(row.created_at),
    })),
  };
}

export async function createWalkIn(
  db: Db,
  actor: Actor,
  input: { name: string; phone?: string; device?: string; note?: string },
) {
  const walkInId = id();
  await db.query(
    `INSERT INTO walk_ins(id, name, phone, device, note, status, created_at, created_by) VALUES ($1,$2,$3,$4,$5,'waiting',$6,$7)`,
    [walkInId, input.name.trim(), input.phone?.trim() ?? "", input.device?.trim() ?? "", input.note?.trim() ?? "", nowIso(), actor.id],
  );
  await pushNotification(db, {
    kind: "walk_in",
    title: "Walk-in waiting",
    body: `${input.name.trim()}${input.device ? ` · ${input.device}` : ""}`,
    href: `walkin:${walkInId}`,
    dedupeKey: `walkin:${walkInId}`,
  });
  return { id: walkInId };
}

export async function listWalkIns(db: Db) {
  return {
    walkIns: await many(db, `SELECT * FROM walk_ins WHERE status = 'waiting' ORDER BY created_at`),
  };
}

export async function getWalkIn(db: Db, walkInId: string) {
  const row = await one(db, `SELECT * FROM walk_ins WHERE id = $1`, [walkInId]);
  if (!row) throw new HttpError(404, "Walk-in not found.");
  if (str(row.status) !== "waiting") throw new HttpError(409, "That walk-in is already closed.");
  return row;
}

export async function markWalkInConverted(db: Db, walkInId: string, jobId: string) {
  await db.query(`UPDATE walk_ins SET status = 'converted', job_id = $2, converted_at = $3 WHERE id = $1`, [
    walkInId,
    jobId,
    nowIso(),
  ]);
}

export async function dismissWalkIn(db: Db, walkInId: string) {
  await db.query(`UPDATE walk_ins SET status = 'dismissed', converted_at = $2 WHERE id = $1 AND status = 'waiting'`, [
    walkInId,
    nowIso(),
  ]);
  return { ok: true };
}

export async function createTradeIn(
  db: Db,
  actor: Actor,
  input: {
    customerName: string;
    customerPhone?: string;
    model: string;
    imei?: string;
    grade: string;
    payoutCents: number;
    note?: string;
  },
) {
  if (input.payoutCents < 0) throw new HttpError(400, "Payout cannot be negative.");
  const tradeId = id();
  await db.query(
    `INSERT INTO trade_ins(id, customer_name, customer_phone, model, imei, grade, payout_cents, note, status, created_at, actor_id)
     VALUES ($1,$2,$3,$4,$5,$6,$7,$8,'open',$9,$10)`,
    [
      tradeId,
      input.customerName.trim(),
      input.customerPhone?.trim() ?? "",
      input.model.trim(),
      input.imei?.trim() ?? "",
      input.grade.trim(),
      input.payoutCents,
      input.note?.trim() ?? "",
      nowIso(),
      actor.id,
    ],
  );
  await audit(db, actor.id, "tradein.create", "trade_in", tradeId, { payoutCents: input.payoutCents });
  await pushNotification(db, {
    kind: "trade_in",
    title: "Trade-in recorded",
    body: `${input.model} · ${input.grade} · ${formatAud(input.payoutCents)}`,
    href: `tradein:${tradeId}`,
  });
  return { id: tradeId };
}

export async function listTradeIns(db: Db) {
  return { tradeIns: await many(db, `SELECT * FROM trade_ins ORDER BY created_at DESC LIMIT 100`) };
}

export async function setPartsEta(db: Db, actor: Actor, jobId: string, eta: string, note?: string) {
  const job = await one(db, `SELECT * FROM jobs WHERE id = $1 OR number = $1`, [jobId]);
  if (!job) throw new HttpError(404, "Job not found.");
  await db.query(`UPDATE jobs SET parts_eta = $2, parts_eta_note = $3, updated_at = $4 WHERE id = $1`, [
    str(job.id),
    eta,
    note?.trim() ?? "",
    nowIso(),
  ]);
  await audit(db, actor.id, "job.parts_eta", "job", str(job.id), { eta, note });
  await pushNotification(db, {
    kind: "parts_eta",
    title: `Parts ETA · ${str(job.number)}`,
    body: note?.trim() ? `${eta} · ${note.trim()}` : eta,
    href: `job:${str(job.id)}`,
    dedupeKey: `parts_eta:${str(job.id)}:${eta}`,
  });
  return { ok: true, partsEta: eta };
}

export async function listPresets(db: Db, model?: string) {
  const rows = model
    ? await many(db, `SELECT * FROM presets WHERE lower(device_model) = lower($1) ORDER BY repair_type`, [model])
    : await many(db, `SELECT * FROM presets ORDER BY device_model, repair_type`);
  return { presets: rows };
}

export async function upsertPreset(
  db: Db,
  actor: Actor,
  input: {
    id?: string;
    deviceModel: string;
    repairType: string;
    partGrade?: string;
    labourCents: number;
    estimatedMinutes: number;
  },
) {
  if (!can(actor.role, "pricing.manage") && !can(actor.role, "users.manage")) {
    throw new HttpError(403, "You do not have permission to do that.");
  }
  const presetId = input.id ?? id();
  const existing = await one(db, `SELECT id FROM presets WHERE id = $1`, [presetId]);
  if (existing) {
    await db.query(
      `UPDATE presets SET device_model = $2, repair_type = $3, part_grade = $4, labour_cents = $5, estimated_minutes = $6 WHERE id = $1`,
      [presetId, input.deviceModel, input.repairType, input.partGrade ?? "", input.labourCents, input.estimatedMinutes],
    );
  } else {
    await db.query(
      `INSERT INTO presets(id, device_model, repair_type, part_grade, labour_mode, labour_cents, estimated_minutes, checks_json)
       VALUES ($1,$2,$3,$4,'fixed',$5,$6,'[]')`,
      [presetId, input.deviceModel, input.repairType, input.partGrade ?? "", input.labourCents, input.estimatedMinutes],
    );
  }
  return { id: presetId };
}

export async function deletePreset(db: Db, actor: Actor, presetId: string) {
  if (!can(actor.role, "pricing.manage") && !can(actor.role, "users.manage")) {
    throw new HttpError(403, "You do not have permission to do that.");
  }
  const existing = await one(db, `SELECT id, device_model, repair_type FROM presets WHERE id = $1`, [presetId]);
  if (!existing) throw new HttpError(404, "That repair service was not found.");
  await db.query(`DELETE FROM presets WHERE id = $1`, [presetId]);
  await audit(db, actor.id, "preset.delete", "preset", presetId, {
    device_model: str(existing.device_model),
    repair_type: str(existing.repair_type),
  });
  return { ok: true };
}

export async function cashUp(db: Db, actor: Actor, day = brisbaneToday()) {
  if (!can(actor.role, "reports.view")) throw new HttpError(403, "You do not have permission to do that.");
  const start = `${day}T00:00:00.000+10:00`;
  const end = `${day}T23:59:59.999+10:00`;
  const payments = await many(
    db,
    `SELECT method, kind, status, amount_cents FROM payments WHERE created_at >= $1 AND created_at <= $2 AND status = 'confirmed'`,
    [start, end],
  );
  const byMethod: Record<string, number> = {};
  let total = 0;
  for (const row of payments) {
    const method = str(row.method) || "other";
    byMethod[method] = (byMethod[method] ?? 0) + num(row.amount_cents);
    total += num(row.amount_cents);
  }
  const closed = await many(
    db,
    `SELECT id, number, status FROM jobs WHERE status = 'collected' AND updated_at >= $1 AND updated_at <= $2`,
    [start, end],
  );
  const credits = await many(
    db,
    `SELECT amount_cents FROM store_credit WHERE created_at >= $1 AND created_at <= $2`,
    [start, end],
  );
  const creditCents = credits.reduce((sum, row) => sum + num(row.amount_cents), 0);
  return {
    day,
    totalCents: total,
    byMethod,
    jobsClosed: closed.length,
    storeCreditCents: creditCents,
  };
}

export async function deadStock(db: Db, actor: Actor, days = 90) {
  if (!can(actor.role, "reports.view")) throw new HttpError(403, "You do not have permission to do that.");
  const cutoff = new Date(Date.now() - days * 86400000).toISOString();
  const rows = await many(
    db,
    `SELECT p.*, (
        SELECT MAX(at) FROM stock_movements m WHERE m.part_id = p.id AND m.kind IN ('fit','sale')
      ) AS last_fitted
     FROM parts p
     WHERE p.active = 1 AND p.on_hand > 0
     ORDER BY last_fitted NULLS FIRST, p.name`,
  );
  return {
    days,
    parts: rows
      .filter((row) => !row.last_fitted || str(row.last_fitted) < cutoff)
      .map((row) => ({
        id: str(row.id),
        sku: str(row.sku),
        name: str(row.name),
        onHand: num(row.on_hand),
        lastFitted: row.last_fitted ? str(row.last_fitted) : null,
      })),
  };
}

export async function techThroughput(db: Db, actor: Actor, days = 7) {
  if (!can(actor.role, "reports.view")) throw new HttpError(403, "You do not have permission to do that.");
  const cutoff = new Date(Date.now() - days * 86400000).toISOString();
  const completed = await many(
    db,
    `SELECT j.assignee_id, u.name, COUNT(*)::int AS jobs
     FROM jobs j
     LEFT JOIN users u ON u.id = j.assignee_id
     WHERE j.status = 'collected' AND j.updated_at >= $1
     GROUP BY j.assignee_id, u.name
     ORDER BY jobs DESC`,
    [cutoff],
  );
  const sessions = await many(
    db,
    `SELECT t.technician_id, u.name, t.started_at, t.paused_at, t.ended_at
     FROM timer_sessions t
     LEFT JOIN users u ON u.id = t.technician_id
     WHERE t.started_at >= $1`,
    [cutoff],
  );
  const byTech = new Map<string, { technician_id: string; name: string; seconds: number }>();
  const now = Date.now();
  for (const row of sessions) {
    const key = str(row.technician_id);
    const start = Date.parse(str(row.started_at));
    const end = row.ended_at ? Date.parse(str(row.ended_at)) : now;
    let seconds = Math.max(0, Math.floor((end - start) / 1000));
    if (row.paused_at && !row.ended_at) {
      seconds = Math.max(0, Math.floor((Date.parse(str(row.paused_at)) - start) / 1000));
    }
    const current = byTech.get(key) ?? { technician_id: key, name: str(row.name || "Unassigned"), seconds: 0 };
    current.seconds += seconds;
    byTech.set(key, current);
  }
  return { days, completed, timers: [...byTech.values()].sort((a, b) => b.seconds - a.seconds) };
}

export async function importPartsCsv(db: Db, actor: Actor, csv: string) {
  if (!can(actor.role, "stock.adjust")) throw new HttpError(403, "You do not have permission to do that.");
  const pricing = await setting(db, "pricing", DEFAULT_PRICING);
  const lines = csv
    .split(/\r?\n/)
    .map((line) => line.trim())
    .filter(Boolean);
  if (lines.length === 0) throw new HttpError(400, "The CSV is empty.");
  const header = lines[0]!.toLowerCase();
  const start = header.includes("sku") ? 1 : 0;
  let created = 0;
  let updated = 0;
  const preview: Array<{ sku: string; name: string; costCents: number; sellCents: number }> = [];
  for (const line of lines.slice(start)) {
    const cols = line.split(",").map((c) => c.trim().replace(/^"|"$/g, ""));
    const sku = cols[0] ?? "";
    const name = cols[1] ?? sku;
    const costCents = Math.round(Number(cols[2] ?? "0") * (String(cols[2] ?? "").includes(".") ? 100 : 1));
    if (!sku) continue;
    const sell = resolveSellPrice({
      costCents: Number.isFinite(costCents) ? costCents : 0,
      manualSellCents: null,
      partMarkupBps: null,
      categoryMarkupBps: null,
      shopMarkupBps: pricing.shopMarkupBps,
    });
    preview.push({ sku, name, costCents: Number.isFinite(costCents) ? costCents : 0, sellCents: sell.sellCents });
    const existing = await one(db, `SELECT id FROM parts WHERE sku = $1 OR barcode = $1`, [sku]);
    if (existing) {
      await db.query(`UPDATE parts SET name = $2, cost_cents = $3 WHERE id = $1`, [
        str(existing.id),
        name,
        Number.isFinite(costCents) ? costCents : 0,
      ]);
      updated += 1;
    } else {
      const partId = id();
      await db.query(
        `INSERT INTO parts(id, sku, barcode, name, models, grade, supplier, category_id, cost_cents, bin, reorder_point, on_hand, reserved, gst_treatment, active)
         VALUES ($1,$2,$2,$3,'','','',NULL,$4,'',0,0,0,'inclusive',1)`,
        [partId, sku, name, Number.isFinite(costCents) ? costCents : 0],
      );
      created += 1;
    }
  }
  await audit(db, actor.id, "parts.import", "parts", "csv", { created, updated });
  return { created, updated, preview: preview.slice(0, 40) };
}

export async function waitingBoard(db: Db) {
  const shop = await setting(db, "shop", DEFAULT_SHOP);
  const rows = await many(
    db,
    `SELECT number, status, brand, model, tray, next_action, promised_on, parts_eta, parts_eta_note
     FROM jobs
     WHERE status IN ('intake','diagnosis','quoted','waiting_parts','in_repair','ready_for_pickup')
     ORDER BY
       CASE status
         WHEN 'ready_for_pickup' THEN 0
         WHEN 'in_repair' THEN 1
         WHEN 'waiting_parts' THEN 2
         WHEN 'quoted' THEN 3
         WHEN 'diagnosis' THEN 4
         ELSE 5
       END,
       created_at`,
  );
  return {
    shopName: (shop.name || "").trim() || "Workshop",
    updatedAt: nowIso(),
    jobs: rows.map((row) => ({
      number: str(row.number),
      status: str(row.status),
      device: `${str(row.brand)} ${str(row.model)}`.trim(),
      tray: row.tray ? str(row.tray) : null,
      nextAction: str(row.next_action),
      promisedOn: row.promised_on ? str(row.promised_on) : null,
      partsEta: row.parts_eta ? str(row.parts_eta) : null,
      partsEtaNote: row.parts_eta_note ? str(row.parts_eta_note) : null,
    })),
  };
}

export function waitingBoardHtml(board: Awaited<ReturnType<typeof waitingBoard>>): string {
  const groups: Record<string, typeof board.jobs> = {
    ready_for_pickup: [],
    in_repair: [],
    waiting_parts: [],
    other: [],
  };
  for (const job of board.jobs) {
    if (job.status === "ready_for_pickup") groups.ready_for_pickup!.push(job);
    else if (job.status === "in_repair") groups.in_repair!.push(job);
    else if (job.status === "waiting_parts") groups.waiting_parts!.push(job);
    else groups.other!.push(job);
  }
  const section = (title: string, jobs: typeof board.jobs) =>
    `<section><h2>${title}</h2><ul>${jobs
      .map(
        (j) =>
          `<li><strong>${j.number}</strong> ${j.device}${j.tray ? ` · tray ${j.tray}` : ""}${
            j.partsEta ? ` · parts ${j.partsEta}` : ""
          }</li>`,
      )
      .join("")}</ul></section>`;
  return `<!doctype html><html><head><meta charset="utf-8"/><meta http-equiv="refresh" content="20"/>
<title>${board.shopName} · Waiting board</title>
<style>
  body{margin:0;font-family:Segoe UI,system-ui,sans-serif;background:#0f141a;color:#f4f6f8}
  header{padding:24px 32px;background:#1c232b}
  h1{margin:0;font-size:42px;font-weight:600}
  p{margin:8px 0 0;opacity:.7}
  main{display:grid;grid-template-columns:repeat(auto-fit,minmax(280px,1fr));gap:20px;padding:24px 32px}
  section{background:#182029;border-radius:16px;padding:20px}
  h2{margin:0 0 12px;font-size:22px;color:#7eb6ff}
  ul{list-style:none;margin:0;padding:0}
  li{padding:10px 0;border-bottom:1px solid #2a3440;font-size:20px}
  li:last-child{border:0}
</style></head><body>
<header><h1>${board.shopName}</h1><p>Live board · refreshes every 20s</p></header>
<main>
${section("Ready for pickup", groups.ready_for_pickup!)}
${section("On the bench", groups.in_repair!)}
${section("Waiting on parts", groups.waiting_parts!)}
${section("In progress", groups.other!)}
</main></body></html>`;
}

export async function trayMap(db: Db) {
  const rows = await many(
    db,
    `SELECT number, status, brand, model, tray, parts_eta, customer_id FROM jobs
     WHERE tray IS NOT NULL AND tray <> '' AND status NOT IN ('collected','cancelled')
     ORDER BY tray, number`,
  );
  return {
    trays: rows.map((row) => ({
      tray: str(row.tray),
      number: str(row.number),
      status: str(row.status),
      device: `${str(row.brand)} ${str(row.model)}`.trim(),
      partsEta: row.parts_eta ? str(row.parts_eta) : null,
    })),
  };
}

export async function uncollectedCalendar(db: Db, actor: Actor) {
  if (!can(actor.role, "reports.view")) throw new HttpError(403, "You do not have permission to do that.");
  const tasks = await many(
    db,
    `SELECT t.*, j.number, j.tray, j.status, j.brand, j.model, c.name AS customer_name, c.phone AS customer_phone
     FROM qld_tasks t
     JOIN jobs j ON j.id = t.job_id
     JOIN customers c ON c.id = j.customer_id
     ORDER BY t.review_on`,
  );
  return {
    reviews: tasks.map((row) => ({
      jobId: str(row.job_id),
      number: str(row.number),
      reviewOn: str(row.review_on),
      status: str(row.status),
      tray: row.tray ? str(row.tray) : null,
      customerName: str(row.customer_name),
      customerPhone: str(row.customer_phone),
      device: `${str(row.brand)} ${str(row.model)}`.trim(),
    })),
  };
}

export async function createWarrantyFromJob(db: Db, actor: Actor, jobId: string, issue: string) {
  const job = await one(db, `SELECT * FROM jobs WHERE id = $1 OR number = $1`, [jobId]);
  if (!job) throw new HttpError(404, "Job not found.");
  const invoice = await one(db, `SELECT id FROM invoices WHERE job_id = $1 ORDER BY created_at DESC LIMIT 1`, [str(job.id)]);
  const claimId = id();
  await db.query(
    `INSERT INTO warranty_claims(id, job_id, invoice_id, part_id, issue, assessment, resolution, created_at)
     VALUES ($1,$2,$3,NULL,$4,'','',$5)`,
    [claimId, str(job.id), invoice ? str(invoice.id) : null, issue.trim(), nowIso()],
  );
  await audit(db, actor.id, "warranty.create", "warranty", claimId, { fromJob: str(job.number) });
  await pushNotification(db, {
    kind: "warranty",
    title: `Warranty · ${str(job.number)}`,
    body: issue.trim(),
    href: `job:${str(job.id)}`,
  });
  return { id: claimId, invoiceId: invoice ? str(invoice.id) : null };
}

export async function readyBalanceText(db: Db, jobId: string): Promise<string> {
  try {
    const bundle = await jobBundle(db, jobId);
    if (!bundle) return "";
    const due = num(bundle.money.repairDueCents) + num(bundle.money.diagnosticDueCents);
    return due > 0 ? ` Balance owing ${formatAud(due)}.` : "";
  } catch {
    return "";
  }
}

export async function snapshotInbox(db: Db) {
  const ready = await many(
    db,
    `SELECT j.id, j.number, j.brand, j.model, c.name AS customer_name
     FROM jobs j JOIN customers c ON c.id = j.customer_id
     WHERE j.status = 'ready_for_pickup' ORDER BY j.updated_at DESC LIMIT 20`,
  );
  const low = await many(
    db,
    `SELECT id, sku, name, on_hand, reserved, reorder_point FROM parts
     WHERE active = 1 AND (on_hand - reserved) <= reorder_point ORDER BY name LIMIT 20`,
  );
  const walkIns = await many(db, `SELECT id, name, device, created_at FROM walk_ins WHERE status = 'waiting' ORDER BY created_at`);
  return {
    readyCount: ready.length,
    lowStockCount: low.length,
    walkInCount: walkIns.length,
    ready: ready.map((row) => ({
      id: str(row.id),
      number: str(row.number),
      device: `${str(row.brand)} ${str(row.model)}`.trim(),
      customerName: str(row.customer_name),
    })),
    lowStock: low.map((row) => ({
      id: str(row.id),
      sku: str(row.sku),
      name: str(row.name),
      available: num(row.on_hand) - num(row.reserved),
      reorderPoint: num(row.reorder_point),
    })),
    walkIns: walkIns.map((row) => ({
      id: str(row.id),
      name: str(row.name),
      device: str(row.device),
      createdAt: str(row.created_at),
    })),
  };
}
