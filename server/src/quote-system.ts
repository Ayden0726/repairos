/**
 * Quote System — repair catalogue, part qualities, labour overrides, pricing preview, quick quote, stats.
 */
import { applyMarkup, gstIncludedCents } from "@workshop/domain";
import type { Db } from "./db.js";
import { pricePart, type PartRow } from "./readmodel.js";
import {
  DEFAULT_PRICING,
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
  type Actor,
} from "./util.js";

export type RepairService = {
  id: string;
  name: string;
  description: string;
  deviceCategories: string[];
  labourCents: number;
  estimatedMinutes: number;
  warrantyDays: number;
  enabled: boolean;
  sortOrder: number;
  requiresAssessment: boolean;
  publicQuote: boolean;
};

export type PartQuality = {
  id: string;
  name: string;
  code: string;
  description: string;
  warrantyDays: number;
  recommended: boolean;
  enabled: boolean;
  sortOrder: number;
  applicableParts: string[]; // e.g. ["screen"]
};

export type LabourOverride = {
  id: string;
  serviceId: string;
  brand: string;
  model: string;
  labourCents: number;
};

export type RepairCatalogue = {
  services: RepairService[];
  qualities: PartQuality[];
  labourOverrides: LabourOverride[];
  defaultMarkupBps: number;
  quoteValidityDays: number;
};

const DEFAULT_SERVICES: Omit<RepairService, "id">[] = [
  { name: "Screen replacement", description: "Display assembly replacement", deviceCategories: ["phone", "tablet"], labourCents: 8000, estimatedMinutes: 60, warrantyDays: 90, enabled: true, sortOrder: 10, requiresAssessment: false, publicQuote: true },
  { name: "Battery replacement", description: "Battery swap and health check", deviceCategories: ["phone", "tablet", "laptop"], labourCents: 6000, estimatedMinutes: 30, warrantyDays: 90, enabled: true, sortOrder: 20, requiresAssessment: false, publicQuote: true },
  { name: "Charging port", description: "Charge port / dock flex", deviceCategories: ["phone", "tablet"], labourCents: 9000, estimatedMinutes: 90, warrantyDays: 90, enabled: true, sortOrder: 30, requiresAssessment: false, publicQuote: true },
  { name: "Back glass replacement", description: "Rear glass", deviceCategories: ["phone"], labourCents: 10000, estimatedMinutes: 120, warrantyDays: 90, enabled: true, sortOrder: 40, requiresAssessment: false, publicQuote: true },
  { name: "Camera replacement", description: "Rear or front camera", deviceCategories: ["phone", "tablet"], labourCents: 6000, estimatedMinutes: 45, warrantyDays: 90, enabled: true, sortOrder: 50, requiresAssessment: false, publicQuote: true },
  { name: "Earpiece replacement", description: "Ear speaker", deviceCategories: ["phone"], labourCents: 5000, estimatedMinutes: 30, warrantyDays: 90, enabled: true, sortOrder: 60, requiresAssessment: false, publicQuote: true },
  { name: "Loudspeaker replacement", description: "Bottom speaker", deviceCategories: ["phone", "tablet"], labourCents: 5000, estimatedMinutes: 30, warrantyDays: 90, enabled: true, sortOrder: 70, requiresAssessment: false, publicQuote: true },
  { name: "Microphone replacement", description: "Mic flex / board", deviceCategories: ["phone"], labourCents: 5000, estimatedMinutes: 45, warrantyDays: 90, enabled: true, sortOrder: 80, requiresAssessment: false, publicQuote: true },
  { name: "Button replacement", description: "Power / volume / mute", deviceCategories: ["phone"], labourCents: 5000, estimatedMinutes: 45, warrantyDays: 90, enabled: true, sortOrder: 90, requiresAssessment: false, publicQuote: true },
  { name: "Diagnostics", description: "Hardware/software assessment", deviceCategories: ["phone", "tablet", "laptop", "desktop"], labourCents: 5000, estimatedMinutes: 30, warrantyDays: 0, enabled: true, sortOrder: 100, requiresAssessment: false, publicQuote: true },
  { name: "Software troubleshooting", description: "OS / app issues", deviceCategories: ["phone", "tablet", "laptop", "desktop"], labourCents: 5000, estimatedMinutes: 60, warrantyDays: 30, enabled: true, sortOrder: 110, requiresAssessment: false, publicQuote: true },
  { name: "Data transfer", description: "Copy data to another device", deviceCategories: ["phone", "tablet", "laptop"], labourCents: 5000, estimatedMinutes: 45, warrantyDays: 0, enabled: true, sortOrder: 120, requiresAssessment: false, publicQuote: true },
  { name: "Laptop screen replacement", description: "LCD / OLED panel", deviceCategories: ["laptop"], labourCents: 12000, estimatedMinutes: 90, warrantyDays: 90, enabled: true, sortOrder: 200, requiresAssessment: false, publicQuote: true },
  { name: "Keyboard replacement", description: "Laptop keyboard", deviceCategories: ["laptop"], labourCents: 10000, estimatedMinutes: 90, warrantyDays: 90, enabled: true, sortOrder: 210, requiresAssessment: false, publicQuote: true },
  { name: "RAM upgrade", description: "Memory install", deviceCategories: ["laptop", "desktop"], labourCents: 6000, estimatedMinutes: 30, warrantyDays: 90, enabled: true, sortOrder: 220, requiresAssessment: false, publicQuote: true },
  { name: "SSD upgrade", description: "Storage upgrade + clone", deviceCategories: ["laptop", "desktop"], labourCents: 8000, estimatedMinutes: 60, warrantyDays: 90, enabled: true, sortOrder: 230, requiresAssessment: false, publicQuote: true },
  { name: "Cooling system cleaning", description: "Dust-out + thermal paste", deviceCategories: ["laptop", "desktop"], labourCents: 9000, estimatedMinutes: 60, warrantyDays: 30, enabled: true, sortOrder: 240, requiresAssessment: false, publicQuote: true },
  { name: "Windows installation", description: "Fresh OS install", deviceCategories: ["laptop", "desktop"], labourCents: 10000, estimatedMinutes: 90, warrantyDays: 30, enabled: true, sortOrder: 250, requiresAssessment: false, publicQuote: true },
];

