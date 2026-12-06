import { formatAud, can } from "@workshop/domain";
import type { Db } from "./db.js";
import { waitTimeLabel } from "./board-pairing.js";
import { createJob } from "./commands.js";
import { jobBundle, jobMoney } from "./readmodel.js";
import { pushNotification } from "./shop-features.js";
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

const DEFAULT_FAULT_CHIPS = [
  "Screen",
  "Battery",
  "Charge port",
  "Camera",
  "Speaker",
  "Liquid",
  "No power",
  "Software",
  "Back glass",
  "Buttons",
  "Mic",
  "Overheating",
];

export async function getFaultChips(db: Db) {
  const chips = await setting(db, "fault_chips", DEFAULT_FAULT_CHIPS);
  return { chips: Array.isArray(chips) && chips.length ? chips : DEFAULT_FAULT_CHIPS };
}

export async function saveFaultChips(db: Db, actor: Actor, chips: string[]) {
  assertCan(actor, "pricing.manage");
  const cleaned = [...new Set(chips.map((c) => c.trim()).filter(Boolean))].slice(0, 40);
  if (cleaned.length < 3) throw new HttpError(400, "Keep at least three fault chips.");
  await putSetting(db, "fault_chips", cleaned);
  await audit(db, actor.id, "fault_chips.update", "settings", "fault_chips", { count: cleaned.length });
  return { chips: cleaned };
}

export async function listAppointments(db: Db, day?: string) {
  const focus = (day || brisbaneToday()).slice(0, 10);
  const rows = await many(
    db,
    `SELECT * FROM appointments
     WHERE status = 'booked' AND substr(starts_at,1,10) = $1
     ORDER BY starts_at`,
    [focus],
  );
  return {
    day: focus,
    appointments: rows.map((row) => ({
      id: str(row.id),
      customerName: str(row.customer_name),
      customerPhone: str(row.customer_phone),
      device: `${str(row.brand)} ${str(row.model)}`.trim(),
      fault: str(row.fault),
      startsAt: str(row.starts_at),
      durationMinutes: num(row.duration_minutes),
      status: str(row.status),
    })),
  };
}

export async function dayAgenda(db: Db, day?: string) {
  const focus = (day || brisbaneToday()).slice(0, 10);
  const appointments = await listAppointments(db, focus);
  const due = await many(
    db,
    `SELECT j.id, j.number, j.status, j.brand, j.model, j.promised_on, j.parts_eta, j.estimate_minutes, j.tray,
            c.name AS customer_name
     FROM jobs j JOIN customers c ON c.id = j.customer_id
     WHERE j.status NOT IN ('collected','cancelled')
       AND (j.promised_on = $1 OR j.status = 'ready_for_pickup')
     ORDER BY
       CASE j.status WHEN 'ready_for_pickup' THEN 0 ELSE 1 END,
       j.promised_on, j.updated_at`,
    [focus],
  );
  return {
    day: focus,
    appointments: appointments.appointments,
    jobs: due.map((row) => ({
      id: str(row.id),
      number: str(row.number),
      status: str(row.status),
      customerName: str(row.customer_name),
      device: `${str(row.brand)} ${str(row.model)}`.trim(),
      tray: row.tray ? str(row.tray) : null,
      waitLabel: waitTimeLabel({
        status: str(row.status),
        promisedOn: row.promised_on ? str(row.promised_on) : null,
        partsEta: row.parts_eta ? str(row.parts_eta) : null,
        estimateMinutes: row.estimate_minutes == null ? null : num(row.estimate_minutes),
      }),
    })),
  };
}

