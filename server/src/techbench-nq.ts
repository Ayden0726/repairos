/**
 * TechBench NQ — intake notices, collection tracking, refurbished stock,
 * QC, POS sell/return, and profit dashboard for Townsville (AUD / Brisbane).
 */
import {
  DATA_LOSS_NOTICE,
  REFURBISHED_GOODS_NOTICE,
  can,
  formatAud,
  type Role,
} from "@workshop/domain";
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
import { LABEL_REFURB, documentPdf, labelPdf } from "./pdf.js";

async function bumpPartOnHand(db: Db, partId: string, delta: number, note: string, actorId: string | null) {
  const part = await one(db, `SELECT * FROM parts WHERE id = $1 FOR UPDATE`, [partId]);
  if (!part) throw new HttpError(404, "Part not found.");
  const onHand = num(part.on_hand) + delta;
  const reserved = num(part.reserved);
  if (onHand < 0 || reserved > onHand) throw new HttpError(409, "That stock change is not possible.");
  await db.query(`UPDATE parts SET on_hand = $2 WHERE id = $1`, [partId, onHand]);
  await db.query(
    `INSERT INTO stock_movements(id, part_id, at, actor_id, kind, qty, on_hand_after, reserved_after, job_id, note)
     VALUES ($1,$2,$3,$4,'adjust',$5,$6,$7,NULL,$8)`,
    [id(), partId, nowIso(), actorId, delta, onHand, reserved, note],
  );
}

export const REFURB_STATUSES = [
  "acquired",
  "checks_hold",
  "repairing",
  "quality_check",
  "ready_for_sale",
  "sold",
  "returned",
  "parts_only",
] as const;
export type RefurbStatus = (typeof REFURB_STATUSES)[number];

/** Map legacy thin-ledger statuses onto the NQ workflow. */
export function normalizeRefurbStatus(raw: string): RefurbStatus {
  switch (raw) {
    case "purchased":
      return "acquired";
    case "testing":
      return "quality_check";
    case "listed":
      return "ready_for_sale";
    case "acquired":
    case "checks_hold":
    case "repairing":
    case "quality_check":
    case "ready_for_sale":
    case "sold":
    case "returned":
    case "parts_only":
      return raw;
    default:
      return "acquired";
  }
}

export const DEFAULT_QC_CHECKS = [
  { key: "display_touch", label: "Display and touch", blocksSale: true },
  { key: "charging", label: "Charging", blocksSale: true },
  { key: "battery", label: "Battery condition", blocksSale: true },
  { key: "cameras", label: "Cameras", blocksSale: true },
  { key: "microphones", label: "Microphones", blocksSale: true },
  { key: "speakers", label: "Speakers", blocksSale: true },
  { key: "wifi", label: "Wi-Fi", blocksSale: true },
  { key: "bluetooth", label: "Bluetooth", blocksSale: false },
  { key: "mobile_service", label: "Mobile service", blocksSale: true },
  { key: "buttons", label: "Buttons", blocksSale: true },
  { key: "biometrics", label: "Face ID / Touch ID / fingerprint", blocksSale: true },
] as const;

export type NoticeTemplateSettings = {
  dataLossNotice: string;
  refurbishedPartsNotice: string;
  intakeExtraNotices: { id: string; title: string; body: string; enabled: boolean }[];
  warrantyText: string;
  aclWarrantyNote: string;
};

export const DEFAULT_NOTICE_TEMPLATES: NoticeTemplateSettings = {
  dataLossNotice: DATA_LOSS_NOTICE,
  refurbishedPartsNotice: REFURBISHED_GOODS_NOTICE,
  intakeExtraNotices: [],
  warrantyText:
    "This device includes a voluntary workshop warranty covering workmanship and parts we supplied. Duration is set on the sale record.",
  aclWarrantyNote:
    "Your rights under the Australian Consumer Law apply regardless of any voluntary warranty period. We will not refuse a claim solely because a voluntary warranty has ended.",
};

export type RefurbRulesSettings = {
  /** Owner-confirmed: days to hold before Ready for Sale when acquisition source requires it. 0 = no automatic hold. Marked for owner setup. */
  acquisitionHoldDays: number;
  /** OWNER SETUP: confirm whether a title/ownership hold applies for this business. */
  requireOwnershipEvidence: boolean;
  requireImeiCheck: boolean;
  requireAccountUnlockClear: boolean;
  requireWipeVerified: boolean;
  blockSaleUntilQcPass: boolean;
  packagingStandardCents: number;
  packagingLargeCents: number;
  defaultLabourCostCentsPerHour: number;
  /** OWNER SETUP — unconfirmed retention / licence notes shown in Settings. */
  ownerSetupNotes: string;
};

export const DEFAULT_REFURB_RULES: RefurbRulesSettings = {
  acquisitionHoldDays: 0,
  requireOwnershipEvidence: true,
  requireImeiCheck: true,
  requireAccountUnlockClear: true,
  requireWipeVerified: true,
  blockSaleUntilQcPass: true,
  packagingStandardCents: 500,
  packagingLargeCents: 900,
  defaultLabourCostCentsPerHour: 4500,
  ownerSetupNotes:
    "OWNER SETUP REQUIRED: Confirm acquisition holding periods, proof-of-purchase retention, and any second-hand dealer licence conditions for Queensland. Do not enable automatic sale, strip, or recycle of uncollected repair devices.",
};

