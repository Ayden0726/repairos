/**
 * Filter wholesale / margin fields from inventory and parts API payloads.
 */
import type { Permission, Role } from "@workshop/domain";
import { permits } from "./util.js";

/** Keys that reveal supplier cost, markup strategy, or contribution margin. */
export const INVENTORY_COST_KEYS = [
  "costCents",
  "cost_cents",
  "wholesale",
  "wholesaleCents",
  "markup",
  "markupBps",
  "partMarkupBps",
  "categoryMarkupBps",
  "tiedUpCents",
  "contribution",
  "contributionCents",
  "partCostCents",
] as const;

export type InventoryCostKey = (typeof INVENTORY_COST_KEYS)[number];

type CostViewer = { role: Role; permissions?: readonly Permission[] };

/** True when the actor may see wholesale cost / markup / margin fields. */
export function canViewInventoryCosts(user: CostViewer): boolean {
  return (
    permits(user, "inventory.costs") ||
    permits(user, "reports.view") ||
    permits(user, "pricing.manage")
  );
}

/**
 * Strip cost and margin fields unless the user is allowed to see them.
 * Prefer this helper on every inventory/parts list or detail payload returned to clients.
 */
export function redactInventoryCosts<T extends Record<string, unknown>>(user: CostViewer, row: T): T {
  if (canViewInventoryCosts(user)) return row;
  const out: Record<string, unknown> = { ...row };
  for (const key of INVENTORY_COST_KEYS) {
    if (key in out) delete out[key];
  }
  return out as T;
}
