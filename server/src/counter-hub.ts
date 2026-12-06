/**
 * Counter Hub — home dashboard, proper quotes, checklists, inventory helpers.
 */
import { formatAud, can } from "@workshop/domain";
import type { Db } from "./db.js";
import { createJob } from "./commands.js";
import { dayAgenda } from "./experience.js";
import { redactInventoryCosts } from "./inventory-costs.js";
import { pricePart, type PartRow } from "./readmodel.js";
import { permits, DEFAULT_SHOP,
  HttpError,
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

const DEFAULT_CHECKLIST_TEMPLATES: Record<string, { phase: string; label: string }[]> = {
  screen: [
    { phase: "post", label: "Display: no lines / dead pixels" },
    { phase: "post", label: "Touch: full area responds" },
    { phase: "post", label: "True Tone / brightness OK" },
    { phase: "post", label: "Face ID / proximity (if fitted)" },
  ],
  battery: [
    { phase: "post", label: "Charges when plugged in" },
    { phase: "post", label: "Battery health reading OK" },
    { phase: "post", label: "No unexpected shutdowns" },
  ],
  liquid: [
    { phase: "post", label: "Boots normally" },
    { phase: "post", label: "Mic / speaker clear" },
    { phase: "post", label: "Cameras work" },
    { phase: "post", label: "No corrosion left on board" },
  ],
  general: [
    { phase: "post", label: "Powers on" },
    { phase: "post", label: "Reported fault fixed" },
    { phase: "post", label: "Buttons / ports work" },
    { phase: "post", label: "Cosmetic check before ready" },
  ],
};

const PHOTO_PROMPTS = ["Front", "Back", "Damage close-up", "IMEI / serial label"];

export async function homeDashboard(db: Db, day?: string) {
  const focus = (day || brisbaneToday()).slice(0, 10);
  const agenda = await dayAgenda(db, focus);
  const openJobs = await many(
    db,
    `SELECT j.id, j.number, j.status, j.brand, j.model, j.fault, j.promised_on, j.tray, j.priority, j.quote_only,
            c.name AS customer_name
     FROM jobs j JOIN customers c ON c.id = j.customer_id
     WHERE j.status NOT IN ('collected','cancelled')
       AND COALESCE(j.quote_only, 0) = 0
       AND j.status IN ('checked_in','diagnosing','awaiting_approval','awaiting_parts','in_repair','testing')
     ORDER BY CASE j.priority WHEN 'same_day' THEN 0 WHEN 'urgent' THEN 1 ELSE 2 END, j.updated_at DESC
     LIMIT 40`,
  );
  const ready = await many(
    db,
    `SELECT j.id, j.number, j.brand, j.model, j.tray, c.name AS customer_name, c.phone AS customer_phone
     FROM jobs j JOIN customers c ON c.id = j.customer_id
     WHERE j.status = 'ready_for_pickup'
     ORDER BY j.updated_at
     LIMIT 30`,
  );
  const quotesWaiting = await many(
    db,
    `SELECT j.id, j.number, c.name AS customer_name, q.total_cents, q.expires_on
     FROM jobs j
     JOIN customers c ON c.id = j.customer_id
     JOIN quotes q ON q.job_id = j.id AND q.status = 'issued'
     WHERE j.status IN ('awaiting_approval','diagnosing') OR COALESCE(j.quote_only,0) = 1
     ORDER BY q.issued_at DESC NULLS LAST
     LIMIT 20`,
  );
  const overdue = await many(
    db,
    `SELECT j.id, j.number, j.promised_on, c.name AS customer_name, j.brand, j.model
     FROM jobs j JOIN customers c ON c.id = j.customer_id
     WHERE j.promised_on IS NOT NULL AND j.promised_on < $1
       AND j.status NOT IN ('collected','cancelled','ready_for_pickup')
       AND COALESCE(j.quote_only,0) = 0
     ORDER BY j.promised_on
     LIMIT 20`,
    [focus],
  );
  const lowStock = await many(
    db,
    `SELECT id, sku, name, on_hand, reserved, reorder_point, bin
     FROM parts
     WHERE active = 1 AND (on_hand - reserved) <= reorder_point
     ORDER BY (on_hand - reserved), name
     LIMIT 20`,
  );
  const expiredQuotes = await many(
    db,
    `SELECT j.id, j.number, c.name AS customer_name, q.expires_on
     FROM quotes q
     JOIN jobs j ON j.id = q.job_id
     JOIN customers c ON c.id = j.customer_id
     WHERE q.status = 'issued' AND q.expires_on IS NOT NULL AND q.expires_on < $1
     LIMIT 15`,
    [focus],
  );
  const partsEtaDue = await many(
    db,
    `SELECT j.id, j.number, j.parts_eta, j.parts_eta_note, c.name AS customer_name
     FROM jobs j JOIN customers c ON c.id = j.customer_id
     WHERE j.status = 'awaiting_parts' AND j.parts_eta IS NOT NULL AND j.parts_eta <> ''
     ORDER BY j.updated_at DESC
     LIMIT 15`,
  );

  const reminders: { kind: string; title: string; detail: string; href: string }[] = [];
  for (const row of overdue) {
    reminders.push({
      kind: "overdue",
      title: `Overdue · ${str(row.number)}`,
      detail: `${str(row.customer_name)} · ${str(row.brand)} ${str(row.model)} · promised ${str(row.promised_on)}`,
      href: `job:${str(row.id)}`,
    });
  }
  for (const row of ready) {
    reminders.push({
      kind: "ready",
      title: `Ready for pickup · ${str(row.number)}`,
      detail: `${str(row.customer_name)}${row.tray ? ` · tray ${str(row.tray)}` : ""}`,
      href: `job:${str(row.id)}`,
    });
  }
  for (const row of quotesWaiting) {
    reminders.push({
      kind: "quote",
      title: `Quote waiting · ${str(row.number)}`,
      detail: `${str(row.customer_name)} · ${formatAud(num(row.total_cents))}${row.expires_on ? ` · expires ${str(row.expires_on)}` : ""}`,
      href: `job:${str(row.id)}`,
    });
  }
  for (const row of expiredQuotes) {
    reminders.push({
      kind: "quote_expired",
      title: `Quote expired · ${str(row.number)}`,
      detail: `${str(row.customer_name)} · reissue before approve`,
      href: `job:${str(row.id)}`,
    });
  }
  for (const row of lowStock) {
    reminders.push({
      kind: "stock",
      title: `Low stock · ${str(row.name)}`,
      detail: `SKU ${str(row.sku)} · avail ${num(row.on_hand) - num(row.reserved)} (reorder ${num(row.reorder_point)})`,
      href: `part:${str(row.id)}`,
    });
  }
  for (const row of partsEtaDue) {
    reminders.push({
      kind: "parts_eta",
      title: `Parts ETA · ${str(row.number)}`,
      detail: `${str(row.customer_name)} · ${str(row.parts_eta)}${row.parts_eta_note ? ` · ${str(row.parts_eta_note)}` : ""}`,
      href: `job:${str(row.id)}`,
    });
  }

  return {
    day: focus,
    appointments: agenda.appointments,
    dueJobs: agenda.jobs,
    openJobs: openJobs.map((row) => ({
      id: str(row.id),
      number: str(row.number),
      status: str(row.status),
      customerName: str(row.customer_name),
      device: `${str(row.brand)} ${str(row.model)}`.trim(),
      fault: str(row.fault),
      tray: row.tray ? str(row.tray) : null,
      priority: str(row.priority || "normal"),
      promisedOn: row.promised_on ? str(row.promised_on) : null,
    })),
    readyJobs: ready.map((row) => ({
      id: str(row.id),
      number: str(row.number),
      customerName: str(row.customer_name),
      customerPhone: str(row.customer_phone ?? ""),
      device: `${str(row.brand)} ${str(row.model)}`.trim(),
      tray: row.tray ? str(row.tray) : null,
    })),
    reminders,
    counts: {
      open: openJobs.length,
      ready: ready.length,
      appointments: agenda.appointments.length,
      lowStock: lowStock.length,
      overdue: overdue.length,
      quotesWaiting: quotesWaiting.length,
    },
  };
}

/** Week strip for the home visual calendar (Brisbane dates). */
export async function homeWeekCalendar(db: Db, startDay?: string) {
  const start = (startDay || brisbaneToday()).slice(0, 10);
  const startDate = new Date(`${start}T12:00:00+10:00`);
  const days = [];
  for (let i = 0; i < 7; i++) {
    const d = new Date(startDate.getTime() + i * 86400000);
    const iso = d.toISOString().slice(0, 10);
    const agenda = await dayAgenda(db, iso);
    const weekday = d.toLocaleDateString("en-AU", { weekday: "short", timeZone: "Australia/Brisbane" });
    const dayNum = d.toLocaleDateString("en-AU", { day: "numeric", timeZone: "Australia/Brisbane" });
    days.push({
      day: iso,
      weekday,
      dayNum,
      isToday: iso === brisbaneToday(),
      appointmentCount: agenda.appointments.length,
      dueCount: agenda.jobs.length,
      appointments: agenda.appointments,
      dueJobs: agenda.jobs,
    });
  }
  return { start, days };
}

/** Create a proper floor quote ticket (not a soft/off-floor quote). */
export async function createSoftQuote(
  db: Db,
  actor: Actor,
  input: {
    customerId?: string;
    customer?: { name: string; phone?: string; email?: string };
    deviceType: string;
    brand: string;
    model: string;
    imei?: string;
    serialNumber?: string;
    fault: string;
    damage?: string;
    accessories?: string;
    expiresInDays?: number;
  },
) {
  const created = await createJob(db, actor, {
    customerId: input.customerId,
    customer: input.customer,
    deviceType: input.deviceType,
    brand: input.brand,
    model: input.model,
    imei: input.imei,
    serialNumber: input.serialNumber,
    fault: input.fault,
    damage: input.damage,
    accessories: input.accessories,
    intakeMode: "assessment",
  });
  // Proper quote: stays on the floor as diagnosing with a draft quote (no soft quote_only flag).
  await db.query(`UPDATE jobs SET quote_only = 0, status = 'diagnosing', next_action = $2, updated_at = $3 WHERE id = $1`, [
    created.id,
    "Build the quote: search or scan parts, add labour, then Issue and Approve.",
    nowIso(),
  ]);
  const expiresOn =
    input.expiresInDays && input.expiresInDays > 0
      ? new Date(Date.now() + input.expiresInDays * 86400000).toISOString().slice(0, 10)
      : null;
  const quoteId = id();
  await db.query(
    `INSERT INTO quotes(id, job_id, version, status, total_cents, gst_cents, created_at, expires_on)
     VALUES ($1,$2,1,'draft',0,0,$3,$4)`,
    [quoteId, created.id, nowIso(), expiresOn],
  );
  await audit(db, actor.id, "quote.create", "job", created.id, { quoteId, expiresOn });
  return { ...created, status: "diagnosing" as const, quoteOnly: false, quoteId, expiresOn };
}

export async function convertQuoteToTicket(
  db: Db,
  actor: Actor,
  jobId: string,
  opts?: { depositCents?: number; depositMethod?: string },
) {
  const job = await one(db, `SELECT * FROM jobs WHERE id = $1 OR number = $1`, [jobId]);
  if (!job) throw new HttpError(404, "Job not found.");
  if (!num(job.quote_only)) throw new HttpError(409, "This is already a floor ticket.");
  const quote = await one(db, `SELECT * FROM quotes WHERE job_id = $1 ORDER BY version DESC LIMIT 1`, [str(job.id)]);
  const at = nowIso();
  const approved = quote && str(quote.status) === "approved";
  const nextStatus = approved
    ? str(job.status) === "awaiting_parts"
      ? "awaiting_parts"
      : "in_repair"
    : "checked_in";
  await db.query(
    `UPDATE jobs SET quote_only = 0, status = $2, intake_mode = $3, next_action = $4, updated_at = $5 WHERE id = $1`,
    [
      str(job.id),
      nextStatus,
      approved ? "repair" : "assessment",
      approved
        ? "Quote approved — repair on the floor."
        : "Soft quote converted to ticket. Continue diagnosis / quote on the floor.",
      at,
    ],
  );
  await db.query(`INSERT INTO job_events(id, job_id, at, actor_id, from_status, to_status, note) VALUES ($1,$2,$3,$4,$5,$6,$7)`, [
    id(),
    str(job.id),
    at,
    actor.id,
    str(job.status),
    nextStatus,
    "Converted soft quote to floor ticket",
  ]);
  let deposit = null;
  if (opts?.depositCents && opts.depositCents > 0) {
    const { takeDeposit } = await import("./experience.js");
    deposit = await takeDeposit(db, actor, str(job.id), opts.depositCents, opts.depositMethod ?? "cash");
  }
  await audit(db, actor.id, "quote.convert_ticket", "job", str(job.id), { nextStatus, depositCents: opts?.depositCents ?? 0 });
  return { id: str(job.id), number: str(job.number), status: nextStatus, quoteOnly: false, deposit };
}

export async function listChecklistTemplates(db: Db) {
  const stored = await setting(db, "checklist_templates", DEFAULT_CHECKLIST_TEMPLATES);
  return { templates: stored && typeof stored === "object" ? stored : DEFAULT_CHECKLIST_TEMPLATES };
}

export async function saveChecklistTemplates(db: Db, actor: Actor, templates: Record<string, { phase: string; label: string }[]>) {
  assertCan(actor, "pricing.manage");
  await putSetting(db, "checklist_templates", templates);
  await audit(db, actor.id, "checklist_templates.update", "settings", "checklist_templates", { keys: Object.keys(templates) });
  return { templates };
}

export async function seedJobChecklist(db: Db, actor: Actor, jobId: string, templateKey: string) {
  const job = await one(db, `SELECT * FROM jobs WHERE id = $1 OR number = $1`, [jobId]);
  if (!job) throw new HttpError(404, "Job not found.");
  const { templates } = await listChecklistTemplates(db);
  const items = (templates as Record<string, { phase: string; label: string }[]>)[templateKey] ?? DEFAULT_CHECKLIST_TEMPLATES.general;
  const existing = await many(db, `SELECT label FROM checklist_items WHERE job_id = $1`, [str(job.id)]);
  const have = new Set(existing.map((row) => str(row.label).toLowerCase()));
  let added = 0;
  for (const item of items) {
    if (have.has(item.label.toLowerCase())) continue;
    await db.query(`INSERT INTO checklist_items(id, job_id, phase, label) VALUES ($1,$2,$3,$4)`, [
      id(),
      str(job.id),
      item.phase || "post",
      item.label,
    ]);
    added += 1;
  }
  await audit(db, actor.id, "checklist.seed", "job", str(job.id), { templateKey, added });
  return { added, templateKey };
}

export async function addChecklistItem(db: Db, actor: Actor, jobId: string, label: string, phase = "post") {
  const job = await one(db, `SELECT id FROM jobs WHERE id = $1 OR number = $1`, [jobId]);
  if (!job) throw new HttpError(404, "Job not found.");
  const itemId = id();
  await db.query(`INSERT INTO checklist_items(id, job_id, phase, label) VALUES ($1,$2,$3,$4)`, [
    itemId,
    str(job.id),
    phase,
    label.trim(),
  ]);
  await audit(db, actor.id, "checklist.add", "job", str(job.id), { itemId, label });
  return { id: itemId };
}

export function photoPrompts() {
  return { prompts: PHOTO_PROMPTS };
}

export async function inventoryBrowse(
  db: Db,
  actor: Actor,
  opts?: { q?: string; model?: string; lowOnly?: boolean; limit?: number; offset?: number },
) {
  const q = (opts?.q ?? "").trim();
  const model = (opts?.model ?? "").trim();
  const params: unknown[] = [];
  let where = "WHERE p.active = 1";
  if (q) {
    params.push(`%${q}%`);
    where += ` AND (p.sku ILIKE $${params.length} OR p.name ILIKE $${params.length} OR p.barcode ILIKE $${params.length} OR p.models ILIKE $${params.length} OR p.supplier ILIKE $${params.length} OR p.bin ILIKE $${params.length} OR sl.code ILIKE $${params.length})`;
  }
  if (model) {
    params.push(`%${model}%`);
    where += ` AND p.models ILIKE $${params.length}`;
  }
  if (opts?.lowOnly) where += ` AND (p.on_hand - p.reserved) <= p.reorder_point`;
  const limit = opts?.limit ?? 300;
  const offset = opts?.offset ?? 0;
  params.push(limit, offset);
  const rows = await many(
    db,
    `SELECT p.*, sl.code AS location_code
     FROM parts p
     LEFT JOIN storage_locations sl ON sl.id = p.location_id
     ${where}
     ORDER BY p.name LIMIT $${params.length - 1} OFFSET $${params.length}`,
    params,
  );
  const parts = [];
  for (const row of rows) {
    const priced = await pricePart(db, row as PartRow);
    parts.push(
      redactInventoryCosts(actor, {
        id: str(row.id),
        sku: str(row.sku),
        barcode: str(row.barcode ?? ""),
        name: str(row.name),
        models: str(row.models ?? ""),
        grade: str(row.grade ?? ""),
        supplier: str(row.supplier ?? ""),
        bin: str(row.bin ?? ""),
        locationId: row.location_id == null ? null : str(row.location_id),
        locationCode: row.location_code == null ? null : str(row.location_code),
        costCents: num(row.cost_cents),
        sellCents: priced.sellCents,
        priceSource: priced.source,
        partMarkupBps: row.part_markup_bps == null ? null : num(row.part_markup_bps),
        manualSellCents: row.manual_sell_cents == null ? null : num(row.manual_sell_cents),
        onHand: num(row.on_hand),
        reserved: num(row.reserved),
        available: num(row.on_hand) - num(row.reserved),
        reorderPoint: num(row.reorder_point),
        low: num(row.on_hand) - num(row.reserved) <= num(row.reorder_point),
      }),
    );
  }
  return { parts, limit, offset };
}

export async function listSuppliers(db: Db) {
  const fromParts = await many(
    db,
    `SELECT DISTINCT supplier AS name FROM parts WHERE supplier IS NOT NULL AND trim(supplier) <> '' ORDER BY supplier`,
  );
  const stored = (await setting(db, "suppliers", [])) as { name: string; phone?: string; email?: string; notes?: string }[];
  const byName = new Map<string, { name: string; phone?: string; email?: string; notes?: string }>();
  for (const row of stored) if (row?.name) byName.set(row.name.toLowerCase(), row);
  for (const row of fromParts) {
    const name = str(row.name);
    if (!byName.has(name.toLowerCase())) byName.set(name.toLowerCase(), { name });
  }
  return { suppliers: [...byName.values()].sort((a, b) => a.name.localeCompare(b.name)) };
}

export async function saveSupplier(
  db: Db,
  actor: Actor,
  input: { name: string; phone?: string; email?: string; notes?: string },
) {
  if (!permits(actor, "stock.adjust")) throw new HttpError(403, "You do not have permission to do that.");
  const name = input.name.trim();
  if (!name) throw new HttpError(400, "Supplier name is required.");
  const stored = ((await setting(db, "suppliers", [])) as { name: string; phone?: string; email?: string; notes?: string }[]).filter(
    (row) => row.name.toLowerCase() !== name.toLowerCase(),
  );
  stored.push({ name, phone: input.phone ?? "", email: input.email ?? "", notes: input.notes ?? "" });
  await putSetting(db, "suppliers", stored);
  await audit(db, actor.id, "supplier.save", "settings", "suppliers", { name });
  return { suppliers: stored.sort((a, b) => a.name.localeCompare(b.name)) };
}

export async function deadStockReport(db: Db, actor: Actor, days = 90) {
  if (!permits(actor, "reports.view")) throw new HttpError(403, "You do not have permission to do that.");
  const since = new Date(Date.now() - days * 86400000).toISOString();
  const rows = await many(
    db,
    `SELECT p.id, p.sku, p.name, p.on_hand, p.reserved, p.bin, p.cost_cents,
            (SELECT MAX(at) FROM stock_movements m WHERE m.part_id = p.id) AS last_move
     FROM parts p
     WHERE p.active = 1 AND p.on_hand > 0
       AND NOT EXISTS (
         SELECT 1 FROM stock_movements m
         WHERE m.part_id = p.id AND m.at >= $1 AND m.kind IN ('sale','fit','adjust')
       )
     ORDER BY p.on_hand DESC, p.name
     LIMIT 100`,
    [since],
  );
  return {
    days,
    parts: rows.map((row) =>
      redactInventoryCosts(actor, {
        id: str(row.id),
        sku: str(row.sku),
        name: str(row.name),
        onHand: num(row.on_hand),
        available: num(row.on_hand) - num(row.reserved),
        bin: str(row.bin ?? ""),
        costCents: num(row.cost_cents),
        lastMove: row.last_move ? str(row.last_move) : null,
        tiedUpCents: num(row.cost_cents) * num(row.on_hand),
      }),
    ),
  };
}

export async function startStocktake(db: Db, actor: Actor) {
  if (!permits(actor, "stock.adjust")) throw new HttpError(403, "You do not have permission to do that.");
  const sessionId = id();
  const at = nowIso();
  const parts = await many(db, `SELECT id, sku, name, bin, on_hand FROM parts WHERE active = 1 ORDER BY bin, name`);
  const session = {
    id: sessionId,
    startedAt: at,
    startedBy: actor.id,
    counts: {} as Record<string, number | null>,
    parts: parts.map((row) => ({
      id: str(row.id),
      sku: str(row.sku),
      name: str(row.name),
      bin: str(row.bin ?? ""),
      systemQty: num(row.on_hand),
      countedQty: null as number | null,
    })),
  };
  await putSetting(db, `stocktake:${sessionId}`, session);
  await putSetting(db, "stocktake:active", sessionId);
  await audit(db, actor.id, "stocktake.start", "stocktake", sessionId, { parts: parts.length });
  return session;
}

export async function getActiveStocktake(db: Db) {
  const activeId = await setting(db, "stocktake:active", "");
  if (!activeId) return { session: null };
  const session = await setting(db, `stocktake:${activeId}`, null);
  return { session };
}

export async function recordStocktakeCount(db: Db, actor: Actor, sessionId: string, partId: string, countedQty: number) {
  if (!permits(actor, "stock.adjust")) throw new HttpError(403, "You do not have permission to do that.");
  const session = (await setting(db, `stocktake:${sessionId}`, null)) as {
    id: string;
    parts: { id: string; systemQty: number; countedQty: number | null }[];
    counts: Record<string, number | null>;
  } | null;
  if (!session) throw new HttpError(404, "Stocktake session not found.");
  session.counts[partId] = countedQty;
  const part = session.parts.find((row) => row.id === partId);
  if (part) part.countedQty = countedQty;
  await putSetting(db, `stocktake:${sessionId}`, session);
  return { ok: true, partId, countedQty, variance: part ? countedQty - part.systemQty : null };
}

export async function applyStocktake(db: Db, actor: Actor, sessionId: string) {
  if (!permits(actor, "stock.adjust")) throw new HttpError(403, "You do not have permission to do that.");
  const session = (await setting(db, `stocktake:${sessionId}`, null)) as {
    id: string;
    parts: { id: string; systemQty: number; countedQty: number | null }[];
  } | null;
  if (!session) throw new HttpError(404, "Stocktake session not found.");
  const { adjustStock } = await import("./commands.js");
  const applied: { partId: string; from: number; to: number }[] = [];
  for (const part of session.parts) {
    if (part.countedQty == null) continue;
    if (part.countedQty === part.systemQty) continue;
    await adjustStock(db, actor, part.id, "count", part.countedQty, `Stocktake ${sessionId}`);
    applied.push({ partId: part.id, from: part.systemQty, to: part.countedQty });
  }
  await putSetting(db, "stocktake:active", "");
  await audit(db, actor.id, "stocktake.apply", "stocktake", sessionId, { applied: applied.length });
  return { applied };
}

export async function shopPublicBase(db: Db, requestHost?: string) {
  const shop = await setting(db, "shop", DEFAULT_SHOP);
  const configured = str((shop as { publicBaseUrl?: string }).publicBaseUrl ?? "");
  if (configured) return configured.replace(/\/$/, "");
  if (requestHost) return `http://${requestHost.replace(/\/$/, "")}`;
  return "http://127.0.0.1:4781";
}
