import type { Db, Row } from "./db.js";
import { HttpError, many, num, one, nowIso, str, type Actor } from "./util.js";
import { DEFAULT_PRICING, setting, type PricingSettings } from "./util.js";

export type DiscountLineKind = "fixed" | "percent" | "promo";

export type DiscountStackingRules = {
  allowPercentWithFixed: boolean;
  allowPercentWithPromo: boolean;
  allowFixedWithPromo: boolean;
  /** Caps repeated small discount lines on one quote. */
  maxDiscountLines: number;
};

export const DEFAULT_DISCOUNT_STACKING: DiscountStackingRules = {
  allowPercentWithFixed: false,
  allowPercentWithPromo: true,
  allowFixedWithPromo: false,
  maxDiscountLines: 4,
};

const DISCOUNT_TAG = /^\[discount:(fixed|percent|promo)\]\s*/i;

export function discountLineKind(description: string, explicit?: DiscountLineKind): DiscountLineKind {
  if (explicit) return explicit;
  const match = DISCOUNT_TAG.exec(description);
  if (match) return match[1]!.toLowerCase() as DiscountLineKind;
  if (/\bpromo\b/i.test(description)) return "promo";
  if (/%\s*off|\bpercent\b/i.test(description)) return "percent";
  return "fixed";
}

export function formatDiscountDescription(kind: DiscountLineKind, label: string): string {
  const text = label.trim() || "Discount";
  return `[discount:${kind}] ${text}`;
}

export function visibleDiscountDescription(description: string): string {
  return description.replace(DISCOUNT_TAG, "").trim() || "Discount";
}

export function mergeDiscountStacking(pricing: PricingSettings): DiscountStackingRules {
  return { ...DEFAULT_DISCOUNT_STACKING, ...(pricing.discountStacking ?? {}) };
}

export type EmployeeDiscountLimits = {
  maxDiscountCentsPerLine?: number;
  maxDiscountCentsPerQuote?: number;
  maxDiscountCentsPerDay?: number;
};

export function parseEmployeeDiscountLimits(raw: unknown): EmployeeDiscountLimits {
  if (!raw || typeof raw !== "object") return {};
  const row = raw as Record<string, unknown>;
  const pick = (key: string) => {
    const v = row[key];
    return typeof v === "number" && Number.isFinite(v) && v > 0 ? Math.floor(v) : undefined;
  };
  return {
    maxDiscountCentsPerLine: pick("maxDiscountCentsPerLine"),
    maxDiscountCentsPerQuote: pick("maxDiscountCentsPerQuote"),
    maxDiscountCentsPerDay: pick("maxDiscountCentsPerDay"),
  };
}

function kindsPresent(lines: Row[]): Set<DiscountLineKind> {
  const set = new Set<DiscountLineKind>();
  for (const line of lines) {
    if (str(line.kind) !== "discount") continue;
    set.add(discountLineKind(str(line.description)));
  }
  return set;
}

export function stackingAllowed(rules: DiscountStackingRules, a: DiscountLineKind, b: DiscountLineKind): boolean {
  if (a === b) return true;
  const pair = new Set([a, b]);
  if (pair.has("percent") && pair.has("fixed")) return rules.allowPercentWithFixed;
  if (pair.has("percent") && pair.has("promo")) return rules.allowPercentWithPromo;
  if (pair.has("fixed") && pair.has("promo")) return rules.allowFixedWithPromo;
  return true;
}

export async function assertDiscountAllowed(
  tx: Db,
  actor: Actor,
  quoteId: string,
  amountCents: number,
  kind: DiscountLineKind,
): Promise<void> {
  if (!Number.isInteger(amountCents) || amountCents <= 0) {
    throw new HttpError(400, "Enter the discount in cents.");
  }

  const pricing = await setting(tx, "pricing", DEFAULT_PRICING);
  const rules = mergeDiscountStacking(pricing);
  const existing = await many(
    tx,
    `SELECT * FROM quote_lines WHERE quote_id = $1 AND kind = 'discount'`,
    [quoteId],
  );

  if (existing.length >= rules.maxDiscountLines) {
    throw new HttpError(
      409,
      `This quote already has ${rules.maxDiscountLines} discount line(s). Remove one or ask the owner to raise the limit.`,
    );
  }

  const present = kindsPresent(existing);
  for (const other of present) {
    if (!stackingAllowed(rules, kind, other)) {
      throw new HttpError(
        409,
        `Stacking ${kind} with ${other} discounts is disabled in pricing settings.`,
      );
    }
  }

  const user = await one<{ financial_limits_json: string; role: string }>(
    tx,
    `SELECT financial_limits_json, role FROM users WHERE id = $1`,
    [actor.id],
  );
  const role = user ? str(user.role) : actor.role;
  if (role === "owner" || role === "admin") return;

  let limitsRaw: unknown = {};
  try {
    const raw = user?.financial_limits_json;
    limitsRaw = raw && str(raw).trim() ? JSON.parse(str(raw)) : {};
  } catch {
    limitsRaw = {};
  }
  const limits = parseEmployeeDiscountLimits(limitsRaw);

  if (limits.maxDiscountCentsPerLine != null && amountCents > limits.maxDiscountCentsPerLine) {
    throw new HttpError(
      403,
      `That discount exceeds your per-line limit (${limits.maxDiscountCentsPerLine} cents). Request manager approval.`,
    );
  }

  const existingTotal = existing.reduce((sum, line) => sum + Math.abs(num(line.unit_cents)), 0);
  const nextTotal = existingTotal + amountCents;
  if (limits.maxDiscountCentsPerQuote != null && nextTotal > limits.maxDiscountCentsPerQuote) {
    throw new HttpError(
      403,
      `Total discounts on this quote would exceed your limit (${limits.maxDiscountCentsPerQuote} cents).`,
    );
  }

  if (limits.maxDiscountCentsPerDay != null) {
    const start = `${nowIso().slice(0, 10)}T00:00:00.000Z`;
    const rows = await many<{ detail: string }>(
      tx,
      `SELECT detail FROM audit_log WHERE actor_id = $1 AND action = 'quote.discount' AND at >= $2`,
      [actor.id, start],
    );
    let dayTotal = 0;
    for (const row of rows) {
      try {
        const parsed = JSON.parse(str(row.detail)) as { amountCents?: number };
        dayTotal += Math.abs(num(parsed.amountCents));
      } catch {
        /* skip malformed */
      }
    }
    if (dayTotal + amountCents > limits.maxDiscountCentsPerDay) {
      throw new HttpError(403, "You have reached your discount limit for today.");
    }
  }
}