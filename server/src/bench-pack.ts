/**
 * Bench Pack 2.0.15 — express lanes, parts ETA board, tech handoffs,
 * uncollected ladder, counter scripts, photo compare, referral report,
 * trade-in → inventory, multi-shop day sheet.
 */
import { can, formatAud } from "@workshop/domain";
import type { Db } from "./db.js";
import { sendJobSms } from "./commands.js";
import { permits, HttpError,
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

export type ExpressLane = {
  id: string;
  label: string;
  fault: string;
  checklistKey: string;
  templateFault: string;
  tests: string[];
};

export const DEFAULT_EXPRESS_LANES: ExpressLane[] = [
  {
    id: "screen",
    label: "Screen only",
    fault: "Cracked / dead screen",
    checklistKey: "screen",
    templateFault: "Screen",
    tests: ["Powers on", "Display", "Touch", "Cameras", "Face ID / fingerprint"],
  },
  {
    id: "battery",
    label: "Battery",
    fault: "Battery health / swelling / not holding charge",
    checklistKey: "battery",
    templateFault: "Battery",
    tests: ["Powers on", "Charges", "Battery health check", "Buttons"],
  },
  {
    id: "liquid",
    label: "Liquid",
    fault: "Liquid damage — assess corrosion and shorts",
    checklistKey: "liquid",
    templateFault: "Liquid",
    tests: ["Powers on", "Display", "Touch", "Cameras", "Mic / speaker", "Charges", "Buttons"],
  },
];

export const DEFAULT_COUNTER_SCRIPTS = [
  {
    id: "why-deposit",
    title: "Why a deposit?",
    body: "We order parts specifically for your device. A deposit holds the part and covers restocking if you decide not to go ahead after diagnosis.",
  },
  {
    id: "how-long",
    title: "How long will it take?",
    body: "Most screen and battery jobs finish same day if the part is in stock. If we need to order, we'll SMS the ETA and keep you updated.",
  },
  {
    id: "data-safe",
    title: "Will I lose my data?",
    body: "We don't wipe devices for standard repairs. Back up if you can — we still treat every handset as if it has irreplaceable photos.",
  },
  {
    id: "aftermarket",
    title: "Aftermarket vs OEM?",
    body: "We stock quality Soft OLED and OEM-grade options. Soft OLED is the value pick; OEM keeps True Tone / Face ID behaviour closest to original. We'll quote both when it matters.",
  },
  {
    id: "warranty",
    title: "What's the warranty?",
    body: "Parts and labour are covered for the warranty window on your ticket (usually 90 days). Keep your job number — that's all we need for a return.",
  },
];

export const DEFAULT_REFERRAL_SOURCES = [
  "Google",
  "Walk-by",
  "Friend / family",
  "Facebook",
  "Instagram",
  "Returning customer",
  "Other",
];

export type ShopSite = {
  id: string;
  name: string;
  code: string;
  active: boolean;
};

export async function ensureBenchPackDefaults(db: Db) {
  if (!(await setting(db, "express_lanes", null as unknown as ExpressLane[] | null))) {
    await putSetting(db, "express_lanes", DEFAULT_EXPRESS_LANES);
  }
  if (!(await setting(db, "counter_scripts", null as unknown as typeof DEFAULT_COUNTER_SCRIPTS | null))) {
    await putSetting(db, "counter_scripts", DEFAULT_COUNTER_SCRIPTS);
  }
  if (!(await setting(db, "referral_sources", null as unknown as string[] | null))) {
    await putSetting(db, "referral_sources", DEFAULT_REFERRAL_SOURCES);
  }
  const shops = (await setting(db, "shop_sites", null as unknown as ShopSite[] | null)) as ShopSite[] | null;
  if (!shops?.length) {
    const shop = (await setting(db, "shop", { name: "Workshop" })) as { name?: string };
    await putSetting(db, "shop_sites", [
      { id: "shop-main", name: shop.name || "Main shop", code: "MAIN", active: true },
    ]);
  }
  const sms = ((await setting(db, "sms_templates", {})) as Record<string, string>) || {};
  let dirty = false;
  if (!sms.parts_arrived) {
    sms.parts_arrived = "{{shop}}: good news — parts for {{number}} ({{device}}) have arrived. We'll start work shortly.";
    dirty = true;
  }
  if (!sms.uncollected_d3) {
    sms.uncollected_d3 = "{{shop}}: friendly reminder — your {{device}} ({{number}}) is ready to collect.";
    dirty = true;
  }
  if (!sms.uncollected_d7) {
    sms.uncollected_d7 =
      "{{shop}}: your {{device}} ({{number}}) has been ready for a week. Please collect soon to avoid storage fees.";
    dirty = true;
  }
  if (!sms.uncollected_d14) {
    sms.uncollected_d14 =
      "{{shop}}: final notice — {{device}} ({{number}}) has been ready 14 days. Storage fees may apply; contact us today.";
    dirty = true;
  }
  if (dirty) await putSetting(db, "sms_templates", sms);
}

export async function listExpressLanes(db: Db) {
  const lanes = (await setting(db, "express_lanes", DEFAULT_EXPRESS_LANES)) as ExpressLane[];
  return { lanes: Array.isArray(lanes) && lanes.length ? lanes : DEFAULT_EXPRESS_LANES };
}

export async function listCounterScripts(db: Db) {
  const scripts = (await setting(db, "counter_scripts", DEFAULT_COUNTER_SCRIPTS)) as typeof DEFAULT_COUNTER_SCRIPTS;
  return { scripts: Array.isArray(scripts) && scripts.length ? scripts : DEFAULT_COUNTER_SCRIPTS };
}

export async function saveCounterScripts(
  db: Db,
  actor: Actor,
  scripts: { id?: string; title: string; body: string }[],
) {
  if (!permits(actor, "users.manage") && !permits(actor, "pricing.manage")) {
    throw new HttpError(403, "You do not have permission to do that.");
  }
  const cleaned = scripts
    .map((s) => ({ id: s.id?.trim() || id(), title: s.title.trim(), body: s.body.trim() }))
    .filter((s) => s.title && s.body);
  await putSetting(db, "counter_scripts", cleaned);
  await audit(db, actor.id, "counter_scripts.save", "settings", "counter_scripts", { count: cleaned.length });
  return { scripts: cleaned };
}

export async function listReferralSources(db: Db) {
  const sources = (await setting(db, "referral_sources", DEFAULT_REFERRAL_SOURCES)) as string[];
  return { sources: Array.isArray(sources) && sources.length ? sources : DEFAULT_REFERRAL_SOURCES };
}

export async function listShopSites(db: Db) {
  await ensureBenchPackDefaults(db);
  const shops = (await setting(db, "shop_sites", [])) as ShopSite[];
  return { shops: shops.filter((s) => s.active !== false) };
}

export async function saveShopSites(db: Db, actor: Actor, shops: ShopSite[]) {
  if (!permits(actor, "users.manage")) throw new HttpError(403, "You do not have permission to do that.");
  const cleaned = shops
    .map((s) => ({
      id: s.id?.trim() || id(),
      name: s.name.trim(),
      code: (s.code || s.name).trim().toUpperCase().slice(0, 8),
      active: s.active !== false,
    }))
    .filter((s) => s.name);
  if (!cleaned.length) throw new HttpError(400, "Keep at least one shop.");
  await putSetting(db, "shop_sites", cleaned);
  await audit(db, actor.id, "shop_sites.save", "settings", "shop_sites", { count: cleaned.length });
  return { shops: cleaned };
}

export async function partsEtaBoard(db: Db) {
  const orders = await many(
    db,
    `SELECT o.*, p.name AS part_name, p.sku, j.number AS job_number, j.brand, j.model, j.status AS job_status,
            c.name AS customer_name, c.phone AS customer_phone
     FROM supplier_orders o
     JOIN parts p ON p.id = o.part_id
     LEFT JOIN jobs j ON j.id = o.job_id
     LEFT JOIN customers c ON c.id = j.customer_id
     WHERE o.status IN ('ordered','partial')
     ORDER BY CASE WHEN o.eta IS NULL OR o.eta = '' THEN '9999-99-99' ELSE o.eta END, o.created_at`,
  );
  const jobEtas = await many(
    db,
    `SELECT j.id, j.number, j.parts_eta, j.parts_eta_note, j.brand, j.model, j.status,
            c.name AS customer_name, c.phone AS customer_phone
     FROM jobs j JOIN customers c ON c.id = j.customer_id
     WHERE j.parts_eta IS NOT NULL AND j.parts_eta <> ''
       AND j.status IN ('awaiting_parts','in_repair','diagnosing','awaiting_approval')
       AND COALESCE(j.quote_only,0) = 0
     ORDER BY j.parts_eta`,
  );
  const today = brisbaneToday();
  return {
    day: today,
    orders: orders.map((row) => ({
      id: str(row.id),
      partName: str(row.part_name),
      sku: str(row.sku),
      supplier: str(row.supplier),
      qty: num(row.qty),
      qtyReceived: num(row.qty_received),
      eta: row.eta ? str(row.eta) : null,
      status: str(row.status),
      jobId: row.job_id ? str(row.job_id) : null,
      jobNumber: row.job_number ? str(row.job_number) : null,
      customerName: row.customer_name ? str(row.customer_name) : null,
      customerPhone: row.customer_phone ? str(row.customer_phone) : null,
      device: row.brand ? `${str(row.brand)} ${str(row.model)}`.trim() : null,
      overdue: row.eta ? str(row.eta) < today : false,
    })),
    jobEtas: jobEtas.map((row) => ({
      id: str(row.id),
      number: str(row.number),
      partsEta: str(row.parts_eta),
      note: str(row.parts_eta_note ?? ""),
      status: str(row.status),
      customerName: str(row.customer_name),
      customerPhone: str(row.customer_phone ?? ""),
      device: `${str(row.brand)} ${str(row.model)}`.trim(),
      overdue: str(row.parts_eta) < today,
    })),
  };
}

export async function notifyPartsArrived(db: Db, actor: Actor, jobId: string) {
  try {
    return await sendJobSms(db, actor, jobId, "parts_arrived" as never);
  } catch (err) {
    return { error: err instanceof HttpError ? err.message : "SMS failed" };
  }
}

export async function createHandoffNote(db: Db, actor: Actor, body: string, jobId?: string) {
  const text = body.trim();
  if (!text) throw new HttpError(400, "Write a handoff note.");
  const noteId = id();
  await db.query(
    `INSERT INTO shift_handoffs(id, body, job_id, from_actor_id, created_at) VALUES ($1,$2,$3,$4,$5)`,
    [noteId, text, jobId ?? null, actor.id, nowIso()],
  );
  await audit(db, actor.id, "handoff.create", "handoff", noteId, { jobId });
  return { id: noteId };
}

export async function listHandoffNotes(db: Db, includeAcked = false) {
  const rows = includeAcked
    ? await many(
        db,
        `SELECT h.*, u.name AS from_name, a.name AS ack_name, j.number AS job_number
         FROM shift_handoffs h
         LEFT JOIN users u ON u.id = h.from_actor_id
         LEFT JOIN users a ON a.id = h.ack_actor_id
         LEFT JOIN jobs j ON j.id = h.job_id
         ORDER BY h.created_at DESC LIMIT 40`,
      )
    : await many(
        db,
        `SELECT h.*, u.name AS from_name, a.name AS ack_name, j.number AS job_number
         FROM shift_handoffs h
         LEFT JOIN users u ON u.id = h.from_actor_id
         LEFT JOIN users a ON a.id = h.ack_actor_id
         LEFT JOIN jobs j ON j.id = h.job_id
         WHERE h.ack_at IS NULL
         ORDER BY h.created_at DESC LIMIT 40`,
      );
  return {
    notes: rows.map((row) => ({
      id: str(row.id),
      body: str(row.body),
      jobId: row.job_id ? str(row.job_id) : null,
      jobNumber: row.job_number ? str(row.job_number) : null,
      fromName: str(row.from_name ?? "Staff"),
      createdAt: str(row.created_at),
      ackAt: row.ack_at ? str(row.ack_at) : null,
      ackName: row.ack_name ? str(row.ack_name) : null,
    })),
  };
}

export async function ackHandoffNote(db: Db, actor: Actor, noteId: string) {
  const row = await one(db, `SELECT * FROM shift_handoffs WHERE id = $1`, [noteId]);
  if (!row) throw new HttpError(404, "Handoff note not found.");
  if (row.ack_at) return { id: noteId, already: true };
  await db.query(`UPDATE shift_handoffs SET ack_at = $2, ack_actor_id = $3 WHERE id = $1`, [
    noteId,
    nowIso(),
    actor.id,
  ]);
  await audit(db, actor.id, "handoff.ack", "handoff", noteId, {});
  return { id: noteId, ok: true };
}

function addDays(isoDate: string, days: number) {
  const d = new Date(`${isoDate}T12:00:00+10:00`);
  d.setDate(d.getDate() + days);
  return d.toISOString().slice(0, 10);
}

export async function scheduleUncollectedLadder(db: Db, jobId: string, readyOn?: string) {
  const start = readyOn || brisbaneToday();
  for (const day of [3, 7, 14]) {
    await db.query(
      `INSERT INTO uncollected_ladder(id, job_id, day_offset, due_on, created_at)
       VALUES ($1,$2,$3,$4,$5)
       ON CONFLICT (job_id, day_offset) DO NOTHING`,
      [id(), jobId, day, addDays(start, day), nowIso()],
    );
  }
}

export async function uncollectedLadder(db: Db) {
  const today = brisbaneToday();
  const rows = await many(
    db,
    `SELECT l.*, j.number, j.tray, j.status, j.brand, j.model, j.storage_fee_enabled, j.updated_at,
            c.name AS customer_name, c.phone AS customer_phone
     FROM uncollected_ladder l
     JOIN jobs j ON j.id = l.job_id
     JOIN customers c ON c.id = j.customer_id
     WHERE j.status = 'ready_for_pickup'
     ORDER BY l.due_on, l.day_offset`,
  );
  return {
    day: today,
    steps: rows.map((row) => {
      const readyDay = str(row.updated_at).slice(0, 10);
      const daysWaiting = Math.max(
        0,
        Math.floor((Date.parse(`${today}T12:00:00+10:00`) - Date.parse(`${readyDay}T12:00:00+10:00`)) / 86400000),
      );
      return {
        id: str(row.id),
        jobId: str(row.job_id),
        number: str(row.number),
        dayOffset: num(row.day_offset),
        dueOn: str(row.due_on),
        sentAt: row.sent_at ? str(row.sent_at) : null,
        due: str(row.due_on) <= today && !row.sent_at,
        overdue: str(row.due_on) < today && !row.sent_at,
        storageFeeEnabled: num(row.storage_fee_enabled) === 1,
        daysWaiting,
        tray: row.tray ? str(row.tray) : null,
        customerName: str(row.customer_name),
        customerPhone: str(row.customer_phone ?? ""),
        device: `${str(row.brand)} ${str(row.model)}`.trim(),
      };
    }),
  };
}

export async function runUncollectedStep(db: Db, actor: Actor, stepId: string) {
  const step = await one(db, `SELECT * FROM uncollected_ladder WHERE id = $1`, [stepId]);
  if (!step) throw new HttpError(404, "Ladder step not found.");
  if (step.sent_at) return { id: stepId, already: true };
  const offset = num(step.day_offset);
  const template =
    offset >= 14 ? "uncollected_d14" : offset >= 7 ? "uncollected_d7" : "uncollected_d3";
  const sms = await sendJobSms(db, actor, str(step.job_id), template as never);
  await db.query(`UPDATE uncollected_ladder SET sent_at = $2, sent_by = $3 WHERE id = $1`, [
    stepId,
    nowIso(),
    actor.id,
  ]);
  await db.query(`INSERT INTO job_contacts(id, job_id, kind, note, at, actor_id) VALUES ($1,$2,'sms',$3,$4,$5)`, [
    id(),
    str(step.job_id),
    `Uncollected day ${offset}`,
    nowIso(),
    actor.id,
  ]);
  await audit(db, actor.id, "uncollected.ladder_sms", "job", str(step.job_id), { dayOffset: offset });
  return { id: stepId, sms, dayOffset: offset };
}

export async function setStorageFee(db: Db, actor: Actor, jobId: string, enabled: boolean) {
  const job = await one(db, `SELECT id FROM jobs WHERE id = $1 OR number = $1`, [jobId]);
  if (!job) throw new HttpError(404, "Job not found.");
  await db.query(`UPDATE jobs SET storage_fee_enabled = $2, updated_at = $3 WHERE id = $1`, [
    str(job.id),
    enabled ? 1 : 0,
    nowIso(),
  ]);
  await audit(db, actor.id, "job.storage_fee", "job", str(job.id), { enabled });
  return { ok: true, storageFeeEnabled: enabled };
}

export async function photoCompare(db: Db, jobId: string) {
  const job = await one(db, `SELECT * FROM jobs WHERE id = $1 OR number = $1`, [jobId]);
  if (!job) throw new HttpError(404, "Job not found.");
  const photos = await many(
    db,
    `SELECT id, kind, filename, created_at FROM attachments
     WHERE job_id = $1 AND (kind LIKE 'intake%' OR kind LIKE 'handover%' OR kind IN ('front','back','damage','photo','handover'))
     ORDER BY created_at`,
    [str(job.id)],
  );
  const intake = photos.filter((p) => {
    const k = str(p.kind).toLowerCase();
    return k.startsWith("intake") || ["front", "back", "damage", "photo"].includes(k);
  });
  const handover = photos.filter((p) => str(p.kind).toLowerCase().includes("handover"));
  return {
    jobId: str(job.id),
    number: str(job.number),
    intake: intake.map((p) => ({
      id: str(p.id),
      kind: str(p.kind),
      filename: str(p.filename),
      createdAt: str(p.created_at),
      url: `/api/attachments/${str(p.id)}`,
    })),
    handover: handover.map((p) => ({
      id: str(p.id),
      kind: str(p.kind),
      filename: str(p.filename),
      createdAt: str(p.created_at),
      url: `/api/attachments/${str(p.id)}`,
    })),
  };
}

export async function referralReport(db: Db, actor: Actor, days = 7) {
  if (!permits(actor, "reports.view")) throw new HttpError(403, "You do not have permission to do that.");
  const since = addDays(brisbaneToday(), -Math.max(1, days));
  const rows = await many(
    db,
    `SELECT COALESCE(NULLIF(TRIM(lead_source),''), 'Unspecified') AS source, COUNT(*)::int AS n
     FROM jobs
     WHERE created_at >= $1 AND COALESCE(quote_only,0) = 0
     GROUP BY 1
     ORDER BY n DESC`,
    [`${since}T00:00:00`],
  );
  const total = rows.reduce((sum, r) => sum + num(r.n), 0);
  return {
    from: since,
    to: brisbaneToday(),
    total,
    sources: rows.map((r) => ({
      source: str(r.source),
      count: num(r.n),
      pct: total ? Math.round((num(r.n) / total) * 100) : 0,
    })),
  };
}

export async function convertTradeInToPart(
  db: Db,
  actor: Actor,
  tradeInId: string,
  opts?: { sku?: string; costCents?: number; bin?: string },
) {
  const trade = await one(db, `SELECT * FROM trade_ins WHERE id = $1`, [tradeInId]);
  if (!trade) throw new HttpError(404, "Trade-in not found.");
  if (str(trade.status) === "stocked") throw new HttpError(409, "Already converted to inventory.");
  const sku =
    opts?.sku?.trim() ||
    `TI-${str(trade.model)
      .replace(/[^a-zA-Z0-9]+/g, "")
      .toUpperCase()
      .slice(0, 10)}-${str(trade.id).slice(0, 6).toUpperCase()}`;
  const existing = await one(db, `SELECT id FROM parts WHERE sku = $1 OR barcode = $1`, [sku]);
  if (existing) throw new HttpError(409, "That SKU already exists — pick another.");
  const partId = id();
  const cost = opts?.costCents ?? num(trade.payout_cents);
  const name = `${str(trade.model)} trade-in · ${str(trade.grade)}`.trim();
  await db.query(
    `INSERT INTO parts(id, sku, barcode, name, models, grade, supplier, cost_cents, bin, reorder_point, on_hand, reserved, gst_treatment, active)
     VALUES ($1,$2,$3,$4,$5,$6,'Trade-in',$7,$8,0,1,0,'inclusive',1)`,
    [partId, sku, sku, name, str(trade.model), str(trade.grade), cost, opts?.bin?.trim() ?? "TRADE",],
  );
  await db.query(
    `INSERT INTO stock_movements(id, part_id, at, actor_id, kind, qty, on_hand_after, reserved_after, job_id, note)
     VALUES ($1,$2,$3,$4,'receive',1,1,0,NULL,$5)`,
    [id(), partId, nowIso(), actor.id, `Trade-in ${str(trade.id)}`],
  );
  await db.query(`UPDATE trade_ins SET status = 'stocked', note = $2 WHERE id = $1`, [
    tradeInId,
    `${str(trade.note ?? "")} → part ${sku}`.trim(),
  ]);
  await audit(db, actor.id, "tradein.to_part", "trade_in", tradeInId, { partId, sku });
  return { partId, sku, name, costCents: cost };
}

export async function multiShopDaySheet(db: Db, day?: string) {
  await ensureBenchPackDefaults(db);
  const shops = ((await setting(db, "shop_sites", [])) as ShopSite[]).filter((s) => s.active !== false);
  const target = day || brisbaneToday();
  const open = await many(
    db,
    `SELECT j.id, j.number, j.status, j.brand, j.model, j.tray, j.shop_id, j.promised_on,
            c.name AS customer_name
     FROM jobs j JOIN customers c ON c.id = j.customer_id
     WHERE COALESCE(j.quote_only,0) = 0
       AND j.status NOT IN ('collected','cancelled')
     ORDER BY j.updated_at DESC
     LIMIT 200`,
  );
  const ready = open.filter((r) => str(r.status) === "ready_for_pickup");
  const due = open.filter((r) => r.promised_on && str(r.promised_on) <= target && str(r.status) !== "ready_for_pickup");
  const byShop = shops.map((shop) => {
    const shopJobs = open.filter((r) => !r.shop_id || str(r.shop_id) === shop.id || shops.length === 1);
    return {
      id: shop.id,
      name: shop.name,
      code: shop.code,
      openCount: shopJobs.filter((r) => str(r.status) !== "ready_for_pickup").length,
      readyCount: shopJobs.filter((r) => str(r.status) === "ready_for_pickup").length,
      dueCount: shopJobs.filter((r) => r.promised_on && str(r.promised_on) <= target && str(r.status) !== "ready_for_pickup")
        .length,
      ready: shopJobs
        .filter((r) => str(r.status) === "ready_for_pickup")
        .slice(0, 12)
        .map((r) => ({
          id: str(r.id),
          number: str(r.number),
          customerName: str(r.customer_name),
          device: `${str(r.brand)} ${str(r.model)}`.trim(),
          tray: r.tray ? str(r.tray) : null,
        })),
    };
  });
  return {
    day: target,
    shops: byShop,
    totals: {
      open: open.filter((r) => str(r.status) !== "ready_for_pickup").length,
      ready: ready.length,
      due: due.length,
    },
  };
}