const DEFAULT_QUALITIES: Omit<PartQuality, "id">[] = [
  { name: "Soft OLED", code: "SO", description: "Flexible OLED · Recommended", warrantyDays: 90, recommended: true, enabled: true, sortOrder: 10, applicableParts: ["screen"] },
  { name: "Hard OLED", code: "HO", description: "Budget OLED replacement", warrantyDays: 90, recommended: false, enabled: true, sortOrder: 20, applicableParts: ["screen"] },
  { name: "LCD", code: "LCD", description: "LCD / Incell display", warrantyDays: 90, recommended: false, enabled: true, sortOrder: 30, applicableParts: ["screen"] },
  { name: "Genuine display", code: "GEN", description: "Original manufacturer part", warrantyDays: 90, recommended: false, enabled: true, sortOrder: 40, applicableParts: ["screen"] },
  { name: "Premium aftermarket", code: "PRM", description: "High-grade aftermarket", warrantyDays: 90, recommended: false, enabled: true, sortOrder: 50, applicableParts: ["screen", "battery", "camera"] },
  { name: "Standard aftermarket", code: "AM", description: "Standard aftermarket", warrantyDays: 60, recommended: false, enabled: true, sortOrder: 60, applicableParts: ["screen", "battery", "camera", "charging"] },
  { name: "Refurbished original", code: "REF", description: "Refurbished OEM part", warrantyDays: 90, recommended: false, enabled: true, sortOrder: 70, applicableParts: ["screen", "battery"] },
];

function withIds<T extends object>(rows: T[]): (T & { id: string })[] {
  return rows.map((row) => ({ ...row, id: id() }));
}