export async function techWorkload(db: Db) {
  const techs = await many(
    db,
    `SELECT id, name FROM users WHERE active = 1 AND role IN ('technician','admin','owner') ORDER BY name`,
  );
  const open = await many(
    db,
    `SELECT j.id, j.number, j.status, j.brand, j.model, j.assignee_id, j.promised_on, j.parts_eta, j.estimate_minutes, j.tray, j.updated_at,
            c.name AS customer_name
     FROM jobs j JOIN customers c ON c.id = j.customer_id
     WHERE j.status IN ('diagnosing','awaiting_approval','awaiting_parts','in_repair','testing')
     ORDER BY j.updated_at`,
  );
  const byTech = techs.map((tech) => {
    const jobs = open
      .filter((job) => str(job.assignee_id) === str(tech.id))
      .map((job) => ({
        id: str(job.id),
        number: str(job.number),
        status: str(job.status),
        device: `${str(job.brand)} ${str(job.model)}`.trim(),
        customerName: str(job.customer_name),
        tray: job.tray ? str(job.tray) : null,
        waitLabel: waitTimeLabel({
          status: str(job.status),
          promisedOn: job.promised_on ? str(job.promised_on) : null,
          partsEta: job.parts_eta ? str(job.parts_eta) : null,
          estimateMinutes: job.estimate_minutes == null ? null : num(job.estimate_minutes),
        }),
      }));
    return { id: str(tech.id), name: str(tech.name), jobs, count: jobs.length };
  });
  const unassigned = open
    .filter((job) => !job.assignee_id)
    .map((job) => ({
      id: str(job.id),
      number: str(job.number),
      status: str(job.status),
      device: `${str(job.brand)} ${str(job.model)}`.trim(),
      customerName: str(job.customer_name),
      tray: job.tray ? str(job.tray) : null,
      waitLabel: waitTimeLabel({
        status: str(job.status),
        promisedOn: job.promised_on ? str(job.promised_on) : null,
        partsEta: job.parts_eta ? str(job.parts_eta) : null,
        estimateMinutes: job.estimate_minutes == null ? null : num(job.estimate_minutes),
      }),
    }));
  return { techs: byTech, unassigned, updatedAt: nowIso() };
}

export async function assignJob(db: Db, actor: Actor, jobId: string, assigneeId: string | null) {
  const job = await one(db, `SELECT id, number FROM jobs WHERE id = $1 OR number = $1`, [jobId]);
  if (!job) throw new HttpError(404, "Job not found.");
  if (assigneeId) {
    const user = await one(db, `SELECT id, name FROM users WHERE id = $1 AND active = 1`, [assigneeId]);
    if (!user) throw new HttpError(404, "Staff member not found.");
  }
  await db.query(`UPDATE jobs SET assignee_id = $2, updated_at = $3 WHERE id = $1`, [str(job.id), assigneeId, nowIso()]);
  await audit(db, actor.id, "job.assign", "job", str(job.id), { assigneeId });
  return { id: str(job.id), assigneeId };
}

export async function takeDeposit(
  db: Db,
  actor: Actor,
  jobId: string,
  amountCents: number,
  method: string,
  key: string | undefined,
) {
  assertCan(actor, "payments.take");
  const { assertNotTrainingBlocked } = await import("./training-mode.js");
  await assertNotTrainingBlocked(db, "payment");
  if (amountCents < 100) throw new HttpError(400, "Deposit must be at least A$1.00.");
  const job = await one(db, `SELECT * FROM jobs WHERE id = $1 OR number = $1`, [jobId]);
  if (!job) throw new HttpError(404, "Job not found.");
  const finance = await jobMoney(db, job);
  const quote = [...finance.quotes].reverse().find((q) => ["issued", "approved", "draft"].includes(str(q.status)));
  const quoteTotal = quote ? num(quote.total_cents) : 0;
  const paidRows = finance.payments.filter((row) => ["deposit", "repair"].includes(str(row.kind)) && str(row.status) === "confirmed");
  const already = paidRows.reduce((sum, row) => sum + num(row.amount_cents), 0) + finance.money.diagnosticNetPaidCents;
  const cap = Math.max(quoteTotal || amountCents, amountCents);
  if (already + amountCents > cap + 5000) {
    throw new HttpError(400, "That deposit is more than the quote allows.");
  }
  const paymentId = id();
  const idem = key || `deposit-${str(job.id)}-${paymentId}`;
  await db.query(
    `INSERT INTO payments(id, job_id, invoice_id, customer_id, kind, amount_cents, method, status, idempotency_key, reconciliation, created_at, confirmed_at)
     VALUES ($1,$2,$3,$4,'deposit',$5,$6,'confirmed',$7,'not_required',$8,$8)`,
    [
      paymentId,
      str(job.id),
      finance.invoice ? str(finance.invoice.id) : null,
      str(job.customer_id),
      amountCents,
      method || "cash",
      idem,
      nowIso(),
    ],
  );
  await audit(db, actor.id, "payment.deposit", "payment", paymentId, { amountCents, method });
  await pushNotification(db, {
    kind: "deposit",
    title: `Deposit · ${str(job.number)}`,
    body: `${formatAud(amountCents)} taken (${method || "cash"}).`,
    href: `job:${str(job.id)}`,
    dedupeKey: `deposit:${paymentId}`,
  });
  return { paymentId, amountCents, method: method || "cash" };
}