export async function ensureTechBenchNqSchema(db: Db): Promise<void> {
  await db.exec(`
CREATE TABLE IF NOT EXISTS notice_deliveries (
  id TEXT PRIMARY KEY,
  job_id TEXT NOT NULL,
  notice_key TEXT NOT NULL,
  notice_title TEXT NOT NULL,
  notice_body TEXT NOT NULL,
  version_hash TEXT NOT NULL,
  method TEXT NOT NULL,
  delivered_at TEXT NOT NULL,
  actor_id TEXT
);
CREATE TABLE IF NOT EXISTS quote_version_approvals (
  id TEXT PRIMARY KEY,
  job_id TEXT NOT NULL,
  quote_id TEXT NOT NULL,
  quote_version INTEGER NOT NULL,
  total_cents INTEGER NOT NULL,
  scope_fingerprint TEXT NOT NULL,
  method TEXT NOT NULL,
  approved_at TEXT NOT NULL,
  actor_id TEXT,
  customer_name TEXT NOT NULL DEFAULT '',
  superseded INTEGER NOT NULL DEFAULT 0
);
CREATE TABLE IF NOT EXISTS collection_followups (
  id TEXT PRIMARY KEY,
  job_id TEXT NOT NULL UNIQUE,
  ready_on TEXT,
  next_follow_up_on TEXT,
  contact_attempts INTEGER NOT NULL DEFAULT 0,
  last_contact_at TEXT,
  last_contact_kind TEXT NOT NULL DEFAULT '',
  owner_flagged INTEGER NOT NULL DEFAULT 0,
  owner_decision TEXT NOT NULL DEFAULT '',
  owner_decision_at TEXT,
  updated_at TEXT NOT NULL
);
`);

  // Jobs — intake extras (never store PINs/passwords)
  for (const sql of [
    `ALTER TABLE jobs ADD COLUMN IF NOT EXISTS powers_on TEXT NOT NULL DEFAULT ''`,
    `ALTER TABLE jobs ADD COLUMN IF NOT EXISTS unable_to_test_reason TEXT NOT NULL DEFAULT ''`,
    `ALTER TABLE jobs ADD COLUMN IF NOT EXISTS access_instructions TEXT NOT NULL DEFAULT ''`,
    `ALTER TABLE jobs ADD COLUMN IF NOT EXISTS intake_notices_acked_at TEXT`,
    `ALTER TABLE jobs ADD COLUMN IF NOT EXISTS ready_on TEXT`,
    `ALTER TABLE jobs ADD COLUMN IF NOT EXISTS next_follow_up_on TEXT`,
    `ALTER TABLE jobs ADD COLUMN IF NOT EXISTS approved_quote_id TEXT`,
    `ALTER TABLE jobs ADD COLUMN IF NOT EXISTS approved_quote_version INTEGER`,
    `ALTER TABLE jobs ADD COLUMN IF NOT EXISTS approved_scope_fingerprint TEXT`,
    `ALTER TABLE jobs ADD COLUMN IF NOT EXISTS approval_required INTEGER NOT NULL DEFAULT 0`,
  ]) {
    await db.exec(sql);
  }

  // Checklist — unable_to_test + reason
  await db.exec(`ALTER TABLE checklist_items ADD COLUMN IF NOT EXISTS result_reason TEXT NOT NULL DEFAULT ''`);

  // Refurbished units — NQ fields (additive)
  for (const sql of [
    `ALTER TABLE refurbished_units ADD COLUMN IF NOT EXISTS brand TEXT NOT NULL DEFAULT ''`,
    `ALTER TABLE refurbished_units ADD COLUMN IF NOT EXISTS colour TEXT NOT NULL DEFAULT ''`,
    `ALTER TABLE refurbished_units ADD COLUMN IF NOT EXISTS imei TEXT NOT NULL DEFAULT ''`,
    `ALTER TABLE refurbished_units ADD COLUMN IF NOT EXISTS serial_number TEXT NOT NULL DEFAULT ''`,
    `ALTER TABLE refurbished_units ADD COLUMN IF NOT EXISTS stock_code TEXT NOT NULL DEFAULT ''`,
    `ALTER TABLE refurbished_units ADD COLUMN IF NOT EXISTS barcode TEXT NOT NULL DEFAULT ''`,
    `ALTER TABLE refurbished_units ADD COLUMN IF NOT EXISTS part_id TEXT`,
    `ALTER TABLE refurbished_units ADD COLUMN IF NOT EXISTS acquisition_source TEXT NOT NULL DEFAULT ''`,
    `ALTER TABLE refurbished_units ADD COLUMN IF NOT EXISTS acquired_on TEXT`,
    `ALTER TABLE refurbished_units ADD COLUMN IF NOT EXISTS proof_of_purchase TEXT NOT NULL DEFAULT ''`,
    `ALTER TABLE refurbished_units ADD COLUMN IF NOT EXISTS seller_name TEXT NOT NULL DEFAULT ''`,
    `ALTER TABLE refurbished_units ADD COLUMN IF NOT EXISTS seller_phone TEXT NOT NULL DEFAULT ''`,
    `ALTER TABLE refurbished_units ADD COLUMN IF NOT EXISTS seller_notes TEXT NOT NULL DEFAULT ''`,
    `ALTER TABLE refurbished_units ADD COLUMN IF NOT EXISTS ownership_evidence TEXT NOT NULL DEFAULT ''`,
    `ALTER TABLE refurbished_units ADD COLUMN IF NOT EXISTS ownership_checked_by TEXT`,
    `ALTER TABLE refurbished_units ADD COLUMN IF NOT EXISTS ownership_checked_at TEXT`,
    `ALTER TABLE refurbished_units ADD COLUMN IF NOT EXISTS imei_check_result TEXT NOT NULL DEFAULT ''`,
    `ALTER TABLE refurbished_units ADD COLUMN IF NOT EXISTS imei_checked_by TEXT`,
    `ALTER TABLE refurbished_units ADD COLUMN IF NOT EXISTS imei_checked_at TEXT`,
    `ALTER TABLE refurbished_units ADD COLUMN IF NOT EXISTS account_lock_status TEXT NOT NULL DEFAULT ''`,
    `ALTER TABLE refurbished_units ADD COLUMN IF NOT EXISTS account_lock_checked_by TEXT`,
    `ALTER TABLE refurbished_units ADD COLUMN IF NOT EXISTS account_lock_checked_at TEXT`,
  ]) {
    await db.exec(sql);
  }
  for (const sql of [
    `ALTER TABLE refurbished_units ADD COLUMN IF NOT EXISTS wipe_verified INTEGER NOT NULL DEFAULT 0`,
    `ALTER TABLE refurbished_units ADD COLUMN IF NOT EXISTS wipe_verified_by TEXT`,
    `ALTER TABLE refurbished_units ADD COLUMN IF NOT EXISTS wipe_verified_at TEXT`,
    `ALTER TABLE refurbished_units ADD COLUMN IF NOT EXISTS hold_until TEXT`,
    `ALTER TABLE refurbished_units ADD COLUMN IF NOT EXISTS hold_reason TEXT NOT NULL DEFAULT ''`,
    `ALTER TABLE refurbished_units ADD COLUMN IF NOT EXISTS cosmetic_grade TEXT NOT NULL DEFAULT ''`,
    `ALTER TABLE refurbished_units ADD COLUMN IF NOT EXISTS known_faults TEXT NOT NULL DEFAULT ''`,
    `ALTER TABLE refurbished_units ADD COLUMN IF NOT EXISTS included_accessories TEXT NOT NULL DEFAULT ''`,
    `ALTER TABLE refurbished_units ADD COLUMN IF NOT EXISTS battery_health_pct INTEGER`,
    `ALTER TABLE refurbished_units ADD COLUMN IF NOT EXISTS listing_text TEXT NOT NULL DEFAULT ''`,
    `ALTER TABLE refurbished_units ADD COLUMN IF NOT EXISTS packaging_insert TEXT NOT NULL DEFAULT ''`,
    `ALTER TABLE refurbished_units ADD COLUMN IF NOT EXISTS packaging_cost_cents INTEGER NOT NULL DEFAULT 0`,
    `ALTER TABLE refurbished_units ADD COLUMN IF NOT EXISTS labour_cost_cents INTEGER NOT NULL DEFAULT 0`,
    `ALTER TABLE refurbished_units ADD COLUMN IF NOT EXISTS postage_cost_cents INTEGER NOT NULL DEFAULT 0`,
    `ALTER TABLE refurbished_units ADD COLUMN IF NOT EXISTS fee_cost_cents INTEGER NOT NULL DEFAULT 0`,
    `ALTER TABLE refurbished_units ADD COLUMN IF NOT EXISTS other_cost_cents INTEGER NOT NULL DEFAULT 0`,
    `ALTER TABLE refurbished_units ADD COLUMN IF NOT EXISTS estimated_return_allowance_cents INTEGER NOT NULL DEFAULT 0`,
    `ALTER TABLE refurbished_units ADD COLUMN IF NOT EXISTS sale_id TEXT`,
    `ALTER TABLE refurbished_units ADD COLUMN IF NOT EXISTS returned_sale_id TEXT`,
    `ALTER TABLE refurbished_units ADD COLUMN IF NOT EXISTS photos_json TEXT NOT NULL DEFAULT '[]'`,
    `ALTER TABLE refurbished_units ADD COLUMN IF NOT EXISTS updated_at TEXT`,
  ]) {
    await db.exec(sql);
  }

  await db.exec(`
CREATE TABLE IF NOT EXISTS refurb_status_events (
  id TEXT PRIMARY KEY,
  unit_id TEXT NOT NULL,
  from_status TEXT,
  to_status TEXT NOT NULL,
  note TEXT NOT NULL DEFAULT '',
  actor_id TEXT,
  at TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS refurb_qc_items (
  id TEXT PRIMARY KEY,
  unit_id TEXT NOT NULL,
  check_key TEXT NOT NULL,
  label TEXT NOT NULL,
  result TEXT NOT NULL,
  reason TEXT NOT NULL DEFAULT '',
  blocks_sale INTEGER NOT NULL DEFAULT 0,
  actor_id TEXT,
  at TEXT NOT NULL,
  UNIQUE (unit_id, check_key)
);
CREATE TABLE IF NOT EXISTS refurb_returns (
  id TEXT PRIMARY KEY,
  unit_id TEXT NOT NULL,
  sale_id TEXT,
  reason TEXT NOT NULL,
  fault_notes TEXT NOT NULL DEFAULT '',
  refund_cents INTEGER NOT NULL DEFAULT 0,
  resolution TEXT NOT NULL DEFAULT 'review',
  created_at TEXT NOT NULL,
  actor_id TEXT,
  resolved_at TEXT
);
`);

  // Migrate legacy statuses
  await db.exec(`UPDATE refurbished_units SET status = 'acquired' WHERE status = 'purchased'`);
  await db.exec(`UPDATE refurbished_units SET status = 'quality_check' WHERE status = 'testing'`);
  await db.exec(`UPDATE refurbished_units SET status = 'ready_for_sale' WHERE status = 'listed'`);

  // Seed stock codes / barcodes for existing rows
  const missing = await many(db, `SELECT id FROM refurbished_units WHERE stock_code = '' OR barcode = ''`);
  for (const row of missing) {
    const code = await nextRefurbStockCode(db);
    const barcode = `RFB-${code}`;
    await db.query(`UPDATE refurbished_units SET stock_code = $2, barcode = $3 WHERE id = $1 AND (stock_code = '' OR barcode = '')`, [
      str(row.id),
      code,
      barcode,
    ]);
  }

  await putSetting(db, "notice_templates", await setting(db, "notice_templates", DEFAULT_NOTICE_TEMPLATES));
  await putSetting(db, "refurb_rules", await setting(db, "refurb_rules", DEFAULT_REFURB_RULES));
}