export async function ensureQuoteSystemDefaults(db: Db) {
  await db.exec(`
CREATE TABLE IF NOT EXISTS repair_services (
  id TEXT PRIMARY KEY,
  name TEXT NOT NULL,
  description TEXT NOT NULL DEFAULT '',
  device_categories_json TEXT NOT NULL DEFAULT '[]',
  labour_cents INTEGER NOT NULL DEFAULT 0,
  estimated_minutes INTEGER NOT NULL DEFAULT 30,
  warranty_days INTEGER NOT NULL DEFAULT 90,
  enabled INTEGER NOT NULL DEFAULT 1,
  sort_order INTEGER NOT NULL DEFAULT 100,
  requires_assessment INTEGER NOT NULL DEFAULT 0,
  public_quote INTEGER NOT NULL DEFAULT 1,
  archived INTEGER NOT NULL DEFAULT 0
);
CREATE TABLE IF NOT EXISTS part_qualities (
  id TEXT PRIMARY KEY,
  name TEXT NOT NULL,
  code TEXT NOT NULL,
  description TEXT NOT NULL DEFAULT '',
  warranty_days INTEGER NOT NULL DEFAULT 90,
  recommended INTEGER NOT NULL DEFAULT 0,
  enabled INTEGER NOT NULL DEFAULT 1,
  sort_order INTEGER NOT NULL DEFAULT 100,
  applicable_parts_json TEXT NOT NULL DEFAULT '[]',
  archived INTEGER NOT NULL DEFAULT 0
);
CREATE TABLE IF NOT EXISTS labour_overrides (
  id TEXT PRIMARY KEY,
  service_id TEXT NOT NULL,
  brand TEXT NOT NULL DEFAULT '',
  model TEXT NOT NULL DEFAULT '',
  labour_cents INTEGER NOT NULL
);
`);
  const svcCount = await one<{ n: number }>(db, `SELECT COUNT(*)::int AS n FROM repair_services`);
  if (num(svcCount?.n) === 0) {
    for (const row of withIds(DEFAULT_SERVICES)) {
      await db.query(
        `INSERT INTO repair_services(id, name, description, device_categories_json, labour_cents, estimated_minutes, warranty_days, enabled, sort_order, requires_assessment, public_quote)
         VALUES ($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11)`,
        [row.id, row.name, row.description, JSON.stringify(row.deviceCategories), row.labourCents, row.estimatedMinutes, row.warrantyDays, row.enabled ? 1 : 0, row.sortOrder, row.requiresAssessment ? 1 : 0, row.publicQuote ? 1 : 0],
      );
    }
  }
  const qCount = await one<{ n: number }>(db, `SELECT COUNT(*)::int AS n FROM part_qualities`);
  if (num(qCount?.n) === 0) {
    for (const row of withIds(DEFAULT_QUALITIES)) {
      await db.query(
        `INSERT INTO part_qualities(id, name, code, description, warranty_days, recommended, enabled, sort_order, applicable_parts_json)
         VALUES ($1,$2,$3,$4,$5,$6,$7,$8,$9)`,
        [row.id, row.name, row.code, row.description, row.warrantyDays, row.recommended ? 1 : 0, row.enabled ? 1 : 0, row.sortOrder, JSON.stringify(row.applicableParts)],
      );
    }
  }
  const pricing = await setting(db, "pricing", DEFAULT_PRICING);
  if ((pricing as { defaultMarkupBps?: number }).defaultMarkupBps == null) {
    await putSetting(db, "pricing", { ...pricing, defaultMarkupBps: pricing.shopMarkupBps ?? 1000 });
  }
  const quoteDoc = await setting(db, "quote_document", null);
  if (!quoteDoc) {
    await putSetting(db, "quote_document", {
      validityDays: 14,
      showPartQuality: true,
      showDuration: true,
      footerText: "Prices include applicable GST where registered. Australian Consumer Law rights apply.",
    });
  }
}

function mapService(row: Record<string, unknown>): RepairService {
  let cats: string[] = [];
  try { cats = JSON.parse(str(row.device_categories_json) || "[]"); } catch { cats = []; }
  return {
    id: str(row.id),
    name: str(row.name),
    description: str(row.description),
    deviceCategories: cats,
    labourCents: num(row.labour_cents),
    estimatedMinutes: num(row.estimated_minutes),
    warrantyDays: num(row.warranty_days),
    enabled: num(row.enabled) === 1,
    sortOrder: num(row.sort_order),
    requiresAssessment: num(row.requires_assessment) === 1,
    publicQuote: num(row.public_quote) === 1,
  };
}

