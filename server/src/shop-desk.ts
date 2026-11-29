/**
 * Floor Ops — check-in pack, quote templates, pickup queue, warranty window,
 * cash-up count, lost & found, bench sticky, customer history, promise nudges.
 */
import { can, formatAud } from "@workshop/domain";
import type { Db } from "./db.js";
import { deliverTerms, sendJobSms } from "./commands.js";
import { cashUp } from "./shop-features.js";
import {
  HttpError,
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
  type Actor,
} from "./util.js";

export type QuoteTemplate = {
  id: string;
  name: string;
  brand: string;
  model: string;
  fault: string;
  sku?: string;
  labourCents: number;
  partQty?: number;
  note?: string;
};

const DEFAULT_QUOTE_TEMPLATES: QuoteTemplate[] = [
  {
    id: "tpl-ip13-soft",
    name: "iPhone 13 Soft OLED",
    brand: "Apple",
    model: "iPhone 13",
    fault: "Screen",
    sku: "IP13-SOFT-OLED",
    labourCents: 8900,
    partQty: 1,
    note: "Typical Soft OLED + labour — adjust if frame kit needed",
  },
  {
    id: "tpl-ip14-batt",
    name: "iPhone 14 battery",
    brand: "Apple",
    model: "iPhone 14",
    fault: "Battery",
    labourCents: 9900,
    note: "Labour only — scan battery SKU when stocked",
  },
  {
    id: "tpl-s24-screen",
    name: "Galaxy S24 screen",
    brand: "Samsung",
    model: "Galaxy S24",
    fault: "Screen",
    labourCents: 12900,
    note: "Part sell from inventory after scan",
  },
];

export async function runCheckInPack(
  db: Db,
  actor: Actor,
  jobId: string,
  opts?: { sms?: boolean; terms?: boolean; label?: boolean },
) {
  const job = await one(db, `SELECT * FROM jobs WHERE id = $1 OR number = $1`, [jobId]);
  if (!job) throw new HttpError(404, "Job not found.");
  const wantSms = opts?.sms !== false;
  const wantTerms = opts?.terms !== false;
  const result: {
    terms?: unknown;
    sms?: unknown;
    labelPath?: string;
    number: string;
    id: string;
  } = { id: str(job.id), number: str(job.number) };

  if (wantTerms) {
    try {
      result.terms = await deliverTerms(db, actor, str(job.id), "in_person");
    } catch (err) {
      result.terms = { error: err instanceof HttpError ? err.message : "Terms not recorded" };
    }
  }
  if (wantSms) {
    try {
      result.sms = await sendJobSms(db, actor, str(job.id), "checkin");
    } catch (err) {
      result.sms = { error: err instanceof HttpError ? err.message : "SMS failed" };
    }
  }
  if (opts?.label !== false) {
    result.labelPath = `/api/jobs/${str(job.id)}/label.pdf`;
  }
  await audit(db, actor.id, "job.checkin_pack", "job", str(job.id), {
    sms: wantSms,
    terms: wantTerms,
  });
  return result;
}

export async function listQuoteTemplates(db: Db) {
  const stored = (await setting(db, "quote_templates", DEFAULT_QUOTE_TEMPLATES)) as QuoteTemplate[];
  return { templates: Array.isArray(stored) && stored.length ? stored : DEFAULT_QUOTE_TEMPLATES };
}

export async function saveQuoteTemplates(db: Db, actor: Actor, templates: QuoteTemplate[]) {
  if (!can(actor.role, "pricing.manage")) throw new HttpError(403, "You do not have permission to do that.");
  const cleaned = templates
    .map((t) => ({
      id: t.id?.trim() || id(),
      name: t.name.trim(),
      brand: t.brand.trim(),
      model: t.model.trim(),
      fault: t.fault.trim(),
      sku: t.sku?.trim() || undefined,
      labourCents: Math.max(0, Math.round(t.labourCents || 0)),
      partQty: t.partQty && t.partQty > 0 ? t.partQty : 1,
      note: t.note?.trim() || undefined,
    }))
    .filter((t) => t.name && t.brand && t.model && t.fault);
  await putSetting(db, "quote_templates", cleaned);
  await audit(db, actor.id, "quote_templates.save", "settings", "quote_templates", { count: cleaned.length });
  return { templates: cleaned };
}