async function nextRefurbStockCode(db: Db): Promise<string> {
  await db.exec(`INSERT INTO sequences(name, value) VALUES ('refurb', 0) ON CONFLICT (name) DO NOTHING`);
  const row = await one<{ value: number }>(db, `SELECT value FROM sequences WHERE name = 'refurb' FOR UPDATE`);
  const next = num(row?.value) + 1;
  await db.query(`UPDATE sequences SET value = $1 WHERE name = 'refurb'`, [next]);
  const year = brisbaneToday().slice(0, 4);
  return `TB-RFB-${year}-${String(next).padStart(4, "0")}`;
}

function hashNotice(body: string): string {
  let h = 0;
  for (let i = 0; i < body.length; i += 1) h = (Math.imul(31, h) + body.charCodeAt(i)) | 0;
  return `n${(h >>> 0).toString(16)}`;
}

export function scopeFingerprint(quote: { total_cents?: unknown; id?: unknown }, lines: { description?: unknown; qty?: unknown; unit_cents?: unknown; kind?: unknown }[]): string {
  const bits = lines
    .map((l) => `${str(l.kind)}|${str(l.description)}|${num(l.qty)}|${num(l.unit_cents)}`)
    .sort();
  return `q:${str(quote.id)}:t${num(quote.total_cents)}:${bits.join(";")}`;
}

// ---------- Notice templates ----------

export async function getNoticeTemplates(db: Db): Promise<NoticeTemplateSettings> {
  return setting(db, "notice_templates", DEFAULT_NOTICE_TEMPLATES);
}

export async function saveNoticeTemplates(db: Db, actor: Actor, input: Partial<NoticeTemplateSettings>) {
  assertCan(actor, "notices.manage");
  const current = await getNoticeTemplates(db);
  const next: NoticeTemplateSettings = {
    dataLossNotice: input.dataLossNotice?.trim() || current.dataLossNotice || DATA_LOSS_NOTICE,
    refurbishedPartsNotice: input.refurbishedPartsNotice?.trim() || current.refurbishedPartsNotice || REFURBISHED_GOODS_NOTICE,
    intakeExtraNotices: input.intakeExtraNotices ?? current.intakeExtraNotices,
    warrantyText: input.warrantyText?.trim() || current.warrantyText,
    aclWarrantyNote: input.aclWarrantyNote?.trim() || current.aclWarrantyNote,
  };
  // Prescribed notices must keep the statutory wording if owner clears them.
  if (!next.dataLossNotice.includes("loss of")) next.dataLossNotice = DATA_LOSS_NOTICE;
  if (!next.refurbishedPartsNotice.includes("refurbished")) next.refurbishedPartsNotice = REFURBISHED_GOODS_NOTICE;
  await putSetting(db, "notice_templates", next);
  await audit(db, actor.id, "notices.templates.save", "settings", "notice_templates", {});
  return next;
}

export async function getRefurbRules(db: Db): Promise<RefurbRulesSettings> {
  return setting(db, "refurb_rules", DEFAULT_REFURB_RULES);
}

export async function saveRefurbRules(db: Db, actor: Actor, input: Partial<RefurbRulesSettings>) {
  assertCan(actor, "pricing.manage");
  const current = await getRefurbRules(db);
  const next: RefurbRulesSettings = {
    ...current,
    ...input,
    ownerSetupNotes: input.ownerSetupNotes?.trim() || current.ownerSetupNotes,
  };
  await putSetting(db, "refurb_rules", next);
  await audit(db, actor.id, "refurb.rules.save", "settings", "refurb_rules", {});
  return next;
}

export async function intakeNoticesForJob(db: Db, includeRefurbished: boolean) {
  const templates = await getNoticeTemplates(db);
  const notices = [
    { key: "data_loss", title: "Loss of user-generated data", body: templates.dataLossNotice, prescribed: true },
  ];
  if (includeRefurbished) {
    notices.push({
      key: "refurbished_parts",
      title: "Refurbished parts / goods notice",
      body: templates.refurbishedPartsNotice,
      prescribed: true,
    });
  }
  for (const extra of templates.intakeExtraNotices.filter((n) => n.enabled)) {
    notices.push({ key: `extra:${extra.id}`, title: extra.title, body: extra.body, prescribed: false });
  }
  return { notices, templates };
}

export async function recordNoticeDeliveries(
  db: Db,
  actor: Actor,
  jobId: string,
  method: "print" | "email" | "in_person" | "shown",
  keys?: string[],
) {
  const job = await one(db, `SELECT * FROM jobs WHERE id = $1`, [jobId]);
  if (!job) throw new HttpError(404, "Job not found.");
  const noticesCfg = await setting(db, "notices", { refurbishedPractice: true });
  const pack = await intakeNoticesForJob(db, !!noticesCfg.refurbishedPractice);
  const selected = keys?.length ? pack.notices.filter((n) => keys.includes(n.key)) : pack.notices;
  const at = nowIso();
  for (const notice of selected) {
    await db.query(
      `INSERT INTO notice_deliveries(id, job_id, notice_key, notice_title, notice_body, version_hash, method, delivered_at, actor_id)
       VALUES ($1,$2,$3,$4,$5,$6,$7,$8,$9)`,
      [id(), jobId, notice.key, notice.title, notice.body, hashNotice(notice.body), method, at, actor.id],
    );
  }
  await db.query(`UPDATE jobs SET intake_notices_acked_at = $2, updated_at = $2 WHERE id = $1`, [jobId, at]);
  await db.query(`INSERT INTO job_events(id, job_id, at, actor_id, from_status, to_status, note) VALUES ($1,$2,$3,$4,$5,$5,$6)`, [
    id(),
    jobId,
    at,
    actor.id,
    str(job.status),
    `Intake notices delivered (${method}): ${selected.map((n) => n.title).join("; ")}`,
  ]);
  await audit(db, actor.id, "intake.notices.deliver", "job", jobId, { method, count: selected.length });
  return { delivered: selected.length, at, notices: selected };
}

export async function noticeDeliveryPdf(db: Db, jobId: string) {
  const job = await one(db, `SELECT * FROM jobs WHERE id = $1`, [jobId]);
  if (!job) throw new HttpError(404, "Job not found.");
  const customer = await one(db, `SELECT * FROM customers WHERE id = $1`, [str(job.customer_id)]);
  const deliveries = await many(db, `SELECT * FROM notice_deliveries WHERE job_id = $1 ORDER BY delivered_at`, [jobId]);
  const lines = deliveries.length
    ? deliveries.map((d) => `### ${str(d.notice_title)}\n${str(d.notice_body)}\n\nDelivered ${str(d.delivered_at)} via ${str(d.method)} (v ${str(d.version_hash)}).`)
    : ["No notice deliveries recorded yet."];
  return documentPdf({
    shopName: "TechBench NQ",
    title: `Intake notices — ${str(job.number)}`,
    subtitle: `${str(customer?.name)} · ${str(job.brand)} ${str(job.model)} · Australia/Brisbane`,
    meta: [`Job ${str(job.number)}`, `Printed ${brisbaneToday()} (Brisbane)`],
    lines: [],
    totals: [],
    notice: lines.join("\n\n"),
    terms:
      "Customer PINs and account passwords must not be written on this document. Staff may only record unlock instructions needed for testing.",
  });
}

// ---------- Quote approval versions ----------