function mapQuality(row: Record<string, unknown>): PartQuality {
  let parts: string[] = [];
  try { parts = JSON.parse(str(row.applicable_parts_json) || "[]"); } catch { parts = []; }
  return {
    id: str(row.id),
    name: str(row.name),
    code: str(row.code),
    description: str(row.description),
    warrantyDays: num(row.warranty_days),
    recommended: num(row.recommended) === 1,
    enabled: num(row.enabled) === 1,
    sortOrder: num(row.sort_order),
    applicableParts: parts,
  };
}

export async function getRepairCatalogue(db: Db): Promise<RepairCatalogue> {
  await ensureQuoteSystemDefaults(db);
  const services = (await many(db, `SELECT * FROM repair_services WHERE archived = 0 ORDER BY sort_order, name`)).map(mapService);
  const qualities = (await many(db, `SELECT * FROM part_qualities WHERE archived = 0 ORDER BY sort_order, name`)).map(mapQuality);
  const overrides = (await many(db, `SELECT * FROM labour_overrides ORDER BY brand, model`)).map((row) => ({
    id: str(row.id),
    serviceId: str(row.service_id),
    brand: str(row.brand),
    model: str(row.model),
    labourCents: num(row.labour_cents),
  }));
  const pricing = await setting(db, "pricing", DEFAULT_PRICING) as typeof DEFAULT_PRICING & { defaultMarkupBps?: number };
  const doc = await setting(db, "quote_document", { validityDays: 14 }) as { validityDays?: number };
  return {
    services,
    qualities,
    labourOverrides: overrides,
    defaultMarkupBps: pricing.defaultMarkupBps ?? pricing.shopMarkupBps ?? 1000,
    quoteValidityDays: doc.validityDays ?? 14,
  };
}

export async function saveRepairService(db: Db, actor: Actor, input: Partial<RepairService> & { name: string; id?: string }) {
  assertCan(actor, "pricing.manage");
  await ensureQuoteSystemDefaults(db);
  const sid = input.id?.trim() || id();
  const existing = await one(db, `SELECT id FROM repair_services WHERE id = $1`, [sid]);
  const cats = JSON.stringify(input.deviceCategories ?? ["phone"]);
  if (existing) {
    await db.query(
      `UPDATE repair_services SET name=$2, description=$3, device_categories_json=$4, labour_cents=$5, estimated_minutes=$6,
       warranty_days=$7, enabled=$8, sort_order=$9, requires_assessment=$10, public_quote=$11 WHERE id=$1`,
      [sid, input.name.trim(), input.description ?? "", cats, input.labourCents ?? 0, input.estimatedMinutes ?? 30, input.warrantyDays ?? 90, input.enabled === false ? 0 : 1, input.sortOrder ?? 100, input.requiresAssessment ? 1 : 0, input.publicQuote === false ? 0 : 1],
    );
  } else {
    await db.query(
      `INSERT INTO repair_services(id, name, description, device_categories_json, labour_cents, estimated_minutes, warranty_days, enabled, sort_order, requires_assessment, public_quote)
       VALUES ($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11)`,
      [sid, input.name.trim(), input.description ?? "", cats, input.labourCents ?? 0, input.estimatedMinutes ?? 30, input.warrantyDays ?? 90, input.enabled === false ? 0 : 1, input.sortOrder ?? 100, input.requiresAssessment ? 1 : 0, input.publicQuote === false ? 0 : 1],
    );
  }
  await audit(db, actor.id, "catalogue.service.save", "repair_service", sid, { name: input.name });
  return getRepairCatalogue(db);
}

