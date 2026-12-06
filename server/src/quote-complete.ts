/**
 * Quote System Stages 3–6 — options, bundles, documents, analytics, public enquiry, print history, email.
 */
import { applyMarkup, can, formatAud } from "@workshop/domain";
import type { Db } from "./db.js";
import { pricePart, type PartRow } from "./readmodel.js";
import { ensureQuoteSystemDefaults, computeQuotePreview, resolveLabourCents } from "./quote-system.js";
import { permits, DEFAULT_PRICING,
  DEFAULT_SHOP,
  HttpError,
  assertCan,
  audit,
  id,
  many,
  nowIso,
  num,
  one,
  putSetting,
  setting,
  str,
  type Actor, } from "./util.js";

export type QuoteDocumentSettings = {
  validityDays: number;
  showPartQuality: boolean;
  showDuration: boolean;
  showItemised: boolean;
  accentColor: string;
  footerText: string;
  warrantyText: string;
  termsText: string;
  requireSignature: boolean;
  logoDataUrl: string;
};

export const DEFAULT_QUOTE_DOCUMENT: QuoteDocumentSettings = {
  validityDays: 14,
  showPartQuality: true,
  showDuration: true,
  showItemised: true,
  accentColor: "#E87A2E",
  footerText: "Prices include applicable GST where registered. Australian Consumer Law rights apply.",
  warrantyText: "Parts and labour warranty as stated on this quote. This does not exclude your rights under the Australian Consumer Law.",
  termsText: "",
  requireSignature: false,
  logoDataUrl: "",
};

export type EmailTemplates = {
  quote: string;
  revision: string;
  expiry: string;
  deposit: string;
  accepted: string;
};

export const DEFAULT_EMAIL_TEMPLATES: EmailTemplates = {
  quote: "Hi {{customer}}, your {{business}} quote {{quote}} for {{device}} ({{repair}}) totals {{total}}. Valid until {{expiry}}. Approve: {{link}}",
  revision: "Hi {{customer}}, {{business}} revised quote {{quote}} for {{device}} is now {{total}}. Valid until {{expiry}}. {{link}}",
  expiry: "Hi {{customer}}, quote {{quote}} for {{device}} expires on {{expiry}}. Reply or visit {{business}} to renew.",
  deposit: "Hi {{customer}}, a deposit of {{total}} is requested for quote {{quote}} ({{device}}). {{link}}",
  accepted: "Hi {{customer}}, {{business}} confirmed quote {{quote}} for {{device}} at {{total}}. We'll be in touch about intake.",
};

