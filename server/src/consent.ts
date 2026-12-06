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
  setting,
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
  await db.exec(`ALTER TABLE consent_requests ADD COLUMN IF NOT EXISTS pdf_storage_name TEXT`);
  await db.exec(`ALTER TABLE consent_requests ADD COLUMN IF NOT EXISTS integrity_hash TEXT`);
  await db.exec(`ALTER TABLE consent_requests ADD COLUMN IF NOT EXISTS acknowledgements_json TEXT NOT NULL DEFAULT '[]'`);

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
    integrityHash: row.integrity_hash == null ? null : str(row.integrity_hash),
    signerName: row.signer_name == null ? null : str(row.signer_name),
    hasSignature: Boolean(row.signature_image),
    hasPdf: Boolean(row.pdf_storage_name),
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

export async function listConsentWarnings(db: Db, actor: Actor, opts?: { includeInactive?: boolean }) {
  assertCan(actor, "notices.manage");
  const includeInactive = opts?.includeInactive === true;
  const rows = await many(
    db,
    includeInactive
      ? `SELECT * FROM consent_warning_templates ORDER BY active DESC, display_order, title`
      : `SELECT * FROM consent_warning_templates WHERE active = 1 ORDER BY display_order, title`,
  );
  return { warnings: rows.map(publicWarning) };
}

/** Owner upsert for consent warning templates (Settings CRUD). */
export async function upsertConsentWarning(
  db: Db,
  actor: Actor,
  input: {
    id?: string | null;
    title: string;
    description: string;
    shortDescription?: string;
    deviceCategories?: string[];
    repairServices?: string[];
    conditionFlags?: string[];
    mandatory?: boolean;
    requireAck?: boolean;
    displayOrder?: number;
    active?: boolean;
  },
) {
  assertCan(actor, "notices.manage");
  const title = str(input.title).trim();
  const description = str(input.description).trim();
  if (!title) throw new HttpError(400, "Title is required.");
  if (!description) throw new HttpError(400, "Description is required.");
  const shortDescription = str(input.shortDescription || "").trim() || title;
  const deviceCategories = (input.deviceCategories ?? []).map((c) => str(c).trim()).filter(Boolean);
  const repairServices = (input.repairServices ?? []).map((c) => str(c).trim()).filter(Boolean);
  const conditionFlags = (input.conditionFlags ?? []).map((c) => str(c).trim()).filter(Boolean);
  const mandatory = input.mandatory === false ? 0 : 1;
  const requireAck = input.requireAck === false ? 0 : 1;
  const displayOrder = Number.isFinite(input.displayOrder) ? Math.max(0, Math.trunc(Number(input.displayOrder))) : 100;
  const active = input.active === false ? 0 : 1;
  const now = nowIso();
  const warningId = str(input.id || "").trim() || id();
  const existing = await one(db, `SELECT id, version FROM consent_warning_templates WHERE id = $1`, [warningId]);
  if (existing) {
    await db.query(
      `UPDATE consent_warning_templates
       SET title = $2, description = $3, short_description = $4,
           device_categories_json = $5, repair_services_json = $6, condition_flags_json = $7,
           mandatory = $8, require_ack = $9, display_order = $10, active = $11,
           version = version + 1, updated_at = $12
       WHERE id = $1`,
      [
        warningId,
        title,
        description,
        shortDescription,
        JSON.stringify(deviceCategories),
        JSON.stringify(repairServices),
        JSON.stringify(conditionFlags),
        mandatory,
        requireAck,
        displayOrder,
        active,
        now,
      ],
    );
  } else {
    await db.query(
      `INSERT INTO consent_warning_templates(
         id, title, description, short_description,
         device_categories_json, repair_services_json, condition_flags_json,
         mandatory, require_ack, display_order, active, version, created_at, updated_at
       ) VALUES ($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,1,$12,$12)`,
      [
        warningId,
        title,
        description,
        shortDescription,
        JSON.stringify(deviceCategories),
        JSON.stringify(repairServices),
        JSON.stringify(conditionFlags),
        mandatory,
        requireAck,
        displayOrder,
        active,
        now,
      ],
    );
  }
  await audit(db, actor.id, existing ? "consent.warning.update" : "consent.warning.create", "consent_warning", warningId, {
    title,
    active: active === 1,
  });
  const row = await one(db, `SELECT * FROM consent_warning_templates WHERE id = $1`, [warningId]);
  if (!row) throw new HttpError(500, "Warning save failed.");
  return { warning: publicWarning(row) };
}