/** Normalise AU-ish phones for duplicate matching (digits only; drop leading 61 → 0). */
export function normalizeCustomerPhone(raw: string): string {
  let digits = String(raw || "").replace(/\D+/g, "");
  if (digits.startsWith("61") && digits.length >= 11) digits = `0${digits.slice(2)}`;
  if (digits.startsWith("0") && digits.length === 10) return digits;
  return digits;
}

export function normalizeCustomerEmail(raw: string): string {
  return String(raw || "").trim().toLowerCase();
}

/**
 * Suggest possible duplicate customers using normalised phone / email.
 * Does not auto-merge — staff must confirm keep/merge ids.
 */
export async function findDuplicateCustomers(db: Db, actor: Actor, customerId?: string) {
  assertCan(actor, "jobs.edit");
  const rows = await many(db, `SELECT id, name, phone, email, created_at FROM customers ORDER BY name LIMIT 2000`);
  const byPhone = new Map<string, typeof rows>();
  const byEmail = new Map<string, typeof rows>();
  for (const row of rows) {
    const phone = normalizeCustomerPhone(str(row.phone));
    const email = normalizeCustomerEmail(str(row.email));
    if (phone.length >= 8) {
      const list = byPhone.get(phone) ?? [];
      list.push(row);
      byPhone.set(phone, list);
    }
    if (email.includes("@")) {
      const list = byEmail.get(email) ?? [];
      list.push(row);
      byEmail.set(email, list);
    }
  }

  const groups: {
    key: string;
    reason: "phone" | "email";
    customers: { id: string; name: string; phone: string; email: string; createdAt: string }[];
  }[] = [];

  const pushGroup = (key: string, reason: "phone" | "email", list: typeof rows) => {
    if (list.length < 2) return;
    if (customerId && !list.some((r) => str(r.id) === customerId)) return;
    groups.push({
      key: `${reason}:${key}`,
      reason,
      customers: list.map((r) => ({
        id: str(r.id),
        name: str(r.name),
        phone: str(r.phone),
        email: str(r.email),
        createdAt: str(r.created_at),
      })),
    });
  };

  for (const [key, list] of byPhone) pushGroup(key, "phone", list);
  for (const [key, list] of byEmail) pushGroup(key, "email", list);

  return { groups, count: groups.length };
}

