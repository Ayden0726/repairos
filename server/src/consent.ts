/**
 * Workshop OS 3.1 — customer repair consent, terms templates, and warnings.
 */
import { createHash, randomBytes } from "node:crypto";
import type { Db, Row } from "./db.js";
import {
  HttpError,
  assertCan,
  audit,
  id,
  many,
  nowIso,
  num,
  one,
  sha256,
  str,
  type Actor,
} from "./util.js";

export type ConsentType =
  | "intake"
  | "diagnostic"
  | "repair_authorisation"
  | "revised_scope"
  | "additional_charges"
  | "collection"
  | "custom";

export type ConsentMethod = "square_terminal" | "qr_web" | "local_pad" | "customer_display";

export type ConsentStatus =
  | "draft"
  | "pending"
  | "signed"
  | "declined"
  | "cancelled"
  | "expired"
  | "revoked";

export async function ensureConsentSchema(db: Db): Promise<void> {
  await db.exec(`
    CREATE TABLE IF NOT EXISTS consent_terms_templates (
      id TEXT PRIMARY KEY,
      kind TEXT NOT NULL,
      title TEXT NOT NULL,
      body TEXT NOT NULL,
      status TEXT NOT NULL DEFAULT 'draft',
      version INTEGER NOT NULL DEFAULT 1,
      legal_review_note TEXT NOT NULL DEFAULT '',
      created_at TEXT NOT NULL,
      published_at TEXT,
      archived_at TEXT
    )
  `);
  await db.exec(`
    CREATE TABLE IF NOT EXISTS consent_warning_templates (
      id TEXT PRIMARY KEY,
      title TEXT NOT NULL,
      description TEXT NOT NULL,
      short_description TEXT NOT NULL DEFAULT '',
      device_categories_json TEXT NOT NULL DEFAULT '[]',
      repair_services_json TEXT NOT NULL DEFAULT '[]',
      condition_flags_json TEXT NOT NULL DEFAULT '[]',
      mandatory INTEGER NOT NULL DEFAULT 1,
      require_ack INTEGER NOT NULL DEFAULT 1,
      display_order INTEGER NOT NULL DEFAULT 100,
      active INTEGER NOT NULL DEFAULT 1,
      version INTEGER NOT NULL DEFAULT 1,
      created_at TEXT NOT NULL,
      updated_at TEXT NOT NULL
    )
  `);
  await db.exec(`
    CREATE TABLE IF NOT EXISTS consent_requests (
      id TEXT PRIMARY KEY,
      job_id TEXT NOT NULL,
      customer_id TEXT,
      quote_id TEXT,
      consent_type TEXT NOT NULL,
      status TEXT NOT NULL DEFAULT 'pending',
      method TEXT,
      terms_template_id TEXT,
      terms_version INTEGER,
      terms_body TEXT NOT NULL DEFAULT '',
      warnings_json TEXT NOT NULL DEFAULT '[]',
      document_json TEXT NOT NULL DEFAULT '{}',
      document_hash TEXT,
      signature_image TEXT,
      signer_name TEXT,
      square_device_id TEXT,
      square_action_id TEXT UNIQUE,
      token_hash TEXT UNIQUE,
      expires_at TEXT,
      requested_by TEXT,
      completed_at TEXT,
      created_at TEXT NOT NULL,
      updated_at TEXT NOT NULL
    )
  `);
  await db.exec(`CREATE INDEX IF NOT EXISTS consent_requests_job_idx ON consent_requests(job_id)`);
  await db.exec(`CREATE INDEX IF NOT EXISTS consent_requests_status_idx ON consent_requests(status)`);

  const existing = await one<{ n: number }>(db, `SELECT COUNT(*)::int AS n FROM consent_warning_templates`);
  if (num(existing?.n) === 0) {
    await seedDefaultWarnings(db);
  }
  const terms = await one<{ n: number }>(db, `SELECT COUNT(*)::int AS n FROM consent_terms_templates`);
  if (num(terms?.n) === 0) {
    await seedDefaultTerms(db);
  }
}

