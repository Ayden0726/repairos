import { applyMarkup, assertNonNegativeCents } from "./money.js";

export type PriceSource = "manual" | "part" | "category" | "shop";

export type PriceInput = {
  costCents: number;
  manualSellCents: number | null;
  partMarkupBps: number | null;
  categoryMarkupBps: number | null;
  shopMarkupBps: number;
};

export type GstTreatment = "inclusive" | "free" | "out_of_scope";

/** manual selling price, then part markup, then category markup, then shop default. */
export function resolveSellPrice(input: PriceInput): { sellCents: number; source: PriceSource; markupBps: number | null } {
  if (input.manualSellCents != null) {
    return {
      sellCents: assertNonNegativeCents(input.manualSellCents, "manual selling price"),
      source: "manual",
      markupBps: null,
    };
  }
  const markupBps = input.partMarkupBps ?? input.categoryMarkupBps ?? input.shopMarkupBps;
  const source: PriceSource =
    input.partMarkupBps != null ? "part" : input.categoryMarkupBps != null ? "category" : "shop";
  return {
    sellCents: applyMarkup(input.costCents, markupBps),
    source,
    markupBps,
  };
}

export const DEFAULT_SHOP_MARKUP_BPS = 1000;
export const DEFAULT_LABOUR_CENTS = 5000;
export const DEFAULT_DIAGNOSTIC_CENTS = 3000;
export const DEFAULT_GST_RATE_BPS = 1000;