export async function mergeCustomers(db: Db, actor: Actor, keepId: string, mergeId: string) {
  assertCan(actor, "users.manage");
  if (keepId === mergeId) throw new HttpError(400, "Pick two different customers.");
  const keep = await one(db, `SELECT * FROM customers WHERE id = $1`, [keepId]);
  const merge = await one(db, `SELECT * FROM customers WHERE id = $1`, [mergeId]);
  if (!keep || !merge) throw new HttpError(404, "Customer not found.");

  // Soft safeguard: require at least one matching normalised contact field, or identical names.
  const keepPhone = normalizeCustomerPhone(str(keep.phone));
  const mergePhone = normalizeCustomerPhone(str(merge.phone));
  const keepEmail = normalizeCustomerEmail(str(keep.email));
  const mergeEmail = normalizeCustomerEmail(str(merge.email));
  const phoneMatch = keepPhone && mergePhone && keepPhone === mergePhone;
  const emailMatch = keepEmail.includes("@") && keepEmail === mergeEmail;
  const nameMatch =
    str(keep.name).trim().toLowerCase() === str(merge.name).trim().toLowerCase() &&
    str(keep.name).trim().length >= 3;
  if (!phoneMatch && !emailMatch && !nameMatch) {
    throw new HttpError(
      409,
      "Those customers do not share a matching phone, email, or name. Confirm they are the same person before merging.",
    );
  }

  await db.tx(async (tx) => {
    await tx.query(`UPDATE jobs SET customer_id = $2 WHERE customer_id = $1`, [mergeId, keepId]);
    await tx.query(`UPDATE payments SET customer_id = $2 WHERE customer_id = $1`, [mergeId, keepId]);

    // Optional related tables — use savepoints so a missing table cannot abort the merge txn.
    const optional = [
      `UPDATE appointments SET customer_id = $2 WHERE customer_id = $1`,
      `UPDATE store_credit SET customer_id = $2 WHERE customer_id = $1`,
      `UPDATE pos_sales SET customer_id = $2 WHERE customer_id = $1`,
      `UPDATE invoices SET customer_id = $2 WHERE customer_id = $1`,
      `UPDATE refurbished_devices SET seller_customer_id = $2 WHERE seller_customer_id = $1`,
    ];
    for (const sql of optional) {
      const sp = `sp_${id().replace(/[^a-zA-Z0-9]/g, "").slice(0, 12)}`;
      try {
        await tx.query(`SAVEPOINT ${sp}`);
        await tx.query(sql, [mergeId, keepId]);
        await tx.query(`RELEASE SAVEPOINT ${sp}`);
      } catch {
        try {
          await tx.query(`ROLLBACK TO SAVEPOINT ${sp}`);
        } catch {
          /* ignore */
        }
      }
    }

    const phone = str(keep.phone) || str(merge.phone);
    const email = str(keep.email) || str(merge.email);
    const notes = [str(keep.notes), str(merge.notes), `Merged from ${str(merge.name)} (${mergeId})`].filter(Boolean).join("\n");
    await tx.query(`UPDATE customers SET phone = $2, email = $3, notes = $4 WHERE id = $1`, [keepId, phone, email, notes]);
    await tx.query(`DELETE FROM customers WHERE id = $1`, [mergeId]);
  });
  await audit(db, actor.id, "customer.merge", "customer", keepId, {
    merged: mergeId,
    name: str(merge.name),
    phoneMatch,
    emailMatch,
    nameMatch,
  });
  return { id: keepId, mergedId: mergeId };
}

export async function accountingExport(db: Db, actor: Actor, fromDay?: string, toDay?: string) {
  if (!permits(actor, "reports.view") && actor.role !== "admin") {
    throw new HttpError(403, "Only the owner or an admin can export accounting.");
  }
  const from = (fromDay || brisbaneToday()).slice(0, 10);
  const to = (toDay || from).slice(0, 10);
  const rows = await many(
    db,
    `SELECT p.confirmed_at, p.kind, p.method, p.amount_cents, p.status, j.number, c.name AS customer_name
     FROM payments p
     LEFT JOIN jobs j ON j.id = p.job_id
     LEFT JOIN customers c ON c.id = p.customer_id
     WHERE p.status = 'confirmed'
       AND substr(COALESCE(p.confirmed_at, p.created_at),1,10) BETWEEN $1 AND $2
     ORDER BY COALESCE(p.confirmed_at, p.created_at)`,
    [from, to],
  );
  const header = "date,kind,method,amount_aud,job,customer,status";
  const lines = rows.map((row) => {
    const date = str(row.confirmed_at || "").slice(0, 10);
    const amount = (num(row.amount_cents) / 100).toFixed(2);
    const cells = [
      date,
      str(row.kind),
      str(row.method),
      amount,
      str(row.number || ""),
      `"${str(row.customer_name || "").replaceAll('"', '""')}"`,
      str(row.status),
    ];
    return cells.join(",");
  });
  return {
    from,
    to,
    csv: [header, ...lines].join("\n"),
    rows: rows.length,
  };
}