async function seedDefaultTerms(db: Db) {
  const body = `DEFAULT AUSTRALIAN REPAIR TERMS (DRAFT — REQUIRES LEGAL REVIEW)

These terms are a starting template for TechBench NQ / Workshop OS. They are not legal advice and must be reviewed by an Australian lawyer before relying on them in production.

1. Agreed repair scope — We will diagnose and/or repair the device as described on the repair ticket and any accepted quote.
2. Diagnostic charges — A diagnostic fee may apply as disclosed before work begins. Credits toward repair follow shop policy.
3. Additional work — Extra repairs or parts require your further approval before we proceed (except urgent safety steps we disclose).
4. Estimates — Completion times are estimates, not guarantees.
5. Parts quality — We disclose new, OEM, aftermarket, or refurbished parts where relevant.
6. Data — Back up your data before repair. We are not responsible for data loss where backup was recommended and declined, except as required by Australian Consumer Law (ACL).
7. Access — You authorise access needed to perform the agreed work (including passwords/biometrics you provide).
8. Existing damage — Pre-existing damage is recorded at intake and is not covered by our repair warranty unless agreed in writing.
9. Water resistance — Opening a sealed device may reduce or void water/dust resistance.
10. Warranty — Our repair warranty (if any) is in addition to, and does not exclude, your rights under the ACL.
11. Payment — Payment is due as stated on the quote/invoice before collection unless otherwise agreed.
12. Collection — Collect your device promptly when notified. Uncollected goods may follow our uncollected-goods procedure and applicable law.
13. Privacy — We handle personal information per our privacy notice and applicable privacy law.

This default draft does not exclude statutory consumer guarantees. Have it reviewed before publication.`;

  const now = nowIso();
  await db.query(
    `INSERT INTO consent_terms_templates(id, kind, title, body, status, version, legal_review_note, created_at, published_at)
     VALUES ($1,$2,$3,$4,'published',1,$5,$6,$6)`,
    [
      id(),
      "general_repair_intake",
      "General repair intake terms",
      body,
      "DEFAULT DRAFT — requires Australian legal review before production use.",
      now,
    ],
  );
}

async function seedDefaultWarnings(db: Db) {
  const now = nowIso();
  const defaults: Array<{
    title: string;
    description: string;
    short: string;
    categories: string[];
    flags: string[];
    order: number;
  }> = [
    {
      title: "Back up your data",
      description: "We strongly recommend backing up photos, messages, and accounts before repair. Data may be erased during diagnostics or parts replacement.",
      short: "Back up data before repair.",
      categories: ["phone", "tablet", "laptop"],
      flags: [],
      order: 10,
    },
    {
      title: "Possible data loss",
      description: "In some repairs, storage or system boards may need replacement. Remaining data may not be recoverable.",
      short: "Data may not be recoverable.",
      categories: ["phone", "tablet", "laptop", "console"],
      flags: ["data_risk"],
      order: 20,
    },
    {
      title: "Water resistance may change",
      description: "Opening a sealed device can reduce or remove factory water/dust resistance even after reassembly.",
      short: "Water resistance may be reduced.",
      categories: ["phone", "tablet", "watch"],
      flags: ["opened"],
      order: 30,
    },
    {
      title: "Existing physical damage",
      description: "Existing cracks, bends, or corrosion are recorded at intake and are not covered by the repair warranty unless agreed in writing.",
      short: "Existing damage noted at intake.",
      categories: [],
      flags: ["physical_damage"],
      order: 40,
    },
    {
      title: "Liquid damage",
      description: "Liquid-damaged devices may have further faults appear after drying or repair. Additional charges need your approval.",
      short: "Further liquid-damage faults possible.",
      categories: [],
      flags: ["liquid_damage"],
      order: 50,
    },
    {
      title: "Aftermarket parts",
      description: "Aftermarket or refurbished parts may differ from original parts in fit, finish, or features. We disclose the part grade on your quote.",
      short: "Aftermarket/refurbished parts disclosed.",
      categories: [],
      flags: ["aftermarket_parts"],
      order: 60,
    },
    {
      title: "Additional faults during diagnostics",
      description: "Diagnostics may reveal further faults. We will seek your approval before additional paid work.",
      short: "Extra faults may be found.",
      categories: [],
      flags: [],
      order: 70,
    },
  ];
  for (const item of defaults) {
    await db.query(
      `INSERT INTO consent_warning_templates(
        id, title, description, short_description, device_categories_json, repair_services_json,
        condition_flags_json, mandatory, require_ack, display_order, active, version, created_at, updated_at
      ) VALUES ($1,$2,$3,$4,$5,'[]',$6,1,1,$7,1,1,$8,$8)`,
      [
        id(),
        item.title,
        item.description,
        item.short,
        JSON.stringify(item.categories),
        JSON.stringify(item.flags),
        item.order,
        now,
      ],
    );
  }
}