export async function recordQuoteVersionApproval(
  db: Db,
  actor: Actor | null,
  jobId: string,
  input: { method: string; customerName?: string; quoteId?: string },
) {
  const quote = input.quoteId
    ? await one(db, `SELECT * FROM quotes WHERE id = $1`, [input.quoteId])
    : await one(db, `SELECT * FROM quotes WHERE job_id = $1 AND status IN ('issued','approved') ORDER BY version DESC LIMIT 1`, [jobId]);
  if (!quote) throw new HttpError(409, "No issued quote to approve.");
  const lines = await many(db, `SELECT * FROM quote_lines WHERE quote_id = $1 ORDER BY position`, [str(quote.id)]);
  const fp = scopeFingerprint(quote, lines);
  await db.query(`UPDATE quote_version_approvals SET superseded = 1 WHERE job_id = $1 AND superseded = 0`, [jobId]);
  const approvalId = id();
  const at = nowIso();
  await db.query(
    `INSERT INTO quote_version_approvals(id, job_id, quote_id, quote_version, total_cents, scope_fingerprint, method, approved_at, actor_id, customer_name)
     VALUES ($1,$2,$3,$4,$5,$6,$7,$8,$9,$10)`,
    [
      approvalId,
      jobId,
      str(quote.id),
      num(quote.version),
      num(quote.total_cents),
      fp,
      input.method,
      at,
      actor?.id ?? null,
      input.customerName ?? "",
    ],
  );
  await db.query(
    `UPDATE jobs SET approved_quote_id = $2, approved_quote_version = $3, approved_scope_fingerprint = $4, approval_required = 0, updated_at = $5 WHERE id = $1`,
    [jobId, str(quote.id), num(quote.version), fp, at],
  );
  await db.query(`INSERT INTO job_events(id, job_id, at, actor_id, from_status, to_status, note) VALUES ($1,$2,$3,$4,(SELECT status FROM jobs WHERE id = $2),(SELECT status FROM jobs WHERE id = $2),$5)`, [
    id(),
    jobId,
    at,
    actor?.id ?? null,
    `Quote v${num(quote.version)} approved (${input.method}) · ${formatAud(num(quote.total_cents))}`,
  ]);
  return { approvalId, quoteId: str(quote.id), version: num(quote.version), fingerprint: fp };
}

export async function markApprovalRequiredIfChanged(db: Db, jobId: string, quoteId: string) {
  const job = await one(db, `SELECT * FROM jobs WHERE id = $1`, [jobId]);
  if (!job?.approved_scope_fingerprint) return { required: false };
  const quote = await one(db, `SELECT * FROM quotes WHERE id = $1`, [quoteId]);
  if (!quote) return { required: false };
  const lines = await many(db, `SELECT * FROM quote_lines WHERE quote_id = $1`, [quoteId]);
  const fp = scopeFingerprint(quote, lines);
  if (fp === str(job.approved_scope_fingerprint) && num(job.approved_quote_version) === num(quote.version)) {
    return { required: false };
  }
  await db.query(`UPDATE jobs SET approval_required = 1, updated_at = $2 WHERE id = $1`, [jobId, nowIso()]);
  await db.query(`INSERT INTO job_events(id, job_id, at, actor_id, from_status, to_status, note) VALUES ($1,$2,$3,NULL,(SELECT status FROM jobs WHERE id = $2),(SELECT status FROM jobs WHERE id = $2),$4)`, [
    id(),
    jobId,
    nowIso(),
    `Fresh customer approval required — quote price or scope changed (was v${num(job.approved_quote_version)}, now v${num(quote.version)}).`,
  ]);
  return { required: true, fingerprint: fp };
}

// ---------- Collection follow-ups ----------

export async function ensureCollectionFollowup(db: Db, jobId: string, readyOn?: string) {
  const today = brisbaneToday();
  const ready = readyOn ?? today;
  let followDays = 2;
  try {
    const { getShopFloorSettings } = await import("./shop-floor-pack.js");
    const floor = await getShopFloorSettings(db);
    followDays = floor.autoFollowUpEnabled ? floor.autoFollowUpAfterDays : 2;
  } catch {
    /* defaults */
  }
  const next = addBrisbaneDays(ready, followDays);
  const existing = await one(db, `SELECT * FROM collection_followups WHERE job_id = $1`, [jobId]);
  if (existing) {
    await db.query(
      `UPDATE collection_followups SET ready_on = COALESCE(ready_on, $2), next_follow_up_on = COALESCE(next_follow_up_on, $3), updated_at = $4 WHERE job_id = $1`,
      [jobId, ready, next, nowIso()],
    );
  } else {
    await db.query(
      `INSERT INTO collection_followups(id, job_id, ready_on, next_follow_up_on, updated_at) VALUES ($1,$2,$3,$4,$5)`,
      [id(), jobId, ready, next, nowIso()],
    );
  }
  await db.query(`UPDATE jobs SET ready_on = COALESCE(ready_on, $2), next_follow_up_on = COALESCE(next_follow_up_on, $3), updated_at = $4 WHERE id = $1`, [
    jobId,
    ready,
    next,
    nowIso(),
  ]);
}

function addBrisbaneDays(isoDay: string, days: number): string {
  const d = new Date(`${isoDay}T12:00:00+10:00`);
  d.setUTCDate(d.getUTCDate() + days);
  return new Intl.DateTimeFormat("en-CA", { timeZone: "Australia/Brisbane", year: "numeric", month: "2-digit", day: "2-digit" }).format(d);
}

export async function recordCollectionContact(
  db: Db,
  actor: Actor,
  jobId: string,
  kind: "sms" | "call" | "voicemail" | "email" | "in_person" | "other",
  note?: string,
) {
  const at = nowIso();
  await db.query(`INSERT INTO job_contacts(id, job_id, kind, note, at, actor_id) VALUES ($1,$2,$3,$4,$5,$6)`, [
    id(),
    jobId,
    kind,
    note ?? "",
    at,
    actor.id,
  ]);
  await ensureCollectionFollowup(db, jobId);
  const follow = await one(db, `SELECT * FROM collection_followups WHERE job_id = $1`, [jobId]);
  const attempts = num(follow?.contact_attempts) + 1;
  const next = addBrisbaneDays(brisbaneToday(), kind === "sms" ? 2 : 1);
  await db.query(
    `UPDATE collection_followups SET contact_attempts = $2, last_contact_at = $3, last_contact_kind = $4, next_follow_up_on = $5, updated_at = $3 WHERE job_id = $1`,
    [jobId, attempts, at, kind, next],
  );
  await db.query(`UPDATE jobs SET next_follow_up_on = $2, updated_at = $3 WHERE id = $1`, [jobId, next, at]);
  await db.query(`INSERT INTO job_events(id, job_id, at, actor_id, from_status, to_status, note) VALUES ($1,$2,$3,$4,(SELECT status FROM jobs WHERE id = $2),(SELECT status FROM jobs WHERE id = $2),$5)`, [
    id(),
    jobId,
    at,
    actor.id,
    `Collection contact: ${kind}${note ? ` — ${note}` : ""} · attempt ${attempts}`,
  ]);
  // Flag long-uncollected for owner review after 14 Brisbane days ready, never auto-dispose.
  const readyOn = str(follow?.ready_on || brisbaneToday());
  const ageDays = Math.floor((Date.parse(`${brisbaneToday()}T12:00:00+10:00`) - Date.parse(`${readyOn}T12:00:00+10:00`)) / 86400000);
  if (ageDays >= 14) {
    await db.query(`UPDATE collection_followups SET owner_flagged = 1, updated_at = $2 WHERE job_id = $1`, [jobId, at]);
  }
  return { attempts, nextFollowUpOn: next, ownerFlagged: ageDays >= 14, ageDays };
}

export async function ownerCollectionDecision(db: Db, actor: Actor, jobId: string, decision: string) {
  assertCan(actor, "reports.view");
  if (!decision.trim()) throw new HttpError(400, "Enter the owner decision note.");
  const at = nowIso();
  await ensureCollectionFollowup(db, jobId);
  await db.query(
    `UPDATE collection_followups SET owner_flagged = 1, owner_decision = $2, owner_decision_at = $3, updated_at = $3 WHERE job_id = $1`,
    [jobId, decision.trim(), at],
  );
  await db.query(`INSERT INTO job_events(id, job_id, at, actor_id, from_status, to_status, note) VALUES ($1,$2,$3,$4,(SELECT status FROM jobs WHERE id = $2),(SELECT status FROM jobs WHERE id = $2),$5)`, [
    id(),
    jobId,
    at,
    actor.id,
    `Owner collection review (no automatic ownership transfer): ${decision.trim()}`,
  ]);
  await audit(db, actor.id, "collection.owner.decision", "job", jobId, { decision: decision.trim() });
  return { ok: true };
}