export async function requestPartReorder(
  db: Db,
  actor: Actor,
  jobId: string,
  input: { sku?: string; description: string; qty?: number; supplier?: string; eta?: string },
) {
  const { createSupplierOrder } = await import("./commands.js");
  const job = await one(db, `SELECT * FROM jobs WHERE id = $1 OR number = $1`, [jobId]);
  if (!job) throw new HttpError(404, "Job not found.");
  const qty = Math.max(1, input.qty ?? 1);
  const sku = (input.sku || `SO-${Date.now().toString(36).toUpperCase()}`).trim();
  let part = await one(db, `SELECT id FROM parts WHERE sku = $1 OR barcode = $1`, [sku]);
  if (!part) {
    const partId = id();
    await db.query(
      `INSERT INTO parts(id, sku, barcode, name, models, grade, supplier, category_id, cost_cents, bin, reorder_point, on_hand, reserved, gst_treatment, active)
       VALUES ($1,$2,$2,$3,'','', $4, NULL, 0, 'SPECIAL', 0, 0, 0, 'inclusive', 1)`,
      [partId, sku, input.description.trim().slice(0, 120), (input.supplier || "Special order").trim()],
    );
    part = { id: partId };
  }
  const order = await createSupplierOrder(db, actor, {
    jobId: str(job.id),
    partId: str(part.id),
    supplier: (input.supplier || "Special order").trim(),
    qty,
    eta: input.eta?.trim(),
  });
  if (input.eta?.trim()) {
    await db.query(`UPDATE jobs SET parts_eta = $2, parts_eta_note = $3, updated_at = $4 WHERE id = $1`, [
      str(job.id),
      input.eta.trim(),
      input.description.trim(),
      nowIso(),
    ]);
  }
  await pushNotification(db, {
    kind: "parts",
    title: `Parts ordered · ${str(job.number)}`,
    body: input.description.trim(),
    href: `job:${str(job.id)}`,
  });
  return { id: order.id, partId: str(part.id) };
}

export async function reopenWarrantyJob(db: Db, actor: Actor, jobId: string, issue: string) {
  const original = await one(db, `SELECT * FROM jobs WHERE id = $1 OR number = $1`, [jobId]);
  if (!original) throw new HttpError(404, "Job not found.");
  if (str(original.status) !== "collected") {
    throw new HttpError(409, "Warranty reopen is for collected jobs. Use Open warranty claim while the ticket is open.");
  }
  const created = await createJob(db, actor, {
    customerId: str(original.customer_id),
    deviceType: str(original.device_type),
    brand: str(original.brand),
    model: str(original.model),
    imei: str(original.imei),
    serialNumber: str(original.serial_number),
    fault: `Warranty: ${issue.trim()}`,
    damage: str(original.damage),
    accessories: str(original.accessories),
    intakeMode: "repair",
    priority: "urgent",
  });
  const claimId = id();
  const invoice = await one(db, `SELECT id FROM invoices WHERE job_id = $1 ORDER BY created_at DESC LIMIT 1`, [str(original.id)]);
  await db.query(
    `INSERT INTO warranty_claims(id, job_id, invoice_id, part_id, issue, assessment, resolution, created_at)
     VALUES ($1,$2,$3,NULL,$4,'reopened',$5,$6)`,
    [claimId, str(original.id), invoice ? str(invoice.id) : null, issue.trim(), created.id, nowIso()],
  );
  await db.query(`INSERT INTO job_notes(id, job_id, at, actor_id, body) VALUES ($1,$2,$3,$4,$5)`, [
    id(),
    created.id,
    nowIso(),
    actor.id,
    `Warranty reopen from ${str(original.number)}. ${issue.trim()}`,
  ]);
  await audit(db, actor.id, "warranty.reopen", "job", created.id, { from: str(original.number), claimId });
  return { id: created.id, number: created.number, claimId };
}

