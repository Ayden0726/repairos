/**
 * Workshop OS 3.0 — owner break-even / business planning calculator.
 * Estimates only — clearly labelled; uses configured assumptions plus optional live revenue.
 */
import type { Db } from "./db.js";
import { HttpError, audit, can, permits, many, num, putSetting, setting, str, type Actor } from "./util.js";

export type BreakEvenAssumptions = {
  monthlyFixedCostsCents: number;
  desiredPersonalIncomeCents: number;
  averageRepairSellCents: number;
  averagePartsCostCents: number;
  averageVariableCostCents: number;
  desiredContributionPerRepairCents: number;
  monthlyRevenueTargetCents: number;
  monthlyRepairVolumeTarget: number;
  scenario: "home_workshop" | "retail_store";
};

export const DEFAULT_BREAK_EVEN: BreakEvenAssumptions = {
  monthlyFixedCostsCents: 0,
  desiredPersonalIncomeCents: 0,
  averageRepairSellCents: 19700,
  averagePartsCostCents: 12000,
  averageVariableCostCents: 0,
  desiredContributionPerRepairCents: 6500,
  monthlyRevenueTargetCents: 0,
  monthlyRepairVolumeTarget: 0,
  scenario: "home_workshop",
};

export async function getBreakEvenAssumptions(db: Db): Promise<BreakEvenAssumptions> {
  return setting(db, "break_even", DEFAULT_BREAK_EVEN);
}

export async function saveBreakEvenAssumptions(
  db: Db,
  actor: Actor,
  patch: Partial<BreakEvenAssumptions>,
) {
  if (actor.role !== "owner" && actor.role !== "admin") {
    throw new HttpError(403, "Only the owner can edit break-even assumptions.");
  }
  const current = await getBreakEvenAssumptions(db);
  const next: BreakEvenAssumptions = { ...current, ...patch };
  await putSetting(db, "break_even", next);
  await audit(db, actor.id, "settings.break_even", "settings", "break_even", { scenario: next.scenario });
  return next;
}

export function computeBreakEven(a: BreakEvenAssumptions) {
  const monthlyNeed = Math.max(0, a.monthlyFixedCostsCents) + Math.max(0, a.desiredPersonalIncomeCents);
  const contribution =
    a.desiredContributionPerRepairCents > 0
      ? a.desiredContributionPerRepairCents
      : Math.max(0, a.averageRepairSellCents - a.averagePartsCostCents - a.averageVariableCostCents);
  const repairsNeeded = contribution > 0 ? Math.ceil(monthlyNeed / contribution) : null;
  const weeklyRevenue = Math.ceil(monthlyNeed / 4.345);
  return {
    estimateLabel: "Estimate based on configured assumptions — not guaranteed results.",
    monthlyFixedPlusIncomeCents: monthlyNeed,
    contributionPerRepairCents: contribution,
    monthlyBreakEvenRevenueCents: monthlyNeed,
    weeklyBreakEvenRevenueCents: weeklyRevenue,
    repairsNeededPerMonth: repairsNeeded,
    monthlyRevenueTargetCents: a.monthlyRevenueTargetCents,
    monthlyRepairVolumeTarget: a.monthlyRepairVolumeTarget,
    scenario: a.scenario,
  };
}

export async function breakEvenDashboard(db: Db, actor: Actor) {
  if (actor.role !== "owner" && actor.role !== "admin" && !permits(actor, "reports.view")) {
    throw new HttpError(403, "You do not have permission to view planning data.");
  }
  if (actor.role !== "owner" && actor.role !== "admin") {
    throw new HttpError(403, "Break-even planning is owner-only.");
  }
  const assumptions = await getBreakEvenAssumptions(db);
  const calc = computeBreakEven(assumptions);

  // Optional live revenue this calendar month (confirmed payments) for progress context.
  const monthStart = new Date();
  monthStart.setUTCDate(1);
  monthStart.setUTCHours(0, 0, 0, 0);
  const rows = await many(
    db,
    `SELECT amount_cents FROM payments WHERE status = 'confirmed' AND created_at >= $1`,
    [monthStart.toISOString()],
  );
  const monthRevenueCents = rows.reduce((sum, row) => sum + num(row.amount_cents), 0);
  const progressToBreakEven =
    calc.monthlyBreakEvenRevenueCents > 0
      ? Math.min(1, monthRevenueCents / calc.monthlyBreakEvenRevenueCents)
      : null;

  return {
    assumptions,
    calculation: calc,
    live: {
      monthRevenueCents,
      progressToBreakEven,
      note: "Live revenue is confirmed payments this UTC month — cash timing and GST treatment may differ.",
    },
  };
}
