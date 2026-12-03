/**
 * Restricted public / website integration endpoints.
 * Never expose wholesale costs, internal notes, or unrelated customers.
 */
import { createHmac, timingSafeEqual } from "node:crypto";
import type { Db } from "./db.js";
import { HttpError, id, many, nowIso, num, one, setting, str } from "./util.js";

type WebsiteStored = {
  enabled?: boolean;
  publishEstimates?: boolean;
  publishBuybackEstimates?: boolean;
  publishBookings?: boolean;
  publishContact?: boolean;
  publishRefurbListings?: boolean;
  tokenHash?: string;
  webhookSecret?: string;
};

async function loadWebsite(db: Db): Promise<WebsiteStored> {
  return setting<WebsiteStored>(db, "website_integration", {});
}

export async function assertWebsiteToken(db: Db, authorizationHeader: string | undefined) {
  const stored = await loadWebsite(db);
  if (!stored.enabled) throw new HttpError(503, "Website integration is disabled.");
  if (!stored.tokenHash) throw new HttpError(503, "Website integration token is not configured.");
  const header = authorizationHeader ?? "";
  const token = header.startsWith("Bearer ") ? header.slice(7).trim() : header.trim();
  if (!token) throw new HttpError(401, "Missing integration token.");
  const a = Buffer.from(token);
  const b = Buffer.from(stored.tokenHash);
  if (a.length !== b.length || !timingSafeEqual(a, b)) throw new HttpError(401, "Invalid integration token.");
  return stored;
}

/** Preliminary repair estimate from catalogue labour + markup settings — not a formal quote. */
export async function publicRepairEstimate(
  db: Db,
  input: { brand: string; model: string; service: string; quality?: string },
) {
  const pricing = await setting(db, "pricing", {
    partsMarkupBps: 1000,
    labourCents: 6500,
    diagnosticFeeCents: 0,
  } as Record<string, number>);
  const labour = num((pricing as any).labourCents ?? 6500);
  // Prefer a matching soft quote template part sell when possible.
  const q = `%${input.model.trim()}%`;
  const part = await one(
    db,
    `SELECT manual_sell_cents, cost_cents, part_markup_bps, name FROM parts WHERE active = 1 AND (models ILIKE $1 OR name ILIKE $1) ORDER BY name LIMIT 1`,
    [q],
  );
  let partsSell = 0;
  let partName: string | null = null;
  if (part) {
    if (part.manual_sell_cents != null) {
      partsSell = num(part.manual_sell_cents);
    } else {
      const markupBps = part.part_markup_bps != null ? num(part.part_markup_bps) : num((pricing as any).partsMarkupBps ?? 1000);
      partsSell = Math.round(num(part.cost_cents) * (1 + markupBps / 10000));
    }
    partName = str(part.name);
  }
  const total = labour + partsSell;
  return {
    kind: "preliminary_estimate",
    brand: input.brand.trim(),
    model: input.model.trim(),
    service: input.service.trim(),
    quality: input.quality?.trim() || null,
    labourCents: labour,
    partsCents: partsSell,
    totalCents: total,
    currency: "AUD",
    suggestedPart: partName,
    estimatedDurationMinutes: 60,
    disclaimer: "Preliminary website estimate only — not a formal Workshop OS quote. Staff confirmation required.",
  };
}

export async function publicContactEnquiry(
  db: Db,
  input: { name: string; phone?: string; email?: string; message: string },
) {
  const enquiryId = id();
  const at = nowIso();
  await db.exec(`
    CREATE TABLE IF NOT EXISTS website_enquiries (
      id TEXT PRIMARY KEY,
      name TEXT NOT NULL,
      phone TEXT,
      email TEXT,
      message TEXT NOT NULL,
      created_at TEXT NOT NULL,
      status TEXT NOT NULL DEFAULT 'new'
    );
  `);
  await db.query(
    `INSERT INTO website_enquiries(id, name, phone, email, message, created_at, status) VALUES ($1,$2,$3,$4,$5,$6,'new')`,
    [enquiryId, input.name.trim(), input.phone?.trim() ?? null, input.email?.trim() ?? null, input.message.trim(), at],
  );
  try {
    const { pushNotification } = await import("./shop-features.js");
    await pushNotification(db, {
      kind: "website_contact",
      title: "Website enquiry",
      body: `${input.name.trim()}: ${input.message.trim().slice(0, 120)}`,
      href: `enquiry:${enquiryId}`,
      dedupeKey: `enquiry:${enquiryId}`,
    });
  } catch {
    /* notifications optional */
  }
  return { ok: true, id: enquiryId };
}

export async function publicRefurbListings(db: Db) {
  const rows = await many(
    db,
    `SELECT id, brand, model, storage, colour, cosmetic_grade, battery_health_pct, list_cents, status
     FROM refurbished_units
     WHERE status IN ('ready_for_sale','listed','ready')
     ORDER BY created_at DESC
     LIMIT 100`,
  );
  return {
    devices: rows.map((row) => ({
      id: str(row.id),
      brand: str(row.brand ?? ""),
      model: str(row.model ?? ""),
      storage: row.storage == null || row.storage === "" ? null : str(row.storage),
      colour: row.colour == null || row.colour === "" ? null : str(row.colour),
      condition: row.cosmetic_grade == null || row.cosmetic_grade === "" ? null : str(row.cosmetic_grade),
      batteryHealthPct: row.battery_health_pct == null ? null : num(row.battery_health_pct),
      priceCents: row.list_cents == null ? null : num(row.list_cents),
      currency: "AUD",
      status: str(row.status),
    })),
  };
}

export function signWebhookBody(secret: string, body: string) {
  return createHmac("sha256", secret).update(body).digest("hex");
}
