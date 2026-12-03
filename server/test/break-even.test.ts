import { describe, expect, it } from "vitest";
import { computeBreakEven, DEFAULT_BREAK_EVEN } from "../src/break-even.js";

describe("break-even calculator", () => {
  it("computes monthly and weekly break-even from fixed costs and contribution", () => {
    const calc = computeBreakEven({
      ...DEFAULT_BREAK_EVEN,
      monthlyFixedCostsCents: 400_000,
      desiredPersonalIncomeCents: 600_000,
      desiredContributionPerRepairCents: 10_000,
    });
    expect(calc.monthlyBreakEvenRevenueCents).toBe(1_000_000);
    expect(calc.repairsNeededPerMonth).toBe(100);
    expect(calc.weeklyBreakEvenRevenueCents).toBe(Math.ceil(1_000_000 / 4.345));
    expect(calc.estimateLabel).toMatch(/Estimate/i);
  });
});