const DEFAULT_QUIET_HOURS = {
  enabled: false,
  start: "18:00",
  end: "08:00",
  message: "Shop closed — pickups resume at opening.",
};

export function isQuietHoursActive(
  now: Date,
  quiet: { enabled?: boolean; start?: string; end?: string },
): boolean {
  if (!quiet?.enabled) return false;
  const start = parseHm(quiet.start || "18:00");
  const end = parseHm(quiet.end || "08:00");
  const mins = now.getHours() * 60 + now.getMinutes();
  if (start === end) return true;
  if (start < end) return mins >= start && mins < end;
  return mins >= start || mins < end;
}

function parseHm(value: string): number {
  const [h, m] = value.split(":").map((part) => Number(part));
  if (!Number.isFinite(h) || !Number.isFinite(m)) return 0;
  return Math.max(0, Math.min(23, h)) * 60 + Math.max(0, Math.min(59, m));
}

export async function getBoardQuietHours(db: Db, now = new Date()) {
  const quiet = await setting(db, "board_quiet_hours", DEFAULT_QUIET_HOURS);
  const cfg = {
    enabled: Boolean(quiet?.enabled),
    start: String(quiet?.start || DEFAULT_QUIET_HOURS.start),
    end: String(quiet?.end || DEFAULT_QUIET_HOURS.end),
    message: String(quiet?.message || DEFAULT_QUIET_HOURS.message),
  };
  return { ...cfg, active: isQuietHoursActive(now, cfg) };
}

export async function saveBoardQuietHours(
  db: Db,
  actor: Actor,
  input: { enabled?: boolean; start?: string; end?: string; message?: string },
) {
  assertCan(actor, "pricing.manage");
  const next = {
    enabled: Boolean(input.enabled),
    start: String(input.start || DEFAULT_QUIET_HOURS.start).slice(0, 5),
    end: String(input.end || DEFAULT_QUIET_HOURS.end).slice(0, 5),
    message: String(input.message || DEFAULT_QUIET_HOURS.message).trim().slice(0, 160) || DEFAULT_QUIET_HOURS.message,
  };
  await putSetting(db, "board_quiet_hours", next);
  await audit(db, actor.id, "board.quiet_hours", "settings", "board_quiet_hours", next);
  return getBoardQuietHours(db);
}