export async function ensureQuoteCompleteSchema(db: Db) {
  await ensureQuoteSystemDefaults(db);
  await db.exec(`
CREATE TABLE IF NOT EXISTS quote_options (
  id TEXT PRIMARY KEY,
  quote_id TEXT NOT NULL,
  label TEXT NOT NULL,
  description TEXT NOT NULL DEFAULT '',
  quality_name TEXT NOT NULL DEFAULT '',
  recommended INTEGER NOT NULL DEFAULT 0,
  selected INTEGER NOT NULL DEFAULT 0,
  part_sell_cents INTEGER NOT NULL DEFAULT 0,
  labour_cents INTEGER NOT NULL DEFAULT 0,
  total_cents INTEGER NOT NULL DEFAULT 0,
  estimated_minutes INTEGER NOT NULL DEFAULT 0,
  part_id TEXT,
  warranty_days INTEGER NOT NULL DEFAULT 90,
  sort_order INTEGER NOT NULL DEFAULT 0
);
CREATE TABLE IF NOT EXISTS repair_bundles (
  id TEXT PRIMARY KEY,
  name TEXT NOT NULL,
  description TEXT NOT NULL DEFAULT '',
  service_ids_json TEXT NOT NULL DEFAULT '[]',
  discount_cents INTEGER NOT NULL DEFAULT 0,
  discount_bps INTEGER NOT NULL DEFAULT 0,
  enabled INTEGER NOT NULL DEFAULT 1,
  sort_order INTEGER NOT NULL DEFAULT 100
);
CREATE TABLE IF NOT EXISTS quote_acceptances (
  id TEXT PRIMARY KEY,
  quote_id TEXT NOT NULL,
  job_id TEXT NOT NULL,
  option_id TEXT,
  accepted_total_cents INTEGER NOT NULL,
  method TEXT NOT NULL,
  customer_name TEXT NOT NULL DEFAULT '',
  signature_data TEXT,
  terms_version TEXT NOT NULL DEFAULT '',
  accepted_at TEXT NOT NULL,
  actor_id TEXT
);
CREATE TABLE IF NOT EXISTS quote_messages (
  id TEXT PRIMARY KEY,
  job_id TEXT NOT NULL,
  quote_id TEXT,
  channel TEXT NOT NULL,
  template_key TEXT NOT NULL,
  to_address TEXT NOT NULL,
  subject TEXT NOT NULL DEFAULT '',
  body TEXT NOT NULL,
  status TEXT NOT NULL,
  provider_id TEXT,
  created_at TEXT NOT NULL,
  actor_id TEXT
);
CREATE TABLE IF NOT EXISTS public_quote_enquiries (
  id TEXT PRIMARY KEY,
  name TEXT NOT NULL,
  phone TEXT NOT NULL DEFAULT '',
  email TEXT NOT NULL DEFAULT '',
  brand TEXT NOT NULL,
  model TEXT NOT NULL,
  service_id TEXT,
  quality_id TEXT,
  estimated_total_cents INTEGER,
  notes TEXT NOT NULL DEFAULT '',
  status TEXT NOT NULL DEFAULT 'new',
  created_at TEXT NOT NULL
);
`);
  const doc = await setting(db, "quote_document", null);
  if (!doc) await putSetting(db, "quote_document", DEFAULT_QUOTE_DOCUMENT);
  else await putSetting(db, "quote_document", { ...DEFAULT_QUOTE_DOCUMENT, ...(doc as object) });
  const email = await setting(db, "email_templates", null);
  if (!email) await putSetting(db, "email_templates", DEFAULT_EMAIL_TEMPLATES);
  const bundleCount = await one<{ n: number }>(db, `SELECT COUNT(*)::int AS n FROM repair_bundles`);
  if (num(bundleCount?.n) === 0) {
    const services = await many(db, `SELECT id, name FROM repair_services WHERE archived = 0`);
    const byName = (name: string) => services.find((s) => str(s.name).toLowerCase() === name.toLowerCase());
    const defaults = [
      { name: "Screen + battery", ids: [byName("Screen replacement")?.id, byName("Battery replacement")?.id], discountCents: 1500 },
      { name: "Battery + charging port", ids: [byName("Battery replacement")?.id, byName("Charging port")?.id], discountCents: 1000 },
      { name: "Screen + back glass", ids: [byName("Screen replacement")?.id, byName("Back glass replacement")?.id], discountCents: 2000 },
      { name: "Laptop clean + paste", ids: [byName("Cooling system cleaning")?.id], discountCents: 0 },
    ];
    let order = 10;
    for (const row of defaults) {
      const ids = row.ids.filter(Boolean) as string[];
      if (ids.length < 1) continue;
      await db.query(
        `INSERT INTO repair_bundles(id, name, description, service_ids_json, discount_cents, discount_bps, enabled, sort_order)
         VALUES ($1,$2,$3,$4,$5,0,1,$6)`,
        [id(), row.name, "Editable bundle discount", JSON.stringify(ids), row.discountCents, order],
      );
      order += 10;
    }
  }
}

export async function getQuoteDocumentSettings(db: Db): Promise<QuoteDocumentSettings> {
  await ensureQuoteCompleteSchema(db);
  const saved = await setting(db, "quote_document", DEFAULT_QUOTE_DOCUMENT);
  return { ...DEFAULT_QUOTE_DOCUMENT, ...saved };
}

export async function saveQuoteDocumentSettings(db: Db, actor: Actor, input: Partial<QuoteDocumentSettings>) {
  assertCan(actor, "pricing.manage");
  const current = await getQuoteDocumentSettings(db);
  const next = { ...current, ...input };
  await putSetting(db, "quote_document", next);
  await audit(db, actor.id, "quote_document.update", "settings", "quote_document", { validityDays: next.validityDays });
  return next;
}

export async function getEmailTemplates(db: Db): Promise<EmailTemplates> {
  await ensureQuoteCompleteSchema(db);
  return { ...DEFAULT_EMAIL_TEMPLATES, ...(await setting(db, "email_templates", DEFAULT_EMAIL_TEMPLATES)) };
}

export async function saveEmailTemplates(db: Db, actor: Actor, templates: Partial<EmailTemplates>) {
  if (!permits(actor, "terms.publish") && !permits(actor, "pricing.manage")) {
    throw new HttpError(403, "You do not have permission to do that.");
  }
  const next = { ...(await getEmailTemplates(db)), ...templates };
  await putSetting(db, "email_templates", next);
  await audit(db, actor.id, "email_templates.update", "settings", "email_templates", {});
  return next;
}