export async function applyQuoteTemplate(db: Db, actor: Actor, jobId: string, templateId: string) {
  const job = await one(db, `SELECT * FROM jobs WHERE id = $1 OR number = $1`, [jobId]);
  if (!job) throw new HttpError(404, "Job not found.");
  const { templates } = await listQuoteTemplates(db);
  const tpl = templates.find((t) => t.id === templateId);
  if (!tpl) throw new HttpError(404, "Template not found.");

  const { scanQuotePart } = await import("./commands.js");
  let appliedPart = false;
  if (tpl.sku) {
    const part = await one(db, `SELECT * FROM parts WHERE sku = $1 OR barcode = $1`, [tpl.sku]);
    if (part) {
      try {
        await scanQuotePart(db, actor, str(job.id), {
          barcode: str(part.barcode || part.sku),
          authorisedLabourCents: tpl.labourCents,
          qty: tpl.partQty ?? 1,
        });
        appliedPart = true;
      } catch {
        /* labour-only fallback below */
      }
    }
  }

  let quote = await one(db, `SELECT * FROM quotes WHERE job_id = $1 AND status = 'draft' ORDER BY version DESC LIMIT 1`, [
    str(job.id),
  ]);
  if (!quote) {
    const quoteId = id();
    await db.query(`INSERT INTO quotes(id, job_id, version, status, total_cents, gst_cents, created_at) VALUES ($1,$2,1,'draft',0,0,$3)`, [
      quoteId,
      str(job.id),
      nowIso(),
    ]);
    quote = await one(db, `SELECT * FROM quotes WHERE id = $1`, [quoteId]);
  }

  const lines = await many(db, `SELECT * FROM quote_lines WHERE quote_id = $1`, [str(quote!.id)]);
  const hasLabour = lines.some((row) => str(row.kind) === "labour");
  if (!appliedPart && !hasLabour && tpl.labourCents > 0) {
    const pos = lines.length;
    await db.query(
      `INSERT INTO quote_lines(id, quote_id, kind, description, qty, unit_cents, cost_cents, gst_treatment, position)
       VALUES ($1,$2,'labour',$3,1,$4,0,'inclusive',$5)`,
      [id(), str(quote!.id), `${tpl.fault} labour · ${tpl.name}`, tpl.labourCents, pos],
    );
  }

  if (tpl.fault && !str(job.fault).toLowerCase().includes(tpl.fault.toLowerCase())) {
    await db.query(`UPDATE jobs SET fault = $2, updated_at = $3 WHERE id = $1`, [
      str(job.id),
      `${str(job.fault)}; ${tpl.fault}`.replace(/^; /, ""),
      nowIso(),
    ]);
  }

  await audit(db, actor.id, "quote.template_apply", "job", str(job.id), { templateId, name: tpl.name });
  return { ok: true, template: tpl, quoteId: str(quote!.id), appliedPart };
}

export async function pickupQueue(db: Db) {
  const rows = await many(
    db,
    `SELECT j.id, j.number, j.brand, j.model, j.tray, j.updated_at, j.promised_on, j.ready_exception,
            c.name AS customer_name, c.phone AS customer_phone,
            (SELECT MAX(at) FROM job_contacts jc WHERE jc.job_id = j.id) AS last_contact_at,
            (SELECT kind FROM job_contacts jc WHERE jc.job_id = j.id ORDER BY at DESC LIMIT 1) AS last_contact_kind
     FROM jobs j
     JOIN customers c ON c.id = j.customer_id
     WHERE j.status = 'ready_for_pickup'
     ORDER BY j.updated_at`,
  );
  const today = brisbaneToday();
  return {
    jobs: rows.map((row) => {
      const readyDay = str(row.updated_at).slice(0, 10);
      const daysWaiting = Math.max(0, Math.floor((Date.parse(`${today}T12:00:00+10:00`) - Date.parse(`${readyDay}T12:00:00+10:00`)) / 86400000));
      return {
        id: str(row.id),
        number: str(row.number),
        customerName: str(row.customer_name),
        customerPhone: str(row.customer_phone ?? ""),
        device: `${str(row.brand)} ${str(row.model)}`.trim(),
        tray: row.tray ? str(row.tray) : null,
        readyAt: str(row.updated_at),
        daysWaiting,
        lastContactAt: row.last_contact_at ? str(row.last_contact_at) : null,
        lastContactKind: row.last_contact_kind ? str(row.last_contact_kind) : null,
      };
    }),
  };
}