function parseJsonArray(raw: unknown): string[] {
  try {
    const parsed = typeof raw === "string" ? JSON.parse(raw) : raw;
    return Array.isArray(parsed) ? parsed.map((v) => str(v)) : [];
  } catch {
    return [];
  }
}

function publicWarning(row: Row) {
  return {
    id: str(row.id),
    title: str(row.title),
    description: str(row.description),
    shortDescription: str(row.short_description),
    deviceCategories: parseJsonArray(row.device_categories_json),
    repairServices: parseJsonArray(row.repair_services_json),
    conditionFlags: parseJsonArray(row.condition_flags_json),
    mandatory: num(row.mandatory) === 1,
    requireAck: num(row.require_ack) === 1,
    displayOrder: num(row.display_order),
    active: num(row.active) === 1,
    version: num(row.version),
  };
}

function publicTerms(row: Row) {
  return {
    id: str(row.id),
    kind: str(row.kind),
    title: str(row.title),
    body: str(row.body),
    status: str(row.status),
    version: num(row.version),
    legalReviewNote: str(row.legal_review_note),
    createdAt: str(row.created_at),
    publishedAt: row.published_at == null ? null : str(row.published_at),
    archivedAt: row.archived_at == null ? null : str(row.archived_at),
  };
}

function publicConsent(row: Row) {
  return {
    id: str(row.id),
    jobId: str(row.job_id),
    customerId: row.customer_id == null ? null : str(row.customer_id),
    quoteId: row.quote_id == null ? null : str(row.quote_id),
    consentType: str(row.consent_type),
    status: str(row.status),
    method: row.method == null ? null : str(row.method),
    termsTemplateId: row.terms_template_id == null ? null : str(row.terms_template_id),
    termsVersion: row.terms_version == null ? null : num(row.terms_version),
    documentHash: row.document_hash == null ? null : str(row.document_hash),
    signerName: row.signer_name == null ? null : str(row.signer_name),
    hasSignature: Boolean(row.signature_image),
    squareDeviceId: row.square_device_id == null ? null : str(row.square_device_id),
    squareActionId: row.square_action_id == null ? null : str(row.square_action_id),
    expiresAt: row.expires_at == null ? null : str(row.expires_at),
    requestedBy: row.requested_by == null ? null : str(row.requested_by),
    completedAt: row.completed_at == null ? null : str(row.completed_at),
    createdAt: str(row.created_at),
    updatedAt: str(row.updated_at),
  };
}

export async function listConsentTerms(db: Db, actor: Actor) {
  assertCan(actor, "terms.publish");
  const rows = await many(db, `SELECT * FROM consent_terms_templates ORDER BY kind, version DESC`);
  return { templates: rows.map(publicTerms) };
}

export async function listConsentWarnings(db: Db, actor: Actor) {
  assertCan(actor, "notices.manage");
  const rows = await many(db, `SELECT * FROM consent_warning_templates ORDER BY display_order, title`);
  return { warnings: rows.map(publicWarning) };
}

export async function listJobConsents(db: Db, actor: Actor, jobId: string) {
  assertCan(actor, "jobs.edit");
  const rows = await many(db, `SELECT * FROM consent_requests WHERE job_id = $1 ORDER BY created_at DESC`, [jobId]);
  return { consents: rows.map(publicConsent) };
}

export async function selectApplicableWarnings(
  db: Db,
  input: { deviceCategory?: string; conditionFlags?: string[]; repairServices?: string[] },
) {
  const rows = await many(
    db,
    `SELECT * FROM consent_warning_templates WHERE active = 1 ORDER BY display_order, title`,
  );
  const category = str(input.deviceCategory).toLowerCase();
  const flags = new Set((input.conditionFlags ?? []).map((f) => f.toLowerCase()));
  const services = new Set((input.repairServices ?? []).map((s) => s.toLowerCase()));
  return rows
    .map(publicWarning)
    .filter((w) => {
      const cats = w.deviceCategories.map((c) => c.toLowerCase()).filter(Boolean);
      const wFlags = w.conditionFlags.map((c) => c.toLowerCase()).filter(Boolean);
      const wServices = w.repairServices.map((c) => c.toLowerCase()).filter(Boolean);
      if (cats.length > 0 && category && !cats.includes(category) && !cats.includes("all")) return false;
      // Warnings with condition flags only appear when at least one flag matches.
      if (wFlags.length > 0 && ![...wFlags].some((f) => flags.has(f))) return false;
      if (wServices.length > 0 && ![...wServices].some((s) => services.has(s))) return false;
      return true;
    });
}