export async function boardPublicPayload(db: Db, layout: string, baseUrl: string) {
  const shop = await setting(db, "shop", DEFAULT_SHOP);
  const quiet = await getBoardQuietHours(db);
  const rows = await many(
    db,
    `SELECT j.id, j.number, j.status, j.brand, j.model, j.tray, j.promised_on, j.parts_eta, j.parts_eta_note, j.estimate_minutes
     FROM jobs j
     WHERE j.status IN ('checked_in','diagnosing','awaiting_approval','awaiting_parts','in_repair','testing','ready_for_pickup')
     ORDER BY
       CASE j.status
         WHEN 'ready_for_pickup' THEN 0
         WHEN 'in_repair' THEN 1
         WHEN 'testing' THEN 1
         WHEN 'awaiting_parts' THEN 2
         ELSE 3
       END,
       j.promised_on, j.created_at`,
  );
  let jobs = rows.map((row) => ({
    id: str(row.id),
    number: str(row.number),
    status: str(row.status),
    device: `${str(row.brand)} ${str(row.model)}`.trim(),
    tray: row.tray ? str(row.tray) : null,
    promisedOn: row.promised_on ? str(row.promised_on) : null,
    partsEta: row.parts_eta ? str(row.parts_eta) : null,
    partsEtaNote: row.parts_eta_note ? str(row.parts_eta_note) : null,
    waitLabel: waitTimeLabel({
      status: str(row.status),
      promisedOn: row.promised_on ? str(row.promised_on) : null,
      partsEta: row.parts_eta ? str(row.parts_eta) : null,
      estimateMinutes: row.estimate_minutes == null ? null : num(row.estimate_minutes),
    }),
  }));
  const mode = (layout || "full").toLowerCase();
  if (mode === "pickup") jobs = jobs.filter((j) => j.status === "ready_for_pickup");
  if (mode === "bench") jobs = jobs.filter((j) => j.status === "in_repair" || j.status === "testing" || j.status === "awaiting_parts");
  // During quiet hours, keep ready jobs visible for late pickups; hide the rest.
  if (quiet.active) jobs = jobs.filter((j) => j.status === "ready_for_pickup");
  const root = baseUrl.replace(/\/$/, "");
  return {
    shopName: (shop.name || "").trim() || "Workshop",
    updatedAt: nowIso(),
    layout: quiet.active ? "quiet" : mode,
    quietHours: quiet,
    jobs: jobs.map((job) => ({
      ...job,
      statusUrl: `${root}/w/${encodeURIComponent(job.number)}`,
    })),
  };
}

/** Public wait page for a job number — no prices, no customer name. */
export async function publicWaitPage(db: Db, number: string) {
  const job = await one(
    db,
    `SELECT number, status, brand, model, promised_on, parts_eta, parts_eta_note, estimate_minutes, tray
     FROM jobs WHERE number = $1`,
    [number.trim()],
  );
  if (!job) return null;
  const shop = await setting(db, "shop", DEFAULT_SHOP);
  const waitLabel = waitTimeLabel({
    status: str(job.status),
    promisedOn: job.promised_on ? str(job.promised_on) : null,
    partsEta: job.parts_eta ? str(job.parts_eta) : null,
    estimateMinutes: job.estimate_minutes == null ? null : num(job.estimate_minutes),
  });
  return {
    shopName: (shop.name || "").trim() || "Workshop",
    number: str(job.number),
    device: `${str(job.brand)} ${str(job.model)}`.trim(),
    status: str(job.status),
    waitLabel,
    tray: job.tray ? str(job.tray) : null,
    partsEta: job.parts_eta ? str(job.parts_eta) : null,
    partsEtaNote: job.parts_eta_note ? str(job.parts_eta_note) : null,
    promisedOn: job.promised_on ? str(job.promised_on) : null,
  };
}

export async function experienceBrief(db: Db) {
  const agenda = await dayAgenda(db);
  const workload = await techWorkload(db);
  const walkIns = await one<{ n: number }>(
    db,
    `SELECT COUNT(*)::int AS n FROM walk_ins WHERE converted_at IS NULL AND status = 'waiting'`,
  );
  const ready = agenda.jobs.filter((j) => j.status === "ready_for_pickup").length;
  return {
    day: agenda.day,
    appointmentCount: agenda.appointments.length,
    readyCount: ready,
    walkInCount: num(walkIns?.n),
    unassignedCount: workload.unassigned.length,
    tip:
      ready > 0
        ? `${ready} ready for pickup`
        : agenda.appointments.length > 0
          ? `${agenda.appointments.length} appointment${agenda.appointments.length === 1 ? "" : "s"} today`
          : workload.unassigned.length > 0
            ? `${workload.unassigned.length} unassigned on the bench`
            : "Floor looks clear",
  };
}