export async function collectionQueue(db: Db) {
  const today = brisbaneToday();
  const jobs = await many(
    db,
    `SELECT j.*, c.name AS customer_name, c.phone AS customer_phone,
            f.ready_on AS follow_ready_on, f.next_follow_up_on AS follow_next, f.contact_attempts, f.last_contact_at, f.last_contact_kind,
            f.owner_flagged, f.owner_decision
     FROM jobs j
     JOIN customers c ON c.id = j.customer_id
     LEFT JOIN collection_followups f ON f.job_id = j.id
     WHERE j.status = 'ready_for_pickup'
     ORDER BY COALESCE(f.ready_on, j.ready_on, j.updated_at)`,
  );
  return {
    today,
    timezone: "Australia/Brisbane",
    jobs: jobs.map((j) => {
      const readyOn = str(j.follow_ready_on || j.ready_on || "").slice(0, 10);
      const ageDays = readyOn
        ? Math.floor((Date.parse(`${today}T12:00:00+10:00`) - Date.parse(`${readyOn}T12:00:00+10:00`)) / 86400000)
        : 0;
      return {
        id: str(j.id),
        number: str(j.number),
        customerName: str(j.customer_name),
        customerPhone: str(j.customer_phone),
        device: `${str(j.brand)} ${str(j.model)}`.trim(),
        readyOn: readyOn || null,
        nextFollowUpOn: str(j.follow_next || j.next_follow_up_on || "") || null,
        contactAttempts: num(j.contact_attempts),
        lastContactAt: str(j.last_contact_at || "") || null,
        lastContactKind: str(j.last_contact_kind || "") || null,
        ownerFlagged: num(j.owner_flagged) === 1 || ageDays >= 14,
        ownerDecision: str(j.owner_decision || "") || null,
        ageDays,
        titleLine: `${str(j.number)} · ${str(j.customer_name)}`,
        metaLine: [
          `${str(j.brand)} ${str(j.model)}`.trim(),
          readyOn ? `Ready ${readyOn}` : null,
          `Attempts ${num(j.contact_attempts)}`,
          ageDays >= 14 ? "Owner review" : null,
        ]
          .filter(Boolean)
          .join(" · "),
      };
    }),
  };
}

// ---------- Refurbished stock ----------

function scrubSeller<T extends Record<string, unknown>>(unit: T, role: Role): T {
  if (can(role, "refurb.seller.view")) return unit;
  return {
    ...unit,
    seller_name: "",
    seller_phone: "",
    seller_notes: "",
    sellerHidden: true,
  };
}

/** After an existing job_contacts insert (e.g. SMS via pickup), refresh collection meta without duplicating the contact row. */
export async function syncCollectionContactMeta(
  db: Db,
  jobId: string,
  kind: string,
) {
  const at = nowIso();
  await ensureCollectionFollowup(db, jobId);
  const follow = await one(db, `SELECT * FROM collection_followups WHERE job_id = $1`, [jobId]);
  const attempts = num(follow?.contact_attempts) + 1;
  const next = addBrisbaneDays(brisbaneToday(), kind === "sms" ? 2 : 1);
  await db.query(
    `UPDATE collection_followups SET contact_attempts = $2, last_contact_at = $3, last_contact_kind = $4, next_follow_up_on = $5, updated_at = $3 WHERE job_id = $1`,
    [jobId, attempts, at, kind, next],
  );
  await db.query(`UPDATE jobs SET next_follow_up_on = $2, updated_at = $3 WHERE id = $1`, [jobId, next, at]);
  const readyOn = str(follow?.ready_on || brisbaneToday());
  const ageDays = Math.floor((Date.parse(`${brisbaneToday()}T12:00:00+10:00`) - Date.parse(`${readyOn}T12:00:00+10:00`)) / 86400000);
  if (ageDays >= 14) {
    await db.query(`UPDATE collection_followups SET owner_flagged = 1, updated_at = $2 WHERE job_id = $1`, [jobId, at]);
  }
  return { attempts, nextFollowUpOn: next, ownerFlagged: ageDays >= 14, ageDays };
}

export function unitSaleBlocked(unit: Record<string, unknown>, rules: RefurbRulesSettings, qc: Record<string, unknown>[]) {
  const reasons: string[] = [];
  const status = normalizeRefurbStatus(str(unit.status));
  if (status === "sold") reasons.push("Already sold.");
  if (status === "parts_only") reasons.push("Marked parts only.");
  if (status === "returned") reasons.push("In return review — complete review before listing.");
  if (status !== "ready_for_sale" && status !== "sold") {
    // ready check done by caller for listing
  }
  if (rules.requireOwnershipEvidence && !str(unit.ownership_evidence).trim()) reasons.push("Ownership evidence missing.");
  if (rules.requireImeiCheck && !str(unit.imei_check_result).trim()) reasons.push("IMEI check not recorded.");
  if (rules.requireAccountUnlockClear) {
    const lock = str(unit.account_lock_status).toLowerCase();
    if (!lock || lock.includes("locked") || lock.includes("find my") || lock === "unknown") {
      if (lock !== "clear" && lock !== "unlocked" && lock !== "none") reasons.push("Account lock / Activation Lock not clear.");
    }
  }
  if (rules.requireWipeVerified && num(unit.wipe_verified) !== 1) reasons.push("Secure wipe not verified.");
  if (unit.hold_until && str(unit.hold_until) > brisbaneToday()) reasons.push(`Acquisition hold until ${str(unit.hold_until)}.`);
  if (rules.blockSaleUntilQcPass) {
    for (const item of qc) {
      if (num(item.blocks_sale) === 1 && str(item.result) !== "pass" && str(item.result) !== "na") {
        reasons.push(`QC blocking: ${str((item as { label?: string }).label || "check")} = ${str(item.result)}`);
      }
    }
  }
  return reasons;
}

export async function createRefurbUnit(
  db: Db,
  actor: Actor,
  input: {
    brand?: string;
    model: string;
    storage?: string;
    colour?: string;
    condition?: string;
    purchaseCents: number;
    imei?: string;
    serialNumber?: string;
    acquisitionSource?: string;
    acquiredOn?: string;
    proofOfPurchase?: string;
    sellerName?: string;
    sellerPhone?: string;
    sellerNotes?: string;
  },
) {
  assertCan(actor, "stock.adjust");
  if ((input.sellerName || input.sellerPhone || input.sellerNotes) && !permits(actor, "refurb.seller.view")) {
    throw new HttpError(403, "Seller details are restricted to owner/admin.");
  }
  const imei = (input.imei ?? "").trim();
  if (imei) {
    const dup = await one(
      db,
      `SELECT id, stock_code FROM refurbished_units WHERE imei = $1 AND status NOT IN ('sold','parts_only')`,
      [imei],
    );
    if (dup) throw new HttpError(409, `Active stock already uses that IMEI (${str(dup.stock_code)}).`);
  }
  const unitId = id();
  const stockCode = await nextRefurbStockCode(db);
  const barcode = `RFB-${stockCode}`;
  const at = nowIso();
  const rules = await getRefurbRules(db);
  const acquiredOn = (input.acquiredOn || brisbaneToday()).slice(0, 10);
  let holdUntil: string | null = null;
  let holdReason = "";
  if (rules.acquisitionHoldDays > 0) {
    holdUntil = addBrisbaneDays(acquiredOn, rules.acquisitionHoldDays);
    holdReason = `Acquisition hold (${rules.acquisitionHoldDays} days) — OWNER CONFIGURED`;
  }
  await db.query(
    `INSERT INTO refurbished_units(
      id, brand, model, storage, colour, condition, purchase_cents, status, created_at, updated_at,
      imei, serial_number, stock_code, barcode, acquisition_source, acquired_on, proof_of_purchase,
      seller_name, seller_phone, seller_notes, hold_until, hold_reason
    ) VALUES ($1,$2,$3,$4,$5,$6,$7,'acquired',$8,$8,$9,$10,$11,$12,$13,$14,$15,$16,$17,$18,$19,$20)`,
    [
      unitId,
      (input.brand ?? "").trim(),
      input.model.trim(),
      input.storage ?? "",
      input.colour ?? "",
      input.condition ?? "",
      input.purchaseCents,
      at,
      imei,
      (input.serialNumber ?? "").trim(),
      stockCode,
      barcode,
      (input.acquisitionSource ?? "").trim(),
      acquiredOn,
      (input.proofOfPurchase ?? "").trim(),
      (input.sellerName ?? "").trim(),
      (input.sellerPhone ?? "").trim(),
      (input.sellerNotes ?? "").trim(),
      holdUntil,
      holdReason,
    ],
  );
  await db.query(`INSERT INTO refurb_status_events(id, unit_id, from_status, to_status, note, actor_id, at) VALUES ($1,$2,NULL,'acquired',$3,$4,$5)`, [
    id(),
    unitId,
    holdReason || "Acquired",
    actor.id,
    at,
  ]);
  // Seed QC rows
  for (const check of DEFAULT_QC_CHECKS) {
    await db.query(
      `INSERT INTO refurb_qc_items(id, unit_id, check_key, label, result, blocks_sale, at) VALUES ($1,$2,$3,$4,'pending',$5,$6)
       ON CONFLICT (unit_id, check_key) DO NOTHING`,
      [id(), unitId, check.key, check.label, check.blocksSale ? 1 : 0, at],
    );
  }
  await audit(db, actor.id, "refurb.create", "refurbished", unitId, { stockCode, imei: imei ? "set" : "" });
  return { id: unitId, stockCode, barcode };
}