export async function createConsentRequest(
  db: Db,
  actor: Actor,
  input: {
    jobId: string;
    consentType: ConsentType;
    method?: ConsentMethod;
    quoteId?: string;
    signerName?: string;
    deviceCategory?: string;
    conditionFlags?: string[];
    acknowledgements?: string[];
    expiresInHours?: number;
  },
) {
  assertCan(actor, "jobs.edit");
  const job = await one(db, `SELECT * FROM jobs WHERE id = $1`, [input.jobId]);
  if (!job) throw new HttpError(404, "Repair ticket not found.");

  const terms = await one(
    db,
    `SELECT * FROM consent_terms_templates WHERE status = 'published' ORDER BY version DESC LIMIT 1`,
  );
  if (!terms) throw new HttpError(400, "Publish a consent terms template first.");

  const warnings = await selectApplicableWarnings(db, {
    deviceCategory: input.deviceCategory,
    conditionFlags: input.conditionFlags,
  });

  const document = {
    consentType: input.consentType,
    jobId: str(job.id),
    jobNumber: str(job.number ?? job.job_number ?? ""),
    customerId: job.customer_id == null ? null : str(job.customer_id),
    device: str(job.device_label ?? job.device ?? ""),
    fault: str(job.fault ?? job.reported_fault ?? ""),
    terms: {
      id: str(terms.id),
      version: num(terms.version),
      title: str(terms.title),
      body: str(terms.body),
      legalReviewNote: str(terms.legal_review_note),
    },
    warnings,
    createdAt: nowIso(),
    requestedBy: actor.id,
  };
  const documentJson = JSON.stringify(document);
  const documentHash = createHash("sha256").update(documentJson).digest("hex");
  const token = randomBytes(32).toString("base64url");
  const hours = Math.min(Math.max(input.expiresInHours ?? 48, 1), 168);
  const expiresAt = new Date(Date.now() + hours * 3600_000).toISOString();
  const consentId = id();
  const now = nowIso();

  await db.query(
    `INSERT INTO consent_requests(
      id, job_id, customer_id, quote_id, consent_type, status, method,
      terms_template_id, terms_version, terms_body, warnings_json, document_json, document_hash,
      signer_name, token_hash, expires_at, requested_by, created_at, updated_at
    ) VALUES (
      $1,$2,$3,$4,$5,'pending',$6,
      $7,$8,$9,$10,$11,$12,
      $13,$14,$15,$16,$17,$17
    )`,
    [
      consentId,
      input.jobId,
      job.customer_id == null ? null : str(job.customer_id),
      input.quoteId ?? null,
      input.consentType,
      input.method ?? "qr_web",
      str(terms.id),
      num(terms.version),
      str(terms.body),
      JSON.stringify(warnings),
      documentJson,
      documentHash,
      input.signerName ?? null,
      sha256(token),
      expiresAt,
      actor.id,
      now,
    ],
  );
  await audit(db, actor.id, "consent.request", "consent_request", consentId, {
    jobId: input.jobId,
    consentType: input.consentType,
    method: input.method ?? "qr_web",
  });

  return {
    consent: publicConsent({
      id: consentId,
      job_id: input.jobId,
      customer_id: job.customer_id,
      quote_id: input.quoteId ?? null,
      consent_type: input.consentType,
      status: "pending",
      method: input.method ?? "qr_web",
      terms_template_id: str(terms.id),
      terms_version: num(terms.version),
      document_hash: documentHash,
      signer_name: input.signerName ?? null,
      signature_image: null,
      square_device_id: null,
      square_action_id: null,
      expires_at: expiresAt,
      requested_by: actor.id,
      completed_at: null,
      created_at: now,
      updated_at: now,
    }),
    signingToken: token,
    document,
  };
}

export async function getPublicConsentByToken(db: Db, token: string) {
  const row = await one(db, `SELECT * FROM consent_requests WHERE token_hash = $1`, [sha256(token)]);
  if (!row) throw new HttpError(404, "This signing link is invalid or has expired.");
  if (str(row.status) !== "pending") throw new HttpError(409, "This consent request is no longer open.");
  if (row.expires_at && Date.parse(str(row.expires_at)) <= Date.now()) {
    await db.query(`UPDATE consent_requests SET status = 'expired', updated_at = $2 WHERE id = $1`, [
      str(row.id),
      nowIso(),
    ]);
    throw new HttpError(410, "This signing link has expired.");
  }
  let document: unknown = {};
  try {
    document = JSON.parse(str(row.document_json) || "{}");
  } catch {
    document = {};
  }
  return {
    id: str(row.id),
    status: str(row.status),
    consentType: str(row.consent_type),
    expiresAt: str(row.expires_at),
    document,
    termsBody: str(row.terms_body),
  };
}