export async function listBundles(db: Db) {
  await ensureQuoteCompleteSchema(db);
  const rows = await many(db, `SELECT * FROM repair_bundles ORDER BY sort_order, name`);
  return {
    bundles: rows.map((row) => {
      let serviceIds: string[] = [];
      try { serviceIds = JSON.parse(str(row.service_ids_json) || "[]"); } catch { serviceIds = []; }
      return {
        id: str(row.id),
        name: str(row.name),
        description: str(row.description),
        serviceIds,
        discountCents: num(row.discount_cents),
        discountBps: num(row.discount_bps),
        enabled: num(row.enabled) === 1,
        sortOrder: num(row.sort_order),
      };
    }),
  };
}

export async function saveBundle(
  db: Db,
  actor: Actor,
  input: {
    id?: string;
    name: string;
    description?: string;
    serviceIds: string[];
    discountCents?: number;
    discountBps?: number;
    enabled?: boolean;
    sortOrder?: number;
  },
) {
  assertCan(actor, "pricing.manage");
  await ensureQuoteCompleteSchema(db);
  const bid = input.id?.trim() || id();
  const existing = await one(db, `SELECT id FROM repair_bundles WHERE id = $1`, [bid]);
  const payload = [
    bid,
    input.name.trim(),
    input.description ?? "",
    JSON.stringify(input.serviceIds),
    input.discountCents ?? 0,
    input.discountBps ?? 0,
    input.enabled === false ? 0 : 1,
    input.sortOrder ?? 100,
  ];
  if (existing) {
    await db.query(
      `UPDATE repair_bundles SET name=$2, description=$3, service_ids_json=$4, discount_cents=$5, discount_bps=$6, enabled=$7, sort_order=$8 WHERE id=$1`,
      payload,
    );
  } else {
    await db.query(
      `INSERT INTO repair_bundles(id, name, description, service_ids_json, discount_cents, discount_bps, enabled, sort_order)
       VALUES ($1,$2,$3,$4,$5,$6,$7,$8)`,
      payload,
    );
  }
  return listBundles(db);
}

export async function listQuoteOptions(db: Db, quoteId: string) {
  await ensureQuoteCompleteSchema(db);
  const rows = await many(db, `SELECT * FROM quote_options WHERE quote_id = $1 ORDER BY sort_order, label`, [quoteId]);
  return {
    options: rows.map((row) => ({
      id: str(row.id),
      quoteId: str(row.quote_id),
      label: str(row.label),
      description: str(row.description),
      qualityName: str(row.quality_name),
      recommended: num(row.recommended) === 1,
      selected: num(row.selected) === 1,
      partSellCents: num(row.part_sell_cents),
      labourCents: num(row.labour_cents),
      totalCents: num(row.total_cents),
      estimatedMinutes: num(row.estimated_minutes),
      partId: row.part_id ? str(row.part_id) : null,
      warrantyDays: num(row.warranty_days),
      sortOrder: num(row.sort_order),
    })),
  };
}

export async function saveQuoteOption(
  db: Db,
  actor: Actor,
  quoteId: string,
  input: {
    id?: string;
    label: string;
    description?: string;
    qualityName?: string;
    recommended?: boolean;
    partSellCents?: number;
    labourCents?: number;
    estimatedMinutes?: number;
    partId?: string | null;
    warrantyDays?: number;
    sortOrder?: number;
  },
) {
  assertCan(actor, "quotes.edit");
  await ensureQuoteCompleteSchema(db);
  const quote = await one(db, `SELECT * FROM quotes WHERE id = $1`, [quoteId]);
  if (!quote) throw new HttpError(404, "Quote not found.");
  if (!["draft"].includes(str(quote.status))) throw new HttpError(409, "Only draft quotes can change options.");
  const oid = input.id?.trim() || id();
  const partSell = Math.max(0, input.partSellCents ?? 0);
  const labour = Math.max(0, input.labourCents ?? 0);
  const total = partSell + labour;
  const existing = await one(db, `SELECT id FROM quote_options WHERE id = $1`, [oid]);
  const values = [
    oid,
    quoteId,
    input.label.trim(),
    input.description ?? "",
    input.qualityName ?? "",
    input.recommended ? 1 : 0,
    partSell,
    labour,
    total,
    input.estimatedMinutes ?? 60,
    input.partId ?? null,
    input.warrantyDays ?? 90,
    input.sortOrder ?? 0,
  ];
  if (existing) {
    await db.query(
      `UPDATE quote_options SET label=$3, description=$4, quality_name=$5, recommended=$6, part_sell_cents=$7, labour_cents=$8,
       total_cents=$9, estimated_minutes=$10, part_id=$11, warranty_days=$12, sort_order=$13 WHERE id=$1`,
      [oid, quoteId, ...values.slice(2)],
    );
  } else {
    await db.query(
      `INSERT INTO quote_options(id, quote_id, label, description, quality_name, recommended, selected, part_sell_cents, labour_cents, total_cents, estimated_minutes, part_id, warranty_days, sort_order)
       VALUES ($1,$2,$3,$4,$5,$6,0,$7,$8,$9,$10,$11,$12,$13)`,
      values,
    );
  }
  await audit(db, actor.id, "quote.option.save", "quote", quoteId, { optionId: oid, label: input.label });
  return listQuoteOptions(db, quoteId);
}