export async function deactivateConsentWarning(db: Db, actor: Actor, warningId: string) {
  assertCan(actor, "notices.manage");
  const idValue = str(warningId).trim();
  if (!idValue) throw new HttpError(400, "Warning id required.");
  const existing = await one(db, `SELECT * FROM consent_warning_templates WHERE id = $1`, [idValue]);
  if (!existing) throw new HttpError(404, "Warning not found.");
  const now = nowIso();
  await db.query(
    `UPDATE consent_warning_templates SET active = 0, updated_at = $2, version = version + 1 WHERE id = $1`,
    [idValue, now],
  );
  await audit(db, actor.id, "consent.warning.deactivate", "consent_warning", idValue, {});
  const row = await one(db, `SELECT * FROM consent_warning_templates WHERE id = $1`, [idValue]);
  return { warning: publicWarning(row!) };
}

/** Consent types that authorise paid/scoped repair work. Intake alone never qualifies. */
export const REPAIR_AUTHORISING_CONSENT_TYPES = [
  "repair_authorisation",
  "revised_scope",
  "additional_charges",
] as const;

/** Pending requests of these types block repair progress until resolved. */
const REPAIR_BLOCKING_PENDING_TYPES = new Set<string>([
  "intake",
  "diagnostic",
  ...REPAIR_AUTHORISING_CONSENT_TYPES,
]);

export type ConsentRepairOperation = "repair_progress" | "approve_quote";

export type ConsentRepairOpts = {
  /** Why the gate is evaluated — drives messaging and quote binding. */
  operation?: ConsentRepairOperation;
  /** When set (or when an approved/issued quote carries charges/scope), signed consent must reference this quote. */
  quoteId?: string | null;
  quoteVersion?: number | null;
};

export type ConsentPolicySettings = {
  /**
   * Explicit opt-in to the pre-3.1.1 `terms_delivered_at` gate.
   * Default false — shops must set this (or WOS_ALLOW_LEGACY_TERMS_CONSENT=1) to skip modern consent types.
   */
  allowLegacyTermsGate?: boolean;
};

export const DEFAULT_CONSENT_POLICY: ConsentPolicySettings = {
  allowLegacyTermsGate: false,
};

/** True only when env or shop setting explicitly authorises the legacy terms_delivered_at escape. */
export async function isLegacyTermsConsentGateAllowed(db: Db): Promise<boolean> {
  if (process.env.WOS_ALLOW_LEGACY_TERMS_CONSENT === "1") return true;
  const policy = await setting(db, "consent_policy", DEFAULT_CONSENT_POLICY);
  return policy?.allowLegacyTermsGate === true;
}

function isAuthorisingConsentType(consentType: string): boolean {
  return (REPAIR_AUTHORISING_CONSENT_TYPES as readonly string[]).includes(consentType);
}

/**
 * Gate repair progress (in_repair / testing) and quote approval into repair.
 *
 * Rules (Workshop OS 3.1.1):
 * 1) Block while intake/diagnostic/repair-authorising consent is still pending.
 * 2) Require a signed consent of an authorising type (`repair_authorisation`,
 *    `revised_scope`, or `additional_charges`). Signed **intake alone does not qualify**.
 * 3) When charges/scope are tied to a quote, the signed authorisation must bind to that quote id
 *    (and matching version when provided).
 * 4) Legacy `terms_delivered_at` escape is **opt-in only** via
 *    `WOS_ALLOW_LEGACY_TERMS_CONSENT=1` or shop setting `consent_policy.allowLegacyTermsGate`.
 */