export async function savePartQuality(db: Db, actor: Actor, input: Partial<PartQuality> & { name: string; code: string; id?: string }) {
  assertCan(actor, "pricing.manage");
  await ensureQuoteSystemDefaults(db);
  const qid = input.id?.trim() || id();
  const existing = await one(db, `SELECT id FROM part_qualities WHERE id = $1`, [qid]);
  const parts = JSON.stringify(input.applicableParts ?? ["screen"]);
  if (existing) {
    await db.query(
      `UPDATE part_qualities SET name=$2, code=$3, description=$4, warranty_days=$5, recommended=$6, enabled=$7, sort_order=$8, applicable_parts_json=$9 WHERE id=$1`,
      [qid, input.name.trim(), input.code.trim().toUpperCase(), input.description ?? "", input.warrantyDays ?? 90, input.recommended ? 1 : 0, input.enabled === false ? 0 : 1, input.sortOrder ?? 100, parts],
    );
  } else {
    await db.query(
      `INSERT INTO part_qualities(id, name, code, description, warranty_days, recommended, enabled, sort_order, applicable_parts_json)
       VALUES ($1,$2,$3,$4,$5,$6,$7,$8,$9)`,
      [qid, input.name.trim(), input.code.trim().toUpperCase(), input.description ?? "", input.warrantyDays ?? 90, input.recommended ? 1 : 0, input.enabled === false ? 0 : 1, input.sortOrder ?? 100, parts],
    );
  }
  return getRepairCatalogue(db);
}

export async function saveLabourOverride(
  db: Db,
  actor: Actor,
  input: { id?: string; serviceId: string; brand: string; model: string; labourCents: number },
) {
  assertCan(actor, "pricing.manage");
  const oid = input.id?.trim() || id();
  const existing = await one(db, `SELECT id FROM labour_overrides WHERE id = $1`, [oid]);
  if (existing) {
    await db.query(`UPDATE labour_overrides SET service_id=$2, brand=$3, model=$4, labour_cents=$5 WHERE id=$1`, [
      oid, input.serviceId, input.brand.trim(), input.model.trim(), input.labourCents,
    ]);
  } else {
    await db.query(`INSERT INTO labour_overrides(id, service_id, brand, model, labour_cents) VALUES ($1,$2,$3,$4,$5)`, [
      oid, input.serviceId, input.brand.trim(), input.model.trim(), input.labourCents,
    ]);
  }
  return getRepairCatalogue(db);
}

export async function resolveLabourCents(
  db: Db,
  serviceId: string,
  brand: string,
  model: string,
): Promise<{ labourCents: number; rule: string; estimatedMinutes: number; serviceName: string }> {
  const service = await one(db, `SELECT * FROM repair_services WHERE id = $1 AND archived = 0`, [serviceId]);
  if (!service) throw new HttpError(404, "Repair service not found.");
  const override = await one(
    db,
    `SELECT * FROM labour_overrides WHERE service_id = $1
       AND lower(brand) = lower($2)
       AND (model = '' OR lower(model) = lower($3) OR lower($3) LIKE '%' || lower(model) || '%')
     ORDER BY length(model) DESC LIMIT 1`,
    [serviceId, brand, model],
  );
  if (override) {
    return {
      labourCents: num(override.labour_cents),
      rule: `Model override · ${str(override.brand)} ${str(override.model)}`.trim(),
      estimatedMinutes: num(service.estimated_minutes),
      serviceName: str(service.name),
    };
  }
  return {
    labourCents: num(service.labour_cents),
    rule: "Default repair service labour",
    estimatedMinutes: num(service.estimated_minutes),
    serviceName: str(service.name),
  };
}

export type QuotePreviewInput = {
  partCostCents?: number;
  partMarkupBps?: number | null;
  partSellCents?: number | null; // if set, skip markup
  labourCents?: number;
  discountCents?: number;
  depositCents?: number;
  diagnosticCreditCents?: number;
  applyGst?: boolean;
};

export function computeQuotePreview(input: QuotePreviewInput, pricing: typeof DEFAULT_PRICING & { defaultMarkupBps?: number }) {
  const markupBps = input.partMarkupBps ?? pricing.defaultMarkupBps ?? pricing.shopMarkupBps ?? 1000;
  const partCost = Math.max(0, input.partCostCents ?? 0);
  const partSell =
    input.partSellCents != null
      ? Math.max(0, input.partSellCents)
      : partCost > 0
        ? applyMarkup(partCost, markupBps)
        : 0;
  const labour = Math.max(0, input.labourCents ?? 0);
  const discount = Math.max(0, input.discountCents ?? 0);
  const deposit = Math.max(0, input.depositCents ?? 0);
  const diagnostic = Math.max(0, input.diagnosticCreditCents ?? 0);
  const subtotal = Math.max(0, partSell + labour - discount);
  const gstRegistered = pricing.gstRegistered;
  const applyGst = input.applyGst ?? gstRegistered;
  // Prices are treated as GST-inclusive when registered (AU retail default).
  const gstCents = gstRegistered && applyGst ? gstIncludedCents(subtotal, pricing.gstRateBps) : 0;
  const total = subtotal;
  const balance = Math.max(0, total - deposit - diagnostic);
  const grossProfit = partSell + labour - partCost - discount;
  return {
    partCostCents: partCost,
    partMarkupBps: markupBps,
    partSellCents: partSell,
    labourCents: labour,
    discountCents: discount,
    depositCents: deposit,
    diagnosticCreditCents: diagnostic,
    subtotalCents: subtotal,
    gstCents,
    totalCents: total,
    balanceCents: balance,
    grossProfitCents: grossProfit,
    gstRegistered,
    pricesIncludeGst: gstRegistered,
  };
}