export async function deleteQuoteOption(db: Db, actor: Actor, optionId: string) {
  assertCan(actor, "quotes.edit");
  const row = await one(db, `SELECT * FROM quote_options WHERE id = $1`, [optionId]);
  if (!row) throw new HttpError(404, "Option not found.");
  const quote = await one(db, `SELECT status FROM quotes WHERE id = $1`, [str(row.quote_id)]);
  if (quote && str(quote.status) !== "draft") throw new HttpError(409, "Only draft quotes can change options.");
  await db.query(`DELETE FROM quote_options WHERE id = $1`, [optionId]);
  return listQuoteOptions(db, str(row.quote_id));
}

/** Build Soft/Hard OLED style options onto a draft quote from catalogue + inventory. */
export async function seedQuoteOptionsFromCatalogue(
  db: Db,
  actor: Actor,
  jobId: string,
  input: { serviceId: string; brand: string; model: string },
) {
  assertCan(actor, "quotes.edit");
  await ensureQuoteCompleteSchema(db);
  const quote = await one(db, `SELECT * FROM quotes WHERE job_id = $1 AND status = 'draft' ORDER BY version DESC LIMIT 1`, [jobId]);
  if (!quote) throw new HttpError(409, "Create a draft quote first.");
  const labour = await resolveLabourCents(db, input.serviceId, input.brand, input.model);
  const qualities = await many(
    db,
    `SELECT * FROM part_qualities WHERE enabled = 1 AND archived = 0 ORDER BY sort_order LIMIT 8`,
  );
  const pricing = await setting(db, "pricing", DEFAULT_PRICING) as typeof DEFAULT_PRICING & { defaultMarkupBps?: number };
  await db.query(`DELETE FROM quote_options WHERE quote_id = $1`, [str(quote.id)]);
  let order = 0;
  for (const q of qualities) {
    const part = (await one(
      db,
      `SELECT * FROM parts WHERE active = 1 AND (models ILIKE $1 OR name ILIKE $1)
         AND (grade ILIKE $2 OR name ILIKE $2 OR name ILIKE $3)
       ORDER BY on_hand DESC LIMIT 1`,
      [`%${input.model.split(/\s+/).slice(0, 2).join("%")}%`, `%${str(q.name)}%`, `%${str(q.code)}%`],
    )) as PartRow | null;
    let partSell = 0;
    let partId: string | null = null;
    if (part) {
      const priced = await pricePart(db, part);
      partSell = priced.sellCents;
      partId = str(part.id);
    } else {
      // illustrative cost band so options still show when stock is empty
      partSell = applyMarkup(15000 + order * 4000, pricing.defaultMarkupBps ?? pricing.shopMarkupBps ?? 1000);
    }
    const preview = computeQuotePreview(
      { partSellCents: partSell, labourCents: labour.labourCents },
      pricing,
    );
    await db.query(
      `INSERT INTO quote_options(id, quote_id, label, description, quality_name, recommended, selected, part_sell_cents, labour_cents, total_cents, estimated_minutes, part_id, warranty_days, sort_order)
       VALUES ($1,$2,$3,$4,$5,$6,0,$7,$8,$9,$10,$11,$12,$13)`,
      [
        id(),
        str(quote.id),
        str(q.name),
        str(q.description),
        str(q.name),
        num(q.recommended) === 1 ? 1 : 0,
        preview.partSellCents,
        preview.labourCents,
        preview.totalCents,
        labour.estimatedMinutes,
        partId,
        num(q.warranty_days) || 90,
        order,
      ],
    );
    order += 1;
  }
  await audit(db, actor.id, "quote.options.seed", "quote", str(quote.id), { serviceId: input.serviceId });
  return listQuoteOptions(db, str(quote.id));
}