export async function assertConsentAllowsRepairProgress(
  db: Db,
  jobId: string,
  termsDeliveredAt: unknown,
  opts?: ConsentRepairOpts,
): Promise<void> {
  const rows = await many(
    db,
    `SELECT id, status, consent_type, quote_id
     FROM consent_requests
     WHERE job_id = $1`,
    [jobId],
  );

  const pending = rows.filter((r) => {
    const status = str(r.status).toLowerCase();
    const type = str(r.consent_type).toLowerCase();
    return status === "pending" && REPAIR_BLOCKING_PENDING_TYPES.has(type);
  });
  if (pending.length > 0) {
    throw new HttpError(
      409,
      "Customer consent is still pending. Complete signing (QR or Terminal) before starting repair.",
    );
  }

  let bindQuoteId = str(opts?.quoteId || "").trim();
  let bindQuoteVersion =
    opts?.quoteVersion != null && Number.isFinite(Number(opts.quoteVersion))
      ? Math.trunc(Number(opts.quoteVersion))
      : null;

  // When callers omit quote context, bind to the active issued/approved quote if present
  // (charges/scope require authorisation against that version).
  if (!bindQuoteId) {
    const activeQuote = await one<{ id: string; version: number; status: string; total_cents: number }>(
      db,
      `SELECT id, version, status, total_cents
       FROM quotes
       WHERE job_id = $1 AND status IN ('issued', 'approved')
       ORDER BY CASE status WHEN 'approved' THEN 0 WHEN 'issued' THEN 1 ELSE 2 END, version DESC
       LIMIT 1`,
      [jobId],
    );
    if (activeQuote) {
      const needsScopeBind =
        opts?.operation === "approve_quote" ||
        str(activeQuote.status) === "approved" ||
        num(activeQuote.total_cents) > 0;
      if (needsScopeBind) {
        bindQuoteId = str(activeQuote.id);
        bindQuoteVersion = num(activeQuote.version);
      }
    }
  }

  const signedAuthorising = rows.filter((r) => {
    const status = str(r.status).toLowerCase();
    const type = str(r.consent_type).toLowerCase();
    return status === "signed" && isAuthorisingConsentType(type);
  });

  if (bindQuoteId) {
    const bound = signedAuthorising.filter((r) => r.quote_id != null && str(r.quote_id) === bindQuoteId);
    if (bound.length > 0) {
      if (bindQuoteVersion != null) {
        const quoteRow = await one<{ version: number }>(
          db,
          `SELECT version FROM quotes WHERE id = $1`,
          [bindQuoteId],
        );
        if (quoteRow && num(quoteRow.version) !== bindQuoteVersion) {
          throw new HttpError(
            409,
            `Repair authorisation must match quote version ${bindQuoteVersion}. Re-issue consent for the current quote.`,
          );
        }
      }
      return;
    }
  } else if (signedAuthorising.length > 0) {
    return;
  }

  // Explicit legacy escape (env or shop setting) — never the default path.
  if (await isLegacyTermsConsentGateAllowed(db)) {
    if (termsDeliveredAt) return;
    throw new HttpError(409, "Give the customer the written terms and repair notice before the repair starts.");
  }

  if (bindQuoteId) {
    if (signedAuthorising.length > 0) {
      throw new HttpError(
        409,
        "Repair authorisation on file is not bound to this quote version. Send a new consent for the current quote before continuing.",
      );
    }
    throw new HttpError(
      409,
      "Signed repair authorisation for this quote is required before charges or scoped repair can proceed.",
    );
  }

  const signedIntakeOnly = rows.some(
    (r) => str(r.status).toLowerCase() === "signed" && str(r.consent_type).toLowerCase() === "intake",
  );
  if (signedIntakeOnly) {
    throw new HttpError(
      409,
      "Intake consent is on file, but repair authorisation is required before starting repair. Open Consent and request repair authorisation.",
    );
  }

  throw new HttpError(
    409,
    "Customer repair authorisation must be signed before starting repair. Open Consent on the job and send for signing.",
  );
}