export async function getRefurbUnit(db: Db, actor: Actor, unitId: string) {
  const unit = await one(db, `SELECT * FROM refurbished_units WHERE id = $1`, [unitId]);
  if (!unit) throw new HttpError(404, "Refurbished unit not found.");
  const parts = await many(db, `SELECT * FROM refurb_parts WHERE unit_id = $1`, [unitId]);
  const tests = await many(db, `SELECT * FROM refurb_tests WHERE unit_id = $1 ORDER BY at`, [unitId]);
  const qc = await many(db, `SELECT * FROM refurb_qc_items WHERE unit_id = $1 ORDER BY label`, [unitId]);
  const events = await many(db, `SELECT * FROM refurb_status_events WHERE unit_id = $1 ORDER BY at`, [unitId]);
  const returns = await many(db, `SELECT * FROM refurb_returns WHERE unit_id = $1 ORDER BY created_at DESC`, [unitId]);
  const rules = await getRefurbRules(db);
  const partCost = parts.reduce((s, r) => s + num(r.cost_cents), 0);
  const costs = {
    purchaseCents: num(unit.purchase_cents),
    partsCents: partCost,
    labourCents: num(unit.labour_cost_cents),
    packagingCents: num(unit.packaging_cost_cents),
    postageCents: num(unit.postage_cost_cents),
    feesCents: num(unit.fee_cost_cents),
    otherCents: num(unit.other_cost_cents),
  };
  const directCost =
    costs.purchaseCents + costs.partsCents + costs.packagingCents + costs.postageCents + costs.feesCents + costs.otherCents;
  const cashMargin = unit.sale_cents == null ? null : num(unit.sale_cents) - directCost;
  const afterLabour = cashMargin == null ? null : cashMargin - costs.labourCents;
  const blockReasons = unitSaleBlocked(unit, rules, qc);
  return {
    unit: scrubSeller(
      {
        ...unit,
        status: normalizeRefurbStatus(str(unit.status)),
        estimatedReturnAllowanceCents: num(unit.estimated_return_allowance_cents),
      },
      actor.role,
    ),
    parts,
    tests,
    qc,
    events,
    returns,
    costs,
    directCostCents: directCost,
    cashMarginCents: cashMargin,
    marginAfterLabourCents: afterLabour,
    saleBlockReasons: blockReasons,
    canListForSale: blockReasons.length === 0 && normalizeRefurbStatus(str(unit.status)) !== "sold",
  };
}

export async function listRefurbUnits(db: Db, actor: Actor, status?: string) {
  const rows = status
    ? await many(db, `SELECT * FROM refurbished_units WHERE status = $1 OR status = $2 ORDER BY created_at DESC`, [
        status,
        status === "ready_for_sale" ? "listed" : status === "acquired" ? "purchased" : status,
      ])
    : await many(db, `SELECT * FROM refurbished_units ORDER BY created_at DESC`);
  const rules = await getRefurbRules(db);
  const result = [];
  for (const unit of rows) {
    const parts = await many(db, `SELECT cost_cents FROM refurb_parts WHERE unit_id = $1`, [str(unit.id)]);
    const qc = await many(db, `SELECT result, blocks_sale, label FROM refurb_qc_items WHERE unit_id = $1`, [str(unit.id)]);
    const partCost = parts.reduce((s, r) => s + num(r.cost_cents), 0);
    const direct =
      num(unit.purchase_cents) +
      partCost +
      num(unit.packaging_cost_cents) +
      num(unit.postage_cost_cents) +
      num(unit.fee_cost_cents) +
      num(unit.other_cost_cents);
    const cash = unit.sale_cents == null ? null : num(unit.sale_cents) - direct;
    result.push({
      ...scrubSeller({ ...unit, status: normalizeRefurbStatus(str(unit.status)) }, actor.role),
      partCostCents: partCost,
      directCostCents: direct,
      cashMarginCents: cash,
      marginAfterLabourCents: cash == null ? null : cash - num(unit.labour_cost_cents),
      saleBlockReasons: unitSaleBlocked(unit, rules, qc),
    });
  }
  return { units: result, rules };
}

export async function patchRefurbUnit(db: Db, actor: Actor, unitId: string, body: Record<string, unknown>) {
  const unit = await one(db, `SELECT * FROM refurbished_units WHERE id = $1 FOR UPDATE`, [unitId]);
  if (!unit) throw new HttpError(404, "Refurbished unit not found.");
  const at = nowIso();

  if (body.sellerName != null || body.sellerPhone != null || body.sellerNotes != null) {
    if (!permits(actor, "refurb.seller.view")) {
      throw new HttpError(403, "Seller details are restricted.");
    }
  }

  if (typeof body.imei === "string" && body.imei.trim()) {
    const dup = await one(
      db,
      `SELECT id, stock_code FROM refurbished_units WHERE imei = $1 AND id <> $2 AND status NOT IN ('sold','parts_only')`,
      [body.imei.trim(), unitId],
    );
    if (dup) throw new HttpError(409, `Active stock already uses that IMEI (${str(dup.stock_code)}).`);
  }

  const fields: [string, unknown][] = [];
  const map: Record<string, string> = {
    brand: "brand",
    model: "model",
    storage: "storage",
    colour: "colour",
    condition: "condition",
    listCents: "list_cents",
    saleCents: "sale_cents",
    warrantyDays: "warranty_days",
    imei: "imei",
    serialNumber: "serial_number",
    acquisitionSource: "acquisition_source",
    acquiredOn: "acquired_on",
    proofOfPurchase: "proof_of_purchase",
    sellerName: "seller_name",
    sellerPhone: "seller_phone",
    sellerNotes: "seller_notes",
    ownershipEvidence: "ownership_evidence",
    imeiCheckResult: "imei_check_result",
    accountLockStatus: "account_lock_status",
    holdUntil: "hold_until",
    holdReason: "hold_reason",
    cosmeticGrade: "cosmetic_grade",
    knownFaults: "known_faults",
    includedAccessories: "included_accessories",
    batteryHealthPct: "battery_health_pct",
    listingText: "listing_text",
    packagingInsert: "packaging_insert",
    packagingCostCents: "packaging_cost_cents",
    labourCostCents: "labour_cost_cents",
    postageCostCents: "postage_cost_cents",
    feeCostCents: "fee_cost_cents",
    otherCostCents: "other_cost_cents",
    estimatedReturnAllowanceCents: "estimated_return_allowance_cents",
    purchaseCents: "purchase_cents",
  };
  for (const [key, col] of Object.entries(map)) {
    if (body[key] !== undefined) fields.push([col, body[key]]);
  }
  if (body.wipeVerified === true) {
    fields.push(["wipe_verified", 1], ["wipe_verified_by", actor.id], ["wipe_verified_at", at]);
  } else if (body.wipeVerified === false) {
    fields.push(["wipe_verified", 0]);
  }
  if (body.ownershipEvidence != null) {
    fields.push(["ownership_checked_by", actor.id], ["ownership_checked_at", at]);
  }
  if (body.imeiCheckResult != null) {
    fields.push(["imei_checked_by", actor.id], ["imei_checked_at", at]);
  }
  if (body.accountLockStatus != null) {
    fields.push(["account_lock_checked_by", actor.id], ["account_lock_checked_at", at]);
  }
  if (typeof body.packagingInsert === "string") {
    const rules = await getRefurbRules(db);
    const insert = body.packagingInsert.trim().toLowerCase();
    if (insert === "standard" && body.packagingCostCents == null) fields.push(["packaging_cost_cents", rules.packagingStandardCents]);
    if (insert === "large" && body.packagingCostCents == null) fields.push(["packaging_cost_cents", rules.packagingLargeCents]);
  }

  for (const [col, val] of fields) {
    await db.query(`UPDATE refurbished_units SET ${col} = $2, updated_at = $3 WHERE id = $1`, [unitId, val, at]);
  }

  if (typeof body.status === "string") {
    await transitionRefurbStatus(db, actor, unitId, body.status, str(body.statusNote || ""));
  }

  if (body.part && typeof body.part === "object") {
    const part = body.part as { description: string; costCents: number; partId?: string | null; consume?: boolean };
    await db.query(`INSERT INTO refurb_parts(id, unit_id, part_id, description, cost_cents) VALUES ($1,$2,$3,$4,$5)`, [
      id(),
      unitId,
      part.partId ?? null,
      part.description,
      part.costCents,
    ]);
    if (part.partId && part.consume) {
      await bumpPartOnHand(db, part.partId, -1, `Refurb use ${str(unit.stock_code)}`, actor.id);
    }
  }

  if (body.test && typeof body.test === "object") {
    const test = body.test as { label: string; result: string; notes?: string };
    await db.query(`INSERT INTO refurb_tests(id, unit_id, label, result, notes, at) VALUES ($1,$2,$3,$4,$5,$6)`, [
      id(),
      unitId,
      test.label,
      test.result,
      test.notes ?? "",
      at,
    ]);
  }

  if (body.qc && typeof body.qc === "object") {
    const qc = body.qc as { key: string; result: string; reason?: string };
    if (!["pass", "fail", "na", "unable"].includes(qc.result)) throw new HttpError(400, "QC result must be pass, fail, na, or unable.");
    if ((qc.result === "fail" || qc.result === "unable") && !str(qc.reason || "").trim()) {
      throw new HttpError(400, "Record a reason for failed or untestable QC items.");
    }
    const existing = await one(db, `SELECT * FROM refurb_qc_items WHERE unit_id = $1 AND check_key = $2`, [unitId, qc.key]);
    if (existing) {
      await db.query(`UPDATE refurb_qc_items SET result = $3, reason = $4, actor_id = $5, at = $6 WHERE unit_id = $1 AND check_key = $2`, [
        unitId,
        qc.key,
        qc.result,
        qc.reason ?? "",
        actor.id,
        at,
      ]);
    } else {
      const def = DEFAULT_QC_CHECKS.find((c) => c.key === qc.key);
      await db.query(
        `INSERT INTO refurb_qc_items(id, unit_id, check_key, label, result, reason, blocks_sale, actor_id, at)
         VALUES ($1,$2,$3,$4,$5,$6,$7,$8,$9)`,
        [id(), unitId, qc.key, def?.label ?? qc.key, qc.result, qc.reason ?? "", def?.blocksSale ? 1 : 0, actor.id, at],
      );
    }
  }

  if (body.generateListing) {
    const fresh = await one(db, `SELECT * FROM refurbished_units WHERE id = $1`, [unitId]);
    const listing = buildListingText(fresh!);
    await db.query(`UPDATE refurbished_units SET listing_text = $2, updated_at = $3 WHERE id = $1`, [unitId, listing, at]);
  }

  return getRefurbUnit(db, actor, unitId);
}