export async function selectQuoteOption(db: Db, actor: Actor, optionId: string) {
  assertCan(actor, "quotes.edit");
  await ensureQuoteCompleteSchema(db);
  const option = await one(db, `SELECT * FROM quote_options WHERE id = $1`, [optionId]);
  if (!option) throw new HttpError(404, "Option not found.");
  const quote = await one(db, `SELECT * FROM quotes WHERE id = $1`, [str(option.quote_id)]);
  if (!quote) throw new HttpError(404, "Quote not found.");
  if (!["draft", "issued"].includes(str(quote.status))) {
    throw new HttpError(409, "This quote can no longer change the selected option.");
  }
  await db.query(`UPDATE quote_options SET selected = 0 WHERE quote_id = $1`, [str(quote.id)]);
  await db.query(`UPDATE quote_options SET selected = 1 WHERE id = $1`, [optionId]);

  // Rebuild part + labour lines from the selected option (keep discounts).
  const lines = await many(db, `SELECT * FROM quote_lines WHERE quote_id = $1`, [str(quote.id)]);
  for (const line of lines) {
    if (str(line.kind) === "discount") continue;
    await db.query(`DELETE FROM quote_lines WHERE id = $1`, [str(line.id)]);
  }
  let position = 0;
  if (num(option.part_sell_cents) > 0) {
    const part = option.part_id ? await one(db, `SELECT * FROM parts WHERE id = $1`, [str(option.part_id)]) : null;
    await db.query(
      `INSERT INTO quote_lines(id, quote_id, kind, part_id, sku, description, qty, unit_cents, cost_cents, gst_treatment, position)
       VALUES ($1,$2,'part',$3,$4,$5,1,$6,$7,'inclusive',$8)`,
      [
        id(),
        str(quote.id),
        option.part_id ? str(option.part_id) : null,
        part ? str(part.sku) : null,
        `${str(option.label)}${str(option.quality_name) ? ` · ${str(option.quality_name)}` : ""}`,
        num(option.part_sell_cents),
        part ? num(part.cost_cents) : null,
        position++,
      ],
    );
  }
  await db.query(
    `INSERT INTO quote_lines(id, quote_id, kind, description, qty, unit_cents, cost_cents, gst_treatment, position)
     VALUES ($1,$2,'labour',$3,1,$4,NULL,'inclusive',$5)`,
    [id(), str(quote.id), `Labour · ${str(option.label)}`, num(option.labour_cents), position++],
  );
  const discounts = await many(db, `SELECT * FROM quote_lines WHERE quote_id = $1 AND kind = 'discount'`, [str(quote.id)]);
  for (const d of discounts) {
    await db.query(`UPDATE quote_lines SET position = $2 WHERE id = $1`, [str(d.id), position++]);
  }
  const { quoteTotals } = await import("@workshop/domain");
  const { linesFor } = await import("./readmodel.js");
  const pricing = await setting(db, "pricing", DEFAULT_PRICING);
  const rebuilt = await linesFor(db, "quote_lines", "quote_id", str(quote.id));
  const totals = quoteTotals(rebuilt, pricing.gstRegistered, pricing.gstRateBps);
  await db.query(`UPDATE quotes SET total_cents = $2, gst_cents = $3 WHERE id = $1`, [
    str(quote.id),
    totals.totalCents,
    totals.gstCents,
  ]);
  await audit(db, actor.id, "quote.option.select", "quote", str(quote.id), { optionId, totalCents: totals.totalCents });
  return { ok: true, quoteId: str(quote.id), optionId, ...totals, options: (await listQuoteOptions(db, str(quote.id))).options };
}