/** Keep consent_terms_templates in sync when legacy Settings Publish Terms runs. */
export async function syncPublishedConsentTermsFromLegacy(
  db: Db,
  body: string,
  versionLabel?: string | null,
): Promise<void> {
  const text = str(body).trim();
  if (!text) return;
  const now = nowIso();
  const label = str(versionLabel || "").trim() || `Published ${now.slice(0, 10)}`;
  const current = await one<{ version: number }>(
    db,
    `SELECT COALESCE(MAX(version), 0)::int AS version FROM consent_terms_templates WHERE kind = 'general_repair_intake'`,
  );
  const nextVersion = num(current?.version) + 1;
  await db.query(
    `UPDATE consent_terms_templates SET status = 'archived', archived_at = $1 WHERE status = 'published'`,
    [now],
  );
  await db.query(
    `INSERT INTO consent_terms_templates(
       id, kind, title, body, status, version, legal_review_note, created_at, published_at
     ) VALUES ($1,'general_repair_intake',$2,$3,'published',$4,$5,$6,$6)`,
    [
      id(),
      label,
      text,
      nextVersion,
      "Published from Settings → Repair terms after Queensland legal review.",
      now,
    ],
  );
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

async function loadConsentPricingSnapshot(db: Db, jobId: string, preferredQuoteId?: string) {
  const quote = preferredQuoteId
    ? await one(db, `SELECT * FROM quotes WHERE id = $1`, [preferredQuoteId])
    : await one(
        db,
        `SELECT * FROM quotes
         WHERE job_id = $1 AND status IN ('issued', 'approved', 'draft')
         ORDER BY CASE status WHEN 'approved' THEN 0 WHEN 'issued' THEN 1 ELSE 2 END, version DESC
         LIMIT 1`,
        [jobId],
      );
  if (!quote) return null;
  const lines = await many(
    db,
    `SELECT * FROM quote_lines WHERE quote_id = $1 ORDER BY position, description`,
    [str(quote.id)],
  );
  const itemised = lines.map((line) => ({
    id: str(line.id),
    kind: str(line.kind),
    description: str(line.description),
    qty: num(line.qty),
    unitCents: num(line.unit_cents),
    lineCents: num(line.qty) * num(line.unit_cents),
    repairTaskId: line.repair_task_id == null ? null : str(line.repair_task_id),
    partId: line.part_id == null ? null : str(line.part_id),
  }));
  const labourTotal = itemised
    .filter((l) => l.kind === "labour")
    .reduce((sum, l) => sum + l.lineCents, 0);
  const partsTotal = itemised
    .filter((l) => l.kind === "part" || l.kind === "consumable")
    .reduce((sum, l) => sum + l.lineCents, 0);
  const totalCents =
    quote.total_cents == null
      ? itemised.reduce((sum, l) => sum + l.lineCents, 0)
      : num(quote.total_cents);
  const repairServices = [
    ...new Set(
      itemised
        .filter((l) => l.kind === "labour" || l.repairTaskId)
        .map((l) => l.description.trim())
        .filter(Boolean),
    ),
  ];
  return {
    quoteId: str(quote.id),
    version: num(quote.version),
    status: str(quote.status),
    currency: "AUD",
    totalCents,
    labourCents: labourTotal,
    partsCents: partsTotal,
    estimated: str(quote.status) === "draft",
    lines: itemised,
    repairServices,
  };
}

/** Reject empty / malformed signature payloads (not just any Base64 string). */
export function assertValidSignatureImage(signatureImage: string): string {
  const raw = str(signatureImage).trim();
  if (!/^data:image\/(png|jpeg);base64,[A-Za-z0-9+/=\s]+$/.test(raw)) {
    throw new HttpError(400, "A valid signature image is required.");
  }
  const b64 = raw.split(",")[1]?.replace(/\s+/g, "") ?? "";
  let buf: Buffer;
  try {
    buf = Buffer.from(b64, "base64");
  } catch {
    throw new HttpError(400, "Signature image could not be decoded.");
  }
  if (buf.length < 200) throw new HttpError(400, "Signature image is too small.");
  if (buf.length > 1_800_000) throw new HttpError(400, "Signature image is too large.");
  const isPng = buf[0] === 0x89 && buf[1] === 0x50 && buf[2] === 0x4e && buf[3] === 0x47;
  const isJpeg = buf[0] === 0xff && buf[1] === 0xd8;
  if (!isPng && !isJpeg) throw new HttpError(400, "Signature must be a PNG or JPEG image.");
  if (isPng && buf.length >= 24) {
    const width = buf.readUInt32BE(16);
    const height = buf.readUInt32BE(20);
    if (width < 40 || height < 20 || width > 4000 || height > 4000) {
      throw new HttpError(400, "Signature image dimensions are invalid.");
    }
  }
  // Near-uniform byte samples usually mean a blank canvas PNG.
  const sample = buf.subarray(0, Math.min(buf.length, 8192));
  const unique = new Set(sample);
  if (unique.size < 12) throw new HttpError(400, "Signature appears blank.");
  return raw;
}

/**
 * Authoritative consent completion for QR, Terminal, and local pad.
 * Validates pending state, signature, acknowledgements, then seals + PDFs.
 */
export async function finalizeConsentSignature(
  db: Db,
  consentId: string,
  input: {
    signerName: string;
    signatureImage: string;
    acknowledgements?: string[];
    method?: string;
    dataDir?: string;
    actorId?: string | null;
    requireAcknowledgements?: boolean;
  },
) {
  const row = await one(db, `SELECT * FROM consent_requests WHERE id = $1`, [consentId]);
  if (!row) throw new HttpError(404, "Consent request not found.");
  if (str(row.status) !== "pending") throw new HttpError(409, "This consent request is no longer open.");
  if (row.expires_at && Date.parse(str(row.expires_at)) <= Date.now()) {
    await db.query(`UPDATE consent_requests SET status = 'expired', updated_at = $2 WHERE id = $1`, [
      consentId,
      nowIso(),
    ]);
    throw new HttpError(410, "This consent request has expired.");
  }

  const signerName = str(input.signerName).trim();
  if (signerName.length < 2) throw new HttpError(400, "Enter the customer name.");
  const signatureImage = assertValidSignatureImage(input.signatureImage);

  let warningObjs: Array<{ id: string; mandatory?: boolean; requireAck?: boolean; title?: string }> = [];
  try {
    warningObjs = JSON.parse(str(row.warnings_json) || "[]");
  } catch {
    warningObjs = [];
  }
  const acks = new Set((input.acknowledgements ?? []).map((a) => str(a)));
  if (input.requireAcknowledgements !== false) {
    for (const warning of warningObjs) {
      if (warning.requireAck || warning.mandatory) {
        if (!acks.has(str(warning.id)) && !acks.has(str(warning.title))) {
          throw new HttpError(400, `Acknowledge warning: ${warning.title ?? warning.id}`);
        }
      }
    }
  }

  const now = nowIso();
  const method = str(input.method || row.method || "qr_web");
  const ackJson = JSON.stringify([...acks]);
  const updated = await one(
    db,
    `UPDATE consent_requests SET
      status = 'signed',
      method = $2,
      signer_name = $3,
      signature_image = $4,
      completed_at = $5,
      updated_at = $5,
      token_hash = NULL,
      acknowledgements_json = $6
     WHERE id = $1 AND status = 'pending'
     RETURNING *`,
    [consentId, method, signerName, signatureImage, now, ackJson],
  );
  if (!updated) throw new HttpError(409, "This consent request was already completed.");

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
        `Consent ${str(row.consent_type)} via ${method}`,
        signerName,
        now,
        method,
        input.actorId ?? (row.requested_by == null ? null : str(row.requested_by)),
        signatureImage.includes(",") ? signatureImage.split(",")[1] : signatureImage,
      ],
    );
  } catch {
    /* legacy table may differ */
  }

  const sealed = await sealSignedConsent(db, updated, [...acks], input.dataDir);
  await audit(db, input.actorId ?? null, "consent.signed", "consent_request", consentId, {
    jobId: str(row.job_id),
    method,
    acknowledgements: [...acks],
    integrityHash: sealed.integrityHash,
  });
  return { ok: true as const, consent: publicConsent(sealed.row), integrityHash: sealed.integrityHash };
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
    repairServices?: string[];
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

  const pricing = await loadConsentPricingSnapshot(db, input.jobId, input.quoteId);
  const repairServices =
    (input.repairServices?.length ?? 0) > 0
      ? (input.repairServices as string[])
      : (pricing?.repairServices ?? []);
  const deviceCategory =
    input.deviceCategory ||
    str(job.device_type ?? job.device_category ?? job.category ?? "").trim() ||
    undefined;
  const conditionFlags =
    (input.conditionFlags?.length ?? 0) > 0
      ? input.conditionFlags
      : parseJsonArray(job.condition_flags_json ?? job.condition_flags ?? "[]");

  const warnings = await selectApplicableWarnings(db, {
    deviceCategory,
    conditionFlags,
    repairServices,
  });

  // Attach priced snapshot for repair authorisation / explicit quote, including draft estimates.
  // Persist quote_id only for issued/approved quotes (or an explicit quoteId) so draft
  // estimates never satisfy quote-bound consent gates.
  const includePricing =
    Boolean(pricing) && (isAuthorisingConsentType(input.consentType) || Boolean(input.quoteId));
  const quoteId =
    input.quoteId ??
    (isAuthorisingConsentType(input.consentType) && pricing && pricing.status !== "draft"
      ? pricing.quoteId
      : null);

  const document = {
    consentType: input.consentType,
    jobId: str(job.id),
    jobNumber: str(job.number ?? job.job_number ?? ""),
    customerId: job.customer_id == null ? null : str(job.customer_id),
    deviceId: job.device_id == null ? null : str(job.device_id),
    device: str(job.device_label ?? job.device ?? ""),
    deviceCategory: deviceCategory ?? null,
    fault: str(job.fault ?? job.reported_fault ?? ""),
    repairScope: repairServices,
    pricing: includePricing && pricing
      ? {
          quoteId: pricing.quoteId,
          version: pricing.version,
          status: pricing.status,
          currency: pricing.currency,
          totalCents: pricing.totalCents,
          labourCents: pricing.labourCents,
          partsCents: pricing.partsCents,
          estimated: pricing.estimated,
          lines: pricing.lines,
        }
      : null,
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
      quoteId,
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
    quoteId,
  });

  return {
    consent: publicConsent({
      id: consentId,
      job_id: input.jobId,
      customer_id: job.customer_id,
      quote_id: quoteId,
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
  input: { signerName: string; signatureImage: string; acknowledgements?: string[]; dataDir?: string },
) {
  const row = await one(db, `SELECT * FROM consent_requests WHERE token_hash = $1`, [sha256(token)]);
  if (!row) throw new HttpError(404, "This signing link is invalid or has expired.");
  return finalizeConsentSignature(db, str(row.id), {
    signerName: input.signerName,
    signatureImage: input.signatureImage,
    acknowledgements: input.acknowledgements,
    method: "qr_web",
    dataDir: input.dataDir,
    actorId: null,
    requireAcknowledgements: true,
  });
}

export async function sealSignedConsent(
  db: Db,
  row: Row,
  acknowledgements: string[] = [],
  dataDir?: string,
): Promise<{ row: Row; integrityHash: string; pdfStorageName: string | null }> {
  let document: Record<string, unknown> = {};
  try {
    document = JSON.parse(str(row.document_json) || "{}");
  } catch {
    document = {};
  }
  const warnings = Array.isArray(document.warnings)
    ? (document.warnings as Array<{ title?: string; description?: string }>)
    : [];
  const terms = (document.terms as { title?: string; body?: string; version?: number } | undefined) ?? {};
  const snapshot = {
    consentId: str(row.id),
    consentType: str(row.consent_type),
    jobId: str(row.job_id),
    jobNumber: str(document.jobNumber ?? ""),
    customerId: row.customer_id == null ? null : str(row.customer_id),
    signerName: str(row.signer_name),
    completedAt: str(row.completed_at),
    method: str(row.method || "qr_web"),
    document,
    acknowledgements,
    signaturePresent: Boolean(row.signature_image),
  };
  const integrityHash = createHash("sha256").update(JSON.stringify(snapshot)).digest("hex");

  let pdfStorageName: string | null = row.pdf_storage_name == null ? null : str(row.pdf_storage_name);
  if (dataDir) {
    try {
      const { mkdir, writeFile } = await import("node:fs/promises");
      const { join } = await import("node:path");
      const { consentPdf } = await import("./pdf.js");
      const { setting, DEFAULT_SHOP } = await import("./util.js");
      const shop = await setting(db, "shop", DEFAULT_SHOP as Record<string, string>);
      const pdf = await consentPdf({
        shopName: str((shop as { name?: string }).name || "TechBench NQ"),
        shop: {
          phone: str((shop as { phone?: string }).phone),
          email: str((shop as { email?: string }).email),
          address: str((shop as { address?: string }).address),
          abn: str((shop as { abn?: string }).abn),
        },
        documentReference: str(row.id),
        consentType: str(row.consent_type),
        jobNumber: str(document.jobNumber ?? ""),
        customerName: str(row.signer_name),
        device: str(document.device ?? ""),
        fault: str(document.fault ?? ""),
        termsTitle: str(terms.title || "Repair terms"),
        termsBody: str(terms.body || row.terms_body || ""),
        termsVersion: num(terms.version ?? row.terms_version),
        warnings: warnings.map((w) => ({
          title: str(w.title),
          description: str(w.description),
        })),
        acknowledgements,
        signerName: str(row.signer_name),
        signedAt: str(row.completed_at),
        signingMethod: str(row.method || "qr_web"),
        documentHash: integrityHash,
        signaturePngBase64: row.signature_image == null ? null : str(row.signature_image),
      });
      const dir = join(dataDir, "consent-pdfs");
      await mkdir(dir, { recursive: true });
      pdfStorageName = `${str(row.id)}.pdf`;
      await writeFile(join(dir, pdfStorageName), pdf);
    } catch {
      pdfStorageName = pdfStorageName;
    }
  }

  const updated = await one(
    db,
    `UPDATE consent_requests SET integrity_hash = $2, pdf_storage_name = $3, updated_at = $4 WHERE id = $1 RETURNING *`,
    [str(row.id), integrityHash, pdfStorageName, nowIso()],
  );
  return { row: updated ?? row, integrityHash, pdfStorageName };
}

export async function getConsentPdfBuffer(db: Db, actor: Actor, consentId: string, dataDir: string): Promise<Buffer> {
  assertCan(actor, "jobs.edit");
  const row = await one(db, `SELECT * FROM consent_requests WHERE id = $1`, [consentId]);
  if (!row) throw new HttpError(404, "Consent record not found.");
  if (str(row.status) !== "signed") throw new HttpError(409, "Consent is not signed yet.");
  const { join } = await import("node:path");
  const { readFile } = await import("node:fs/promises");
  const name = row.pdf_storage_name == null ? "" : str(row.pdf_storage_name);
  if (name) {
    try {
      return await readFile(join(dataDir, "consent-pdfs", name));
    } catch {
      /* regenerate below */
    }
  }
  let acks: string[] = [];
  try {
    acks = JSON.parse(str(row.acknowledgements_json) || "[]");
  } catch {
    acks = [];
  }
  const sealed = await sealSignedConsent(db, row, acks, dataDir);
  if (!sealed.pdfStorageName) throw new HttpError(500, "Could not generate consent PDF.");
  return readFile(join(dataDir, "consent-pdfs", sealed.pdfStorageName));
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