function buildListingText(unit: Record<string, unknown>): string {
  const title = [str(unit.brand), str(unit.model), str(unit.storage), str(unit.colour)].filter(Boolean).join(" ");
  const bits = [
    title,
    str(unit.condition) ? `Condition: ${str(unit.condition)}` : "",
    str(unit.cosmetic_grade) ? `Grade: ${str(unit.cosmetic_grade)}` : "",
    unit.battery_health_pct != null ? `Battery health: ${num(unit.battery_health_pct)}%` : "",
    str(unit.included_accessories) ? `Includes: ${str(unit.included_accessories)}` : "",
    str(unit.known_faults) ? `Known faults: ${str(unit.known_faults)}` : "No known functional faults disclosed.",
    "Sold by TechBench NQ, Townsville. Australian Consumer Law rights apply.",
  ];
  return bits.filter(Boolean).join("\n");
}

export async function transitionRefurbStatus(db: Db, actor: Actor, unitId: string, toRaw: string, note: string) {
  const unit = await one(db, `SELECT * FROM refurbished_units WHERE id = $1 FOR UPDATE`, [unitId]);
  if (!unit) throw new HttpError(404, "Refurbished unit not found.");
  let to = normalizeRefurbStatus(toRaw === "purchased" ? "acquired" : toRaw === "listed" ? "ready_for_sale" : toRaw === "testing" ? "quality_check" : toRaw);
  if (!REFURB_STATUSES.includes(to)) throw new HttpError(400, "Unknown refurbished status.");
  const from = normalizeRefurbStatus(str(unit.status));
  if (from === to) return { ok: true, status: to };

  const rules = await getRefurbRules(db);
  const qc = await many(db, `SELECT * FROM refurb_qc_items WHERE unit_id = $1`, [unitId]);

  if (to === "ready_for_sale") {
    if (from === "returned") {
      throw new HttpError(409, "Returned phones stay in review until checks are re-done and status moves through Quality Check.");
    }
    if (from === "sold") {
      throw new HttpError(409, "Sold units cannot be listed again without a return/review.");
    }
    const reasons = unitSaleBlocked({ ...unit, status: "quality_check" }, rules, qc);
    const filtered = reasons.filter((r) => !r.startsWith("Already") && !r.includes("parts only") && !r.includes("return review"));
    if (filtered.length) throw new HttpError(409, `Cannot list for sale: ${filtered.join(" ")}`);
  }
  if (to === "sold") {
    throw new HttpError(409, "Mark sold through POS payment so the exact unit links to the sale.");
  }

  const at = nowIso();
  await db.query(`UPDATE refurbished_units SET status = $2, updated_at = $3, sold_at = CASE WHEN $2 = 'sold' THEN $3 ELSE sold_at END WHERE id = $1`, [
    unitId,
    to,
    at,
  ]);
  await db.query(`INSERT INTO refurb_status_events(id, unit_id, from_status, to_status, note, actor_id, at) VALUES ($1,$2,$3,$4,$5,$6,$7)`, [
    id(),
    unitId,
    from,
    to,
    note,
    actor.id,
    at,
  ]);
  await audit(db, actor.id, "refurb.status", "refurbished", unitId, { from, to });
  return { ok: true, status: to };
}

export async function ensureRefurbPartForSale(db: Db, actor: Actor, unitId: string) {
  assertCan(actor, "stock.adjust");
  const detail = await getRefurbUnit(db, actor, unitId);
  const unit = detail.unit as Record<string, unknown>;
  if (normalizeRefurbStatus(str(unit.status)) !== "ready_for_sale") {
    throw new HttpError(409, "Unit must be Ready for Sale before creating a POS SKU.");
  }
  if (detail.saleBlockReasons.length) throw new HttpError(409, detail.saleBlockReasons.join(" "));
  if (unit.part_id) {
    return { partId: str(unit.part_id), barcode: str(unit.barcode), stockCode: str(unit.stock_code) };
  }
  const partId = id();
  const name = [str(unit.brand), str(unit.model), str(unit.storage), str(unit.colour), str(unit.stock_code)].filter(Boolean).join(" ");
  const sell = num(unit.list_cents) || num(unit.purchase_cents);
  await db.query(
    `INSERT INTO parts(id, sku, barcode, name, models, bin, cost_cents, manual_sell_cents, on_hand, reserved, reorder_point, gst_treatment, active)
     VALUES ($1,$2,$3,$4,$5,'REFURB',$6,$7,1,0,0,'inclusive',1)`,
    [
      partId,
      str(unit.stock_code),
      str(unit.barcode),
      name || str(unit.stock_code),
      [str(unit.brand), str(unit.model)].filter(Boolean).join(" "),
      num(unit.purchase_cents),
      sell,
    ],
  );
  await db.query(`UPDATE refurbished_units SET part_id = $2, updated_at = $3 WHERE id = $1`, [unitId, partId, nowIso()]);
  return { partId, barcode: str(unit.barcode), stockCode: str(unit.stock_code) };
}