export async function recordPickupContact(
  db: Db,
  actor: Actor,
  jobId: string,
  kind: "sms" | "call" | "voicemail" | "other",
  note = "",
) {
  const job = await one(db, `SELECT * FROM jobs WHERE id = $1 OR number = $1`, [jobId]);
  if (!job) throw new HttpError(404, "Job not found.");
  if (str(job.status) !== "ready_for_pickup") throw new HttpError(409, "Job is not ready for pickup.");
  let sms = null;
  if (kind === "sms") {
    sms = await sendJobSms(db, actor, str(job.id), "pickup_nudge");
  }
  const contactId = id();
  await db.query(`INSERT INTO job_contacts(id, job_id, kind, note, at, actor_id) VALUES ($1,$2,$3,$4,$5,$6)`, [
    contactId,
    str(job.id),
    kind,
    note.trim(),
    nowIso(),
    actor.id,
  ]);
  await audit(db, actor.id, "pickup.contact", "job", str(job.id), { kind, note });
  return { id: contactId, kind, sms };
}

export async function warrantyForJob(db: Db, jobId: string) {
  const job = await one(db, `SELECT * FROM jobs WHERE id = $1 OR number = $1`, [jobId]);
  if (!job) throw new HttpError(404, "Job not found.");
  const days = num(job.warranty_days) || 90;
  const starts = job.warranty_starts_on ? str(job.warranty_starts_on) : job.status === "collected" ? str(job.updated_at).slice(0, 10) : null;
  let endsOn: string | null = null;
  let daysLeft: number | null = null;
  let active = false;
  if (starts) {
    const end = new Date(`${starts}T12:00:00+10:00`);
    end.setDate(end.getDate() + days);
    endsOn = end.toISOString().slice(0, 10);
    const today = brisbaneToday();
    daysLeft = Math.ceil((Date.parse(`${endsOn}T12:00:00+10:00`) - Date.parse(`${today}T12:00:00+10:00`)) / 86400000);
    active = daysLeft >= 0;
  }
  const claims = await many(db, `SELECT * FROM warranty_claims WHERE job_id = $1 ORDER BY created_at DESC`, [str(job.id)]);
  const fitted = await many(
    db,
    `SELECT p.name, p.sku, r.qty FROM reservations r JOIN parts p ON p.id = r.part_id
     WHERE r.job_id = $1 AND r.status IN ('reserved','fitted','consumed')`,
    [str(job.id)],
  );
  return {
    warrantyDays: days,
    startsOn: starts,
    endsOn,
    daysLeft,
    active,
    status: str(job.status),
    fitted: fitted.map((row) => ({ name: str(row.name), sku: str(row.sku), qty: num(row.qty) })),
    claims: claims.map((row) => ({
      id: str(row.id),
      issue: str(row.issue),
      assessment: str(row.assessment ?? ""),
      resolution: str(row.resolution ?? ""),
      createdAt: str(row.created_at),
    })),
  };
}

export async function setJobWarrantyDays(db: Db, actor: Actor, jobId: string, warrantyDays: number) {
  const job = await one(db, `SELECT id FROM jobs WHERE id = $1 OR number = $1`, [jobId]);
  if (!job) throw new HttpError(404, "Job not found.");
  await db.query(`UPDATE jobs SET warranty_days = $2, updated_at = $3 WHERE id = $1`, [str(job.id), warrantyDays, nowIso()]);
  await audit(db, actor.id, "job.warranty_days", "job", str(job.id), { warrantyDays });
  return warrantyForJob(db, str(job.id));
}

export async function startWarrantyClock(db: Db, jobId: string) {
  const today = brisbaneToday();
  await db.query(
    `UPDATE jobs SET warranty_starts_on = COALESCE(warranty_starts_on, $2),
       warranty_days = CASE WHEN warranty_days IS NULL OR warranty_days = 0 THEN 90 ELSE warranty_days END,
       updated_at = $3
     WHERE id = $1`,
    [jobId, today, nowIso()],
  );
}

export async function cashUpCount(
  db: Db,
  actor: Actor,
  input: { day?: string; countedCashCents: number; countedCardCents?: number; note?: string },
) {
  if (!can(actor.role, "reports.view")) throw new HttpError(403, "You do not have permission to do that.");
  const day = input.day || brisbaneToday();
  const expected = await cashUp(db, actor, day);
  const cashExpected = expected.byMethod.cash ?? 0;
  const cardExpected = (expected.byMethod.card ?? 0) + (expected.byMethod.terminal ?? 0) + (expected.byMethod.square ?? 0);
  const countedCash = Math.max(0, Math.round(input.countedCashCents));
  const countedCard = input.countedCardCents == null ? cardExpected : Math.max(0, Math.round(input.countedCardCents));
  const varianceCash = countedCash - cashExpected;
  const varianceCard = countedCard - cardExpected;
  const record = {
    id: id(),
    day,
    at: nowIso(),
    actorId: actor.id,
    expectedCashCents: cashExpected,
    expectedCardCents: cardExpected,
    countedCashCents: countedCash,
    countedCardCents: countedCard,
    varianceCashCents: varianceCash,
    varianceCardCents: varianceCard,
    totalExpectedCents: expected.totalCents,
    note: input.note ?? "",
    jobsClosed: expected.jobsClosed,
  };
  const history = ((await setting(db, "cash_up_counts", [])) as typeof record[]).filter((row) => row.day !== day);
  history.push(record);
  await putSetting(db, "cash_up_counts", history.slice(-60));
  await audit(db, actor.id, "cash_up.count", "report", day, {
    varianceCash,
    varianceCard,
  });
  return {
    ...expected,
    ...record,
    varianceLabel:
      varianceCash === 0 && varianceCard === 0
        ? "Till matches expected"
        : `Cash ${formatAud(varianceCash)} · Card ${formatAud(varianceCard)}`,
  };
}