export async function recordQuoteAcceptance(
  db: Db,
  actor: Actor | null,
  jobId: string,
  input: {
    method: "staff" | "signature" | "portal" | "verbal" | "written";
    customerName?: string;
    signatureData?: string;
    optionId?: string;
  },
) {
  await ensureQuoteCompleteSchema(db);
  const quote = await one(db, `SELECT * FROM quotes WHERE job_id = $1 AND status IN ('issued','approved') ORDER BY version DESC LIMIT 1`, [jobId]);
  if (!quote) throw new HttpError(409, "No issued quote to accept.");
  if (input.optionId) {
    if (!actor) throw new HttpError(401, "Sign in to select an option.");
    await selectQuoteOption(db, actor, input.optionId);
  }
  const doc = await getQuoteDocumentSettings(db);
  if (doc.requireSignature && input.method === "signature" && !input.signatureData) {
    throw new HttpError(400, "A signature is required.");
  }
  const acceptanceId = id();
  const selected = await one(db, `SELECT * FROM quote_options WHERE quote_id = $1 AND selected = 1 LIMIT 1`, [str(quote.id)]);
  await db.query(
    `INSERT INTO quote_acceptances(id, quote_id, job_id, option_id, accepted_total_cents, method, customer_name, signature_data, terms_version, accepted_at, actor_id)
     VALUES ($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11)`,
    [
      acceptanceId,
      str(quote.id),
      jobId,
      selected ? str(selected.id) : input.optionId ?? null,
      num(quote.total_cents),
      input.method,
      input.customerName ?? "",
      input.signatureData ?? null,
      `doc:${doc.validityDays}:${doc.footerText.slice(0, 40)}`,
      nowIso(),
      actor?.id ?? null,
    ],
  );
  await audit(db, actor?.id ?? null, "quote.acceptance.record", "quote", str(quote.id), { method: input.method, acceptanceId });
  return { acceptanceId, quoteId: str(quote.id) };
}

export async function quoteAnalytics(db: Db, fromDay: string, toDay: string) {
  await ensureQuoteCompleteSchema(db);
  const created = await one<{ n: number; value_cents: number }>(
    db,
    `SELECT COUNT(*)::int AS n, COALESCE(SUM(COALESCE(total_cents,0)),0)::int AS value_cents
     FROM quotes WHERE issued_at IS NOT NULL AND substr(issued_at,1,10) BETWEEN $1 AND $2`,
    [fromDay, toDay],
  );
  const byStatus = await many(
    db,
    `SELECT status, COUNT(*)::int AS n, COALESCE(SUM(COALESCE(total_cents,0)),0)::int AS value_cents
     FROM quotes
     WHERE COALESCE(issued_at, decided_at, created_at) IS NOT NULL
       AND substr(COALESCE(issued_at, decided_at, created_at),1,10) BETWEEN $1 AND $2
     GROUP BY status`,
    [fromDay, toDay],
  );
  const statusMap: Record<string, { count: number; valueCents: number }> = {};
  for (const row of byStatus) statusMap[str(row.status)] = { count: num(row.n), valueCents: num(row.value_cents) };
  const accepted = statusMap.approved?.count ?? 0;
  const declined = statusMap.declined?.count ?? 0;
  const decided = accepted + declined;
  const topRepairs = await many(
    db,
    `SELECT description, COUNT(*)::int AS n
     FROM quote_lines WHERE kind = 'labour'
       AND quote_id IN (SELECT id FROM quotes WHERE substr(COALESCE(issued_at, created_at),1,10) BETWEEN $1 AND $2)
     GROUP BY description ORDER BY n DESC LIMIT 10`,
    [fromDay, toDay],
  );
  const topDevices = await many(
    db,
    `SELECT trim(j.brand || ' ' || j.model) AS device, COUNT(*)::int AS n
     FROM quotes q JOIN jobs j ON j.id = q.job_id
     WHERE substr(COALESCE(q.issued_at, q.created_at),1,10) BETWEEN $1 AND $2
     GROUP BY 1 ORDER BY n DESC LIMIT 10`,
    [fromDay, toDay],
  );
  const qualities = await many(
    db,
    `SELECT quality_name, COUNT(*)::int AS n FROM quote_options
     WHERE quality_name <> '' GROUP BY quality_name ORDER BY n DESC LIMIT 10`,
  );
  const staff = await many(
    db,
    `SELECT COALESCE(u.name,'(system)') AS staff, COUNT(*)::int AS n
     FROM quote_acceptances a LEFT JOIN users u ON u.id = a.actor_id
     WHERE substr(a.accepted_at,1,10) BETWEEN $1 AND $2
     GROUP BY 1 ORDER BY n DESC LIMIT 10`,
    [fromDay, toDay],
  );
  return {
    from: fromDay,
    to: toDay,
    totalIssued: num(created?.n),
    totalQuotedValueCents: num(created?.value_cents),
    accepted,
    declined,
    expired: statusMap.superseded?.count ?? 0,
    conversionRate: decided > 0 ? Math.round((accepted / decided) * 1000) / 10 : 0,
    acceptedValueCents: statusMap.approved?.valueCents ?? 0,
    averageQuoteCents: num(created?.n) > 0 ? Math.round(num(created?.value_cents) / num(created?.n)) : 0,
    outstandingValueCents: (statusMap.issued?.valueCents ?? 0) + (statusMap.draft?.valueCents ?? 0),
    topRepairs: topRepairs.map((r) => ({ name: str(r.description), count: num(r.n) })),
    topDevices: topDevices.map((r) => ({ name: str(r.device), count: num(r.n) })),
    topQualities: qualities.map((r) => ({ name: str(r.quality_name), count: num(r.n) })),
    byStaff: staff.map((r) => ({ name: str(r.staff), count: num(r.n) })),
  };
}