export async function quotePreview(db: Db, input: QuotePreviewInput) {
  const pricing = await setting(db, "pricing", DEFAULT_PRICING) as typeof DEFAULT_PRICING & { defaultMarkupBps?: number };
  return computeQuotePreview(input, pricing);
}

/** Quick quote: estimate from catalogue + inventory without creating a customer/job. */
export async function calculateQuickQuote(
  db: Db,
  input: {
    deviceCategory: string;
    brand: string;
    model: string;
    serviceId: string;
    qualityId?: string;
    partId?: string;
    markupBps?: number | null;
  },
) {
  await ensureQuoteSystemDefaults(db);
  const labour = await resolveLabourCents(db, input.serviceId, input.brand, input.model);
  let quality: PartQuality | null = null;
  if (input.qualityId) {
    const qRow = await one(db, `SELECT * FROM part_qualities WHERE id = $1`, [input.qualityId]);
    if (!qRow) throw new HttpError(404, "Part quality not found.");
    quality = mapQuality(qRow);
  }

  let part: PartRow | null = null;
  let stockAvailable = 0;
  if (input.partId) {
    part = (await one(db, `SELECT * FROM parts WHERE id = $1 AND active = 1`, [input.partId])) as PartRow | null;
  } else {
    // Best-effort match by model + quality name/code
    const q = `%${input.model.split(/\s+/).slice(0, 2).join("%")}%`;
    const gradeHint = quality ? `%${quality.name}%` : "%";
    part = (await one(
      db,
      `SELECT * FROM parts WHERE active = 1 AND (models ILIKE $1 OR name ILIKE $1)
         AND ($2 = '%%' OR grade ILIKE $2 OR name ILIKE $2)
       ORDER BY on_hand DESC LIMIT 1`,
      [q, quality ? `%${quality.code}%` : gradeHint],
    )) as PartRow | null;
    if (!part && quality) {
      part = (await one(
        db,
        `SELECT * FROM parts WHERE active = 1 AND (models ILIKE $1 OR name ILIKE $1)
           AND (grade ILIKE $2 OR name ILIKE $2)
         ORDER BY on_hand DESC LIMIT 1`,
        [q, `%${quality.name}%`],
      )) as PartRow | null;
    }
  }
  if (part) stockAvailable = Math.max(0, num(part.on_hand) - num(part.reserved));

  const pricing = await setting(db, "pricing", DEFAULT_PRICING) as typeof DEFAULT_PRICING & { defaultMarkupBps?: number };
  let partCost = 0;
  let partSell: number | null = null;
  let priceSource = "none";
  if (part) {
    const priced = await pricePart(db, part);
    partCost = num(part.cost_cents);
    partSell = priced.sellCents;
    priceSource = priced.source;
  }

  const preview = computeQuotePreview(
    {
      partCostCents: partCost,
      partMarkupBps: input.markupBps ?? null,
      partSellCents: partSell != null && input.markupBps == null ? partSell : null,
      labourCents: labour.labourCents,
    },
    pricing,
  );

  // If markup override requested and we have cost, recompute sell from cost
  const final =
    input.markupBps != null && partCost > 0
      ? computeQuotePreview(
          { partCostCents: partCost, partMarkupBps: input.markupBps, labourCents: labour.labourCents },
          pricing,
        )
      : preview;

  const qualities = (await many(db, `SELECT * FROM part_qualities WHERE enabled = 1 AND archived = 0 ORDER BY sort_order`))
    .map(mapQuality)
    .filter((q) => q.applicableParts.length === 0 || q.applicableParts.some((p) => labour.serviceName.toLowerCase().includes(p) || p === "screen"));

  // Build alternative quality options with estimated totals
  const alternatives = [];
  for (const q of qualities.slice(0, 6)) {
    const altPart = (await one(
      db,
      `SELECT * FROM parts WHERE active = 1 AND (models ILIKE $1 OR name ILIKE $1)
         AND (grade ILIKE $2 OR name ILIKE $2 OR name ILIKE $3)
       ORDER BY on_hand DESC LIMIT 1`,
      [`%${input.model.split(/\s+/).slice(0, 2).join("%")}%`, `%${q.name}%`, `%${q.code}%`],
    )) as PartRow | null;
    let altCost = 0;
    let altSell: number | null = null;
    if (altPart) {
      const priced = await pricePart(db, altPart);
      altCost = num(altPart.cost_cents);
      altSell = priced.sellCents;
    }
    const altPreview = computeQuotePreview(
      { partCostCents: altCost, partSellCents: altSell, labourCents: labour.labourCents },
      pricing,
    );
    alternatives.push({
      qualityId: q.id,
      qualityName: q.name,
      description: q.description,
      recommended: q.recommended,
      partId: altPart ? str(altPart.id) : null,
      partName: altPart ? str(altPart.name) : null,
      stockAvailable: altPart ? Math.max(0, num(altPart.on_hand) - num(altPart.reserved)) : 0,
      totalCents: altPreview.totalCents,
      partSellCents: altPreview.partSellCents,
      labourCents: altPreview.labourCents,
    });
  }

  return {
    brand: input.brand,
    model: input.model,
    serviceId: input.serviceId,
    serviceName: labour.serviceName,
    labourRule: labour.rule,
    estimatedMinutes: labour.estimatedMinutes,
    quality,
    part: part
      ? { id: str(part.id), sku: str(part.sku), name: str(part.name), grade: str(part.grade), bin: str(part.bin) }
      : null,
    stockAvailable,
    priceSource,
    pricing: final,
    alternatives,
  };
}

