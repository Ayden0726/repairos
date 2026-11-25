/** Australian dollars are integer cents. Never use floating point for money. */

export function assertCents(value: number, label = "amount"): number {
  if (!Number.isInteger(value)) {
    throw new Error(`${label} must be integer cents`);
  }
  return value;
}

export function assertNonNegativeCents(value: number, label = "amount"): number {
  assertCents(value, label);
  if (value < 0) throw new Error(`${label} cannot be negative`);
  return value;
}

/** Half-up rounding for positive money. */
export function divRoundHalfUp(numerator: number, denominator: number): number {
  if (denominator <= 0) throw new Error("invalid divisor");
  const negative = numerator < 0;
  const abs = Math.abs(numerator);
  const result = Math.floor((abs + Math.floor(denominator / 2)) / denominator);
  return negative ? -result : result;
}

/** Selling price from supplier cost and a markup in basis points (10% = 1000). */
export function applyMarkup(costCents: number, markupBps: number): number {
  assertNonNegativeCents(costCents, "cost");
  if (!Number.isInteger(markupBps) || markupBps < -10000) {
    throw new Error("markup must be integer basis points");
  }
  return divRoundHalfUp(costCents * (10000 + markupBps), 10000);
}

/**
 * GST included in a GST-inclusive amount.
 * 10% of A$138.00 is A$12.55 (13800 * 1000 / 11000, half up).
 */
export function gstIncludedCents(totalInclCents: number, rateBps: number): number {
  assertCents(totalInclCents, "total");
  if (!Number.isInteger(rateBps) || rateBps < 0) throw new Error("invalid GST rate");
  if (rateBps === 0 || totalInclCents === 0) return 0;
  return divRoundHalfUp(totalInclCents * rateBps, 10000 + rateBps);
}

export function formatAud(cents: number): string {
  assertCents(cents, "amount");
  const negative = cents < 0;
  const abs = Math.abs(cents);
  const dollars = Math.floor(abs / 100);
  const rem = abs % 100;
  const body = `A$${dollars.toLocaleString("en-AU")}.${String(rem).padStart(2, "0")}`;
  return negative ? `-${body}` : body;
}