export function quoteAnalyticsCsv(report: Awaited<ReturnType<typeof quoteAnalytics>>): string {
  const lines = [
    "metric,value",
    `from,${report.from}`,
    `to,${report.to}`,
    `total_issued,${report.totalIssued}`,
    `total_quoted_value_cents,${report.totalQuotedValueCents}`,
    `accepted,${report.accepted}`,
    `declined,${report.declined}`,
    `conversion_rate,${report.conversionRate}`,
    `accepted_value_cents,${report.acceptedValueCents}`,
    `average_quote_cents,${report.averageQuoteCents}`,
    `outstanding_value_cents,${report.outstandingValueCents}`,
    "",
    "top_repairs,count",
    ...report.topRepairs.map((r) => `"${r.name.replaceAll('"', '""')}",${r.count}`),
    "",
    "top_devices,count",
    ...report.topDevices.map((r) => `"${r.name.replaceAll('"', '""')}",${r.count}`),
  ];
  return lines.join("\n");
}

export async function listPrintHistory(db: Db, limit = 50) {
  const rows = await many(
    db,
    `SELECT p.*, u.name AS actor_name
     FROM print_queue p
     LEFT JOIN users u ON u.id = p.created_by
     ORDER BY p.created_at DESC
     LIMIT $1`,
    [Math.min(Math.max(limit, 1), 200)],
  );
  return {
    items: rows.map((row) => ({
      id: str(row.id),
      kind: str(row.kind),
      jobId: row.job_id ? str(row.job_id) : null,
      path: str(row.path),
      label: str(row.label),
      status: str(row.status),
      attempts: num(row.attempts),
      lastError: row.last_error ? str(row.last_error) : null,
      createdAt: str(row.created_at),
      actorName: row.actor_name ? str(row.actor_name) : null,
    })),
  };
}

function renderEmailTemplate(template: string, vars: Record<string, string>) {
  let out = template;
  for (const [key, value] of Object.entries(vars)) out = out.replaceAll(`{{${key}}}`, value);
  return out;
}

export async function sendQuoteEmail(
  db: Db,
  actor: Actor,
  jobId: string,
  templateKey: keyof EmailTemplates = "quote",
) {
  assertCan(actor, "quotes.edit");
  await ensureQuoteCompleteSchema(db);
  const job = await one(db, `SELECT * FROM jobs WHERE id = $1 OR number = $1`, [jobId]);
  if (!job) throw new HttpError(404, "Job not found.");
  const customer = await one(db, `SELECT * FROM customers WHERE id = $1`, [str(job.customer_id)]);
  if (!customer || !str(customer.email)) throw new HttpError(409, "This customer has no email address.");
  const quote = await one(db, `SELECT * FROM quotes WHERE job_id = $1 ORDER BY version DESC LIMIT 1`, [str(job.id)]);
  const shop = await setting(db, "shop", DEFAULT_SHOP);
  const templates = await getEmailTemplates(db);
  const portal = await one(db, `SELECT token FROM customer_portals WHERE job_id = $1 ORDER BY created_at DESC LIMIT 1`, [str(job.id)]);
  const link = portal ? `/p/${str(portal.token)}` : "";
  const body = renderEmailTemplate(templates[templateKey] ?? templates.quote, {
    customer: str(customer.name).split(" ")[0] || str(customer.name),
    business: shop.name,
    quote: str(job.number),
    device: `${str(job.brand)} ${str(job.model)}`.trim(),
    repair: str(job.fault_description || job.brief || "repair"),
    total: formatAud(num(quote?.total_cents)),
    expiry: quote?.expires_on ? str(quote.expires_on) : "",
    link,
  });
  const subject = `${shop.name} quote ${str(job.number)}`;
  const { sendConfiguredEmail } = await import("./email-integration.js");
  const delivery = await sendConfiguredEmail(db, {
    to: str(customer.email),
    subject,
    text: body,
  });
  const status =
    delivery.status === "sent"
      ? "sent"
      : delivery.status === "failed"
        ? "failed"
        : delivery.status === "queued"
          ? "queued"
          : "simulated";
  const messageId = id();
  await db.query(
    `INSERT INTO quote_messages(id, job_id, quote_id, channel, template_key, to_address, subject, body, status, provider_id, created_at, actor_id)
     VALUES ($1,$2,$3,'email',$4,$5,$6,$7,$8,$9,$10,$11)`,
    [
      messageId,
      str(job.id),
      quote ? str(quote.id) : null,
      templateKey,
      str(customer.email),
      subject,
      body,
      status,
      delivery.providerId ?? null,
      nowIso(),
      actor.id,
    ],
  );
  await audit(db, actor.id, "quote.email", "job", str(job.id), {
    templateKey,
    to: str(customer.email),
    status,
    reason: delivery.reason ?? null,
  });
  if (status === "failed") {
    throw new HttpError(502, delivery.reason || "Email delivery failed.");
  }
  return {
    id: messageId,
    status,
    subject,
    body,
    to: str(customer.email),
    reason: delivery.reason ?? null,
    providerId: delivery.providerId ?? null,
  };
}