export async function lostAndFound(db: Db) {
  const orphans = await many(
    db,
    `SELECT j.id, j.number, j.tray, j.status, j.brand, j.model, c.name AS customer_name
     FROM jobs j JOIN customers c ON c.id = j.customer_id
     WHERE j.tray IS NOT NULL AND j.tray <> '' AND j.status NOT IN ('collected','cancelled')
     ORDER BY j.tray`,
  );
  const notes = (await setting(db, "lost_found_notes", [])) as { id: string; body: string; at: string }[];
  return {
    trays: orphans.map((row) => ({
      id: str(row.id),
      number: str(row.number),
      tray: str(row.tray),
      status: str(row.status),
      customerName: str(row.customer_name),
      device: `${str(row.brand)} ${str(row.model)}`.trim(),
    })),
    notes,
  };
}

export async function addLostFoundNote(db: Db, actor: Actor, body: string) {
  const notes = ((await setting(db, "lost_found_notes", [])) as { id: string; body: string; at: string; actorId: string }[]).slice();
  notes.unshift({ id: id(), body: body.trim(), at: nowIso(), actorId: actor.id });
  await putSetting(db, "lost_found_notes", notes.slice(0, 40));
  return { notes: notes.slice(0, 40) };
}

export async function setBenchSticky(db: Db, actor: Actor, jobId: string, sticky: string) {
  const job = await one(db, `SELECT id FROM jobs WHERE id = $1 OR number = $1`, [jobId]);
  if (!job) throw new HttpError(404, "Job not found.");
  await db.query(`UPDATE jobs SET bench_sticky = $2, updated_at = $3 WHERE id = $1`, [str(job.id), sticky.trim(), nowIso()]);
  await audit(db, actor.id, "job.bench_sticky", "job", str(job.id), {});
  return { ok: true, sticky: sticky.trim() };
}

export async function customerHistory(db: Db, customerId: string) {
  const customer = await one(db, `SELECT * FROM customers WHERE id = $1`, [customerId]);
  if (!customer) throw new HttpError(404, "Customer not found.");
  const jobs = await many(
    db,
    `SELECT id, number, status, brand, model, fault, created_at, updated_at, warranty_starts_on, warranty_days
     FROM jobs WHERE customer_id = $1 ORDER BY created_at DESC LIMIT 20`,
    [customerId],
  );
  return {
    customer: { id: str(customer.id), name: str(customer.name), phone: str(customer.phone), email: str(customer.email) },
    jobs: jobs.map((row) => ({
      id: str(row.id),
      number: str(row.number),
      status: str(row.status),
      device: `${str(row.brand)} ${str(row.model)}`.trim(),
      fault: str(row.fault),
      createdAt: str(row.created_at),
    })),
  };
}

export async function promiseNudges(db: Db) {
  const today = brisbaneToday();
  const rows = await many(
    db,
    `SELECT j.id, j.number, j.promised_on, j.brand, j.model, j.status, c.name AS customer_name, c.phone AS customer_phone
     FROM jobs j JOIN customers c ON c.id = j.customer_id
     WHERE j.promised_on IS NOT NULL
       AND j.promised_on <= $1
       AND j.status NOT IN ('collected','cancelled','ready_for_pickup')
       AND COALESCE(j.quote_only,0) = 0
     ORDER BY j.promised_on
     LIMIT 40`,
    [today],
  );
  return {
    day: today,
    jobs: rows.map((row) => ({
      id: str(row.id),
      number: str(row.number),
      promisedOn: str(row.promised_on),
      status: str(row.status),
      customerName: str(row.customer_name),
      customerPhone: str(row.customer_phone ?? ""),
      device: `${str(row.brand)} ${str(row.model)}`.trim(),
    })),
  };
}