/** After POS payment confirms, mark linked refurbished units sold (idempotent). */
export async function markRefurbSoldForSale(db: Db, saleId: string, actorId: string | null) {
  const lines = await many(db, `SELECT * FROM pos_lines WHERE sale_id = $1 AND part_id IS NOT NULL`, [saleId]);
  for (const line of lines) {
    const unit = await one(db, `SELECT * FROM refurbished_units WHERE part_id = $1 FOR UPDATE`, [str(line.part_id)]);
    if (!unit) continue;
    if (normalizeRefurbStatus(str(unit.status)) === "sold" && str(unit.sale_id) === saleId) continue;
    if (normalizeRefurbStatus(str(unit.status)) === "sold" && str(unit.sale_id) && str(unit.sale_id) !== saleId) {
      throw new HttpError(409, `Refurbished unit ${str(unit.stock_code)} was already sold on another sale.`);
    }
    const at = nowIso();
    const saleCents = num(line.unit_cents) * num(line.qty);
    await db.query(
      `UPDATE refurbished_units SET status = 'sold', sale_id = $2, sale_cents = $3, sold_at = $4, updated_at = $4 WHERE id = $1`,
      [str(unit.id), saleId, saleCents, at],
    );
    await db.query(`INSERT INTO refurb_status_events(id, unit_id, from_status, to_status, note, actor_id, at) VALUES ($1,$2,$3,'sold',$4,$5,$6)`, [
      id(),
      str(unit.id),
      str(unit.status),
      `POS sale ${saleId}`,
      actorId,
      at,
    ]);
  }
}

export async function createRefurbReturn(
  db: Db,
  actor: Actor,
  unitId: string,
  input: { reason: string; faultNotes?: string; refundCents?: number },
) {
  assertCan(actor, "refunds.manage");
  const unit = await one(db, `SELECT * FROM refurbished_units WHERE id = $1 FOR UPDATE`, [unitId]);
  if (!unit) throw new HttpError(404, "Unit not found.");
  if (normalizeRefurbStatus(str(unit.status)) !== "sold") throw new HttpError(409, "Only sold units can be returned into review.");
  const at = nowIso();
  const returnId = id();
  await db.query(
    `INSERT INTO refurb_returns(id, unit_id, sale_id, reason, fault_notes, refund_cents, resolution, created_at, actor_id)
     VALUES ($1,$2,$3,$4,$5,$6,'review',$7,$8)`,
    [returnId, unitId, unit.sale_id ?? null, input.reason, input.faultNotes ?? "", input.refundCents ?? 0, at, actor.id],
  );
  await db.query(
    `UPDATE refurbished_units SET status = 'returned', returned_sale_id = sale_id, sale_id = NULL, updated_at = $2 WHERE id = $1`,
    [unitId, at],
  );
  await db.query(`INSERT INTO refurb_status_events(id, unit_id, from_status, to_status, note, actor_id, at) VALUES ($1,$2,'sold','returned',$3,$4,$5)`, [
    id(),
    unitId,
    input.reason,
    actor.id,
    at,
  ]);
  // Put linked part back on hand for review (not ready for POS until status advances)
  if (unit.part_id) {
    await bumpPartOnHand(db, str(unit.part_id), 1, `Refurb return ${str(unit.stock_code)}`, actor.id);
  }
  await audit(db, actor.id, "refurb.return", "refurbished", unitId, { returnId });
  return { returnId };
}

export async function deviceCardPdf(db: Db, actor: Actor, unitId: string) {
  const detail = await getRefurbUnit(db, actor, unitId);
  const u = detail.unit as Record<string, unknown>;
  const templates = await getNoticeTemplates(db);
  const qcLines = detail.qc.map((q) => `${str(q.label)}: ${str(q.result)}${str(q.reason) ? ` (${str(q.reason)})` : ""}`).join("\n");
  const deviceBody = [
    [str(u.brand), str(u.model), str(u.storage), str(u.colour)].filter(Boolean).join(" "),
    `Grade: ${str(u.cosmetic_grade) || "—"}`,
    `Condition: ${str(u.condition) || "—"}`,
    u.battery_health_pct != null ? `Battery health: ${num(u.battery_health_pct)}%` : null,
    str(u.included_accessories) ? `Includes: ${str(u.included_accessories)}` : null,
    str(u.known_faults) ? `Known faults: ${str(u.known_faults)}` : "No known faults listed.",
    `Packaging insert: ${str(u.packaging_insert) || "—"}`,
  ]
    .filter(Boolean)
    .join("\n");
  return documentPdf({
    shopName: "TechBench NQ",
    title: "Device card",
    subtitle: `${str(u.stock_code)} · Townsville · AUD`,
    meta: [`Stock ${str(u.stock_code)}`, `Barcode ${str(u.barcode)}`, "IMEI omitted from customer card"],
    lines: [],
    totals: u.list_cents != null ? [{ label: "List price", cents: num(u.list_cents) }] : [],
    notice: `${deviceBody}\n\nQuality checks\n${qcLines || "No QC recorded."}`,
    terms: `${templates.warrantyText}\n\n${templates.aclWarrantyNote}`,
    warrantyText: templates.warrantyText,
  });
}

export async function refurbDashboard(db: Db, actor: Actor) {
  assertCan(actor, "reports.view");
  const units = (await listRefurbUnits(db, actor)).units;
  const awaitingChecks = units.filter((u) => ["acquired", "checks_hold"].includes(str(u.status))).length;
  const ready = units.filter((u) => str(u.status) === "ready_for_sale").length;
  const repairing = units.filter((u) => ["repairing", "quality_check"].includes(str(u.status))).length;
  const returned = units.filter((u) => str(u.status) === "returned").length;
  const unsold = units.filter((u) => !["sold", "parts_only"].includes(str(u.status)));
  const cashTied = unsold.reduce((s, u) => s + num(u.directCostCents), 0);
  const sold = units.filter((u) => str(u.status) === "sold" && u.cashMarginCents != null);
  const profit = sold.reduce((s, u) => s + num(u.cashMarginCents), 0);
  const profitAfterLabour = sold.reduce((s, u) => s + num(u.marginAfterLabourCents), 0);
  const today = brisbaneToday();
  const ages = unsold
    .map((u) => {
      const row = u as Record<string, unknown>;
      const acquired = str(row.acquired_on || row.created_at).slice(0, 10);
      if (!acquired) return 0;
      return Math.max(0, Math.floor((Date.parse(`${today}T12:00:00+10:00`) - Date.parse(`${acquired}T12:00:00+10:00`)) / 86400000));
    })
    .filter((n) => n >= 0);
  const avgDays = ages.length ? Math.round(ages.reduce((a, b) => a + b, 0) / ages.length) : 0;
  const bandCounts = { "0-30": 0, "31-60": 0, "61-90": 0, "90+": 0 };
  for (const age of ages) {
    if (age <= 30) bandCounts["0-30"] += 1;
    else if (age <= 60) bandCounts["31-60"] += 1;
    else if (age <= 90) bandCounts["61-90"] += 1;
    else bandCounts["90+"] += 1;
  }
  const pricing = await setting(db, "pricing", { gstRegistered: true });
  return {
    timezone: "Australia/Brisbane",
    currency: "AUD",
    gstRegistered: !!pricing.gstRegistered,
    awaitingChecks,
    repairing,
    readyToSell: ready,
    inReturnReview: returned,
    unsoldCount: unsold.length,
    averageDaysInStock: avgDays,
    ageBands: bandCounts,
    cashTiedUpCents: cashTied,
    actualProfitCents: profit,
    actualProfitAfterLabourCents: profitAfterLabour,
    soldCount: sold.length,
    ownerSetupNotes: (await getRefurbRules(db)).ownerSetupNotes,
  };
}

export async function refurbLabelPdf(db: Db, unitId: string) {
  const unit = await one(db, `SELECT * FROM refurbished_units WHERE id = $1`, [unitId]);
  if (!unit) throw new HttpError(404, "Unit not found.");
  const code = str(unit.barcode) || str(unit.stock_code) || str(unit.id).slice(0, 12);
  return labelPdf({
    ...LABEL_REFURB,
    title: str(unit.stock_code) || str(unit.id).slice(0, 8),
    code,
    lines: [
      [str(unit.brand), str(unit.model)].filter(Boolean).join(" "),
      [str(unit.storage), str(unit.colour)].filter(Boolean).join(" · "),
    ],
  });
}

/** Extend createJob intake fields via ALTER columns already present. */
export const intakeJobFieldsZod = z.object({
  powersOn: z.enum(["yes", "no", "unable"]).optional(),
  unableToTestReason: z.string().max(500).optional(),
  accessInstructions: z.string().max(500).optional(),
});

export function sanitizeAccessInstructions(raw: string | undefined): string {
  if (!raw) return "";
  const text = raw.trim();
  // Soft guard: reject obvious PIN/password dumps in notes.
  if (/\b(pin|password|passcode|pwd)\s*[:=]\s*\d{4,}/i.test(text)) {
    throw new HttpError(400, "Do not store customer PINs or passwords. Record only unlock instructions staff need for testing.");
  }
  return text.slice(0, 500);
}