export async function createPublicEnquiry(
  db: Db,
  input: {
    name: string;
    phone?: string;
    email?: string;
    brand: string;
    model: string;
    serviceId?: string;
    qualityId?: string;
    notes?: string;
  },
) {
  await ensureQuoteCompleteSchema(db);
  let estimatedTotal: number | null = null;
  if (input.serviceId) {
    try {
      const { calculateQuickQuote } = await import("./quote-system.js");
      const quick = await calculateQuickQuote(db, {
        deviceCategory: "phone",
        brand: input.brand,
        model: input.model,
        serviceId: input.serviceId,
        qualityId: input.qualityId,
      });
      estimatedTotal = quick.pricing.totalCents;
    } catch {
      estimatedTotal = null;
    }
  }
  const enquiryId = id();
  await db.query(
    `INSERT INTO public_quote_enquiries(id, name, phone, email, brand, model, service_id, quality_id, estimated_total_cents, notes, status, created_at)
     VALUES ($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,'new',$11)`,
    [
      enquiryId,
      input.name.trim(),
      input.phone?.trim() ?? "",
      input.email?.trim() ?? "",
      input.brand.trim(),
      input.model.trim(),
      input.serviceId ?? null,
      input.qualityId ?? null,
      estimatedTotal,
      input.notes?.trim() ?? "",
      nowIso(),
    ],
  );
  return {
    id: enquiryId,
    estimatedTotalCents: estimatedTotal,
    message: "Enquiry received. A workshop staff member will follow up — this is not a formal repair quote.",
  };
}

export async function listPublicEnquiries(db: Db, actor: Actor) {
  assertCan(actor, "quotes.edit");
  await ensureQuoteCompleteSchema(db);
  const rows = await many(db, `SELECT * FROM public_quote_enquiries ORDER BY created_at DESC LIMIT 100`);
  return {
    enquiries: rows.map((row) => ({
      id: str(row.id),
      name: str(row.name),
      phone: str(row.phone),
      email: str(row.email),
      brand: str(row.brand),
      model: str(row.model),
      serviceId: row.service_id ? str(row.service_id) : null,
      estimatedTotalCents: row.estimated_total_cents == null ? null : num(row.estimated_total_cents),
      notes: str(row.notes),
      status: str(row.status),
      createdAt: str(row.created_at),
    })),
  };
}

/** Square-ready deposit amount suggestion from quote balance. */
export async function quotePaymentSummary(db: Db, jobId: string) {
  const { jobBundle } = await import("./readmodel.js");
  const bundle = await jobBundle(db, jobId);
  if (!bundle) throw new HttpError(404, "Job not found.");
  const diagnostic = await setting(db, "diagnostic", { feeCents: 3000, policy: "apply_to_repair" as const });
  return {
    quoteStatus: bundle.quote?.status ?? "none",
    quoteTotalCents: bundle.quote?.summary?.totalCents ?? 0,
    balanceCents: bundle.money.squareRepairCents + bundle.money.diagnosticDueCents,
    repairDueCents: bundle.money.repairDueCents,
    diagnosticDueCents: bundle.money.diagnosticDueCents,
    creditCents: bundle.money.creditCents,
    suggestedDepositCents: Math.min(
      Math.max(bundle.money.squareRepairCents, 0),
      Math.max(Math.round((bundle.quote?.summary?.totalCents ?? 0) * 0.5), diagnostic.feeCents),
    ),
    invoiceId: bundle.invoice ? str(bundle.invoice.id) : null,
  };
}