export async function submitPublicConsentSignature(
  db: Db,
  token: string,
  input: { signerName: string; signatureImage: string; acknowledgements?: string[] },
) {
  const row = await one(db, `SELECT * FROM consent_requests WHERE token_hash = $1`, [sha256(token)]);
  if (!row) throw new HttpError(404, "This signing link is invalid or has expired.");
  if (str(row.status) !== "pending") throw new HttpError(409, "This consent request is no longer open.");
  if (row.expires_at && Date.parse(str(row.expires_at)) <= Date.now()) {
    throw new HttpError(410, "This signing link has expired.");
  }
  const signerName = str(input.signerName).trim();
  if (signerName.length < 2) throw new HttpError(400, "Enter the customer name.");
  const signatureImage = str(input.signatureImage).trim();
  if (!/^data:image\/(png|jpeg);base64,[A-Za-z0-9+/=]+$/.test(signatureImage)) {
    throw new HttpError(400, "A valid signature image is required.");
  }
  if (signatureImage.length > 2_500_000) throw new HttpError(400, "Signature image is too large.");

  const warnings = parseJsonArray(JSON.stringify(JSON.parse(str(row.warnings_json) || "[]").map((w: { id: string }) => w.id)));
  // Re-parse warnings for mandatory ack check
  let warningObjs: Array<{ id: string; mandatory?: boolean; requireAck?: boolean; title?: string }> = [];
  try {
    warningObjs = JSON.parse(str(row.warnings_json) || "[]");
  } catch {
    warningObjs = [];
  }
  const acks = new Set((input.acknowledgements ?? []).map((a) => str(a)));
  for (const warning of warningObjs) {
    if (warning.requireAck || warning.mandatory) {
      if (!acks.has(str(warning.id)) && !acks.has(str(warning.title))) {
        throw new HttpError(400, `Acknowledge warning: ${warning.title ?? warning.id}`);
      }
    }
  }

  const now = nowIso();
  const updated = await one(
    db,
    `UPDATE consent_requests SET
      status = 'signed',
      signer_name = $2,
      signature_image = $3,
      completed_at = $4,
      updated_at = $4,
      token_hash = NULL
     WHERE id = $1 AND status = 'pending'
     RETURNING *`,
    [str(row.id), signerName, signatureImage, now],
  );
  if (!updated) throw new HttpError(409, "This consent request was already completed.");

  // Also record in legacy signatures table for ticket history compatibility.
  try {
    await db.query(
      `INSERT INTO signatures(
        id, job_id, document, terms_version_id, quote_id, snapshot_json, brief,
        signer_name, signed_at, method, staff_user_id, square_action_id, sandbox, image_base64
      ) VALUES ($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,NULL,0,$12)`,
      [
        id(),
        str(row.job_id),
        str(row.consent_type),
        row.terms_template_id == null ? null : str(row.terms_template_id),
        row.quote_id == null ? null : str(row.quote_id),
        str(row.document_json),
        `Consent ${str(row.consent_type)} via QR`,
        signerName,
        now,
        "qr_web",
        row.requested_by == null ? null : str(row.requested_by),
        signatureImage.includes(",") ? signatureImage.split(",")[1] : signatureImage,
      ],
    );
  } catch {
    /* legacy table may differ in some environments */
  }

  await audit(db, null, "consent.signed", "consent_request", str(row.id), {
    jobId: str(row.job_id),
    method: "qr_web",
    acknowledgements: [...acks],
    warningIds: warnings,
  });

  return { ok: true, consent: publicConsent(updated) };
}

export async function cancelConsentRequest(db: Db, actor: Actor, consentId: string) {
  assertCan(actor, "jobs.edit");
  const row = await one(db, `SELECT * FROM consent_requests WHERE id = $1`, [consentId]);
  if (!row) throw new HttpError(404, "Consent request not found.");
  if (str(row.status) !== "pending") throw new HttpError(409, "Only pending requests can be cancelled.");
  const now = nowIso();
  await db.query(
    `UPDATE consent_requests SET status = 'cancelled', updated_at = $2, token_hash = NULL WHERE id = $1`,
    [consentId, now],
  );
  await audit(db, actor.id, "consent.cancel", "consent_request", consentId, {});
  return { ok: true };
}