export async function quoteDeckStats(db: Db) {
  const rows = await many(
    db,
    `SELECT q.status,
            COUNT(*)::int AS n,
            COALESCE(SUM(COALESCE(q.total_cents, 0)),0)::int AS value_cents
     FROM quotes q
     JOIN jobs j ON j.id = q.job_id
     WHERE q.status IN ('draft','issued','approved','declined')
       AND q.version = (SELECT MAX(v.version) FROM quotes v WHERE v.job_id = q.job_id)
     GROUP BY q.status`,
  );
  const by: Record<string, { count: number; valueCents: number }> = {};
  for (const row of rows) {
    by[str(row.status)] = { count: num(row.n), valueCents: num(row.value_cents) };
  }
  const expired = await one<{ n: number; value_cents: number }>(
    db,
    `SELECT COUNT(*)::int AS n, COALESCE(SUM(COALESCE(q.total_cents,0)),0)::int AS value_cents
     FROM quotes q
     WHERE q.status = 'issued' AND q.expires_on IS NOT NULL AND q.expires_on < $1
       AND q.version = (SELECT MAX(v.version) FROM quotes v WHERE v.job_id = q.job_id)`,
    [nowIso().slice(0, 10)],
  );
  const issued = by.issued?.count ?? 0;
  const approved = by.approved?.count ?? 0;
  const decided = approved + (by.declined?.count ?? 0);
  const acceptanceRate = decided > 0 ? Math.round((approved / decided) * 1000) / 10 : 0;
  return {
    draft: by.draft ?? { count: 0, valueCents: 0 },
    awaitingApproval: by.issued ?? { count: 0, valueCents: 0 },
    accepted: by.approved ?? { count: 0, valueCents: 0 },
    declined: by.declined ?? { count: 0, valueCents: 0 },
    expired: { count: num(expired?.n), valueCents: num(expired?.value_cents) },
    outstandingValueCents: (by.draft?.valueCents ?? 0) + (by.issued?.valueCents ?? 0),
    acceptanceRate,
  };
}
