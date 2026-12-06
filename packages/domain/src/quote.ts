import { assertNonNegativeCents, gstIncludedCents } from "./money.js";
import type { GstTreatment } from "./pricing.js";

export type LineKind = "part" | "consumable" | "labour" | "discount";

export type QuoteLine = {
  id: string;
  kind: LineKind;
  repairTaskId: string | null;
  partId: string | null;
  sku: string | null;
  description: string;
  qty: number;
  unitCents: number;
  /** Supplier cost snapshot. Never shown on customer documents. */
  costCents: number | null;
  gstTreatment: GstTreatment;
};

export type RepairTaskChoice = {
  id: string;
  description: string;
  labourCents: number;
  estimatedMinutes: number;
};

const KIND_RANK: Record<LineKind, number> = {
  part: 0,
  consumable: 1,
  labour: 2,
  discount: 3,
};

/** Parts and consumables, then labour grouped together, then discounts, then totals. */
export function orderQuoteLines(lines: QuoteLine[]): QuoteLine[] {
  return lines
    .map((line, index) => ({ line, index }))
    .sort((a, b) => {
      const rank = KIND_RANK[a.line.kind] - KIND_RANK[b.line.kind];
      if (rank !== 0) return rank;
      return a.index - b.index;
    })
    .map((entry) => entry.line);
}

export class LabourRequiredError extends Error {
  constructor() {
    super("Choose the repair service or enter an authorised labour charge before this quote can be issued.");
    this.name = "LabourRequiredError";
  }
}

export function addPartToRepairQuote(
  lines: QuoteLine[],
  part: QuoteLine,
  task: RepairTaskChoice | null,
): QuoteLine[] {
  if (part.kind !== "part" && part.kind !== "consumable") {
    throw new Error("only parts and consumables are scanned onto a quote");
  }
  if (!task) throw new LabourRequiredError();
  const next = [...lines, part];
  const hasLabour = next.some((line) => line.kind === "labour" && line.repairTaskId === task.id);
  if (!hasLabour) {
    next.push({
      id: `labour-${task.id}`,
      kind: "labour",
      repairTaskId: task.id,
      partId: null,
      sku: null,
      description: task.description,
      qty: 1,
      unitCents: assertNonNegativeCents(task.labourCents, "labour"),
      costCents: null,
      gstTreatment: part.gstTreatment === "free" ? "inclusive" : part.gstTreatment,
    });
  }
  return orderQuoteLines(next);
}

/** Standalone POS adds labour only when a repair service is explicitly selected. */
export function addPartToPos(
  lines: QuoteLine[],
  part: QuoteLine,
  service: RepairTaskChoice | null,
): QuoteLine[] {
  const next = [...lines, { ...part, repairTaskId: service?.id ?? null }];
  if (service && !next.some((line) => line.kind === "labour" && line.repairTaskId === service.id)) {
    next.push({
      id: `labour-${service.id}`,
      kind: "labour",
      repairTaskId: service.id,
      partId: null,
      sku: null,
      description: service.description,
      qty: 1,
      unitCents: assertNonNegativeCents(service.labourCents, "labour"),
      costCents: null,
      gstTreatment: "inclusive",
    });
  }
  return orderQuoteLines(next);
}

export type QuoteTotals = {
  partsCents: number;
  labourCents: number;
  discountCents: number;
  totalCents: number;
  gstCents: number;
  lines: QuoteLine[];
};

export function quoteTotals(lines: QuoteLine[], gstRegistered: boolean, gstRateBps: number): QuoteTotals {
  const ordered = orderQuoteLines(lines);
  let partsCents = 0;
  let labourCents = 0;
  let discountCents = 0;
  let gstCents = 0;
  for (const line of ordered) {
    const amount = line.unitCents * line.qty;
    if (line.kind === "labour") labourCents += amount;
    else if (line.kind === "discount") discountCents += amount;
    else partsCents += amount;
    if (gstRegistered && line.gstTreatment === "inclusive") {
      gstCents += gstIncludedCents(amount, gstRateBps);
    }
  }
  const totalCents = partsCents + labourCents + discountCents;
  if (totalCents < 0) throw new Error("discount cannot exceed the quote");
  return { partsCents, labourCents, discountCents, totalCents, gstCents, lines: ordered };
}

export type DiagnosticPolicy = "apply_to_repair" | "keep_separate";

export type JobMoney = {
  diagnosticNetPaidCents: number;
  creditCents: number;
  overpaidCents: number;
  repairDueCents: number;
  diagnosticDueCents: number;
  /** Amount the backend may send to Square for the repair invoice. */
  squareRepairCents: number;
  /** Amount the backend may send to Square when the repair is declined. */
  squareDiagnosticCents: number;
  revenueCents: number;
};

/**
 * Diagnostic payments credit the approved repair up to the balance.
 * A declined repair keeps the diagnostic charge on its own.
 * Revenue is the repair total when approved, otherwise the diagnostic charge.
 * Payments are not added to revenue again.
 */
export function computeJobMoney(input: {
  repairApproved: boolean;
  repairDeclined: boolean;
  repairTotalCents: number;
  diagnosticChargeCents: number;
  diagnosticPaidCents: number;
  diagnosticRefundedCents: number;
  repairPaidCents: number;
  policy: DiagnosticPolicy;
}): JobMoney {
  const repairTotal = assertNonNegativeCents(input.repairTotalCents, "repair total");
  const diagnosticCharge = assertNonNegativeCents(input.diagnosticChargeCents, "diagnostic charge");
  const paid = assertNonNegativeCents(input.diagnosticPaidCents, "diagnostic paid");
  const refunded = assertNonNegativeCents(input.diagnosticRefundedCents, "diagnostic refunded");
  const repairPaid = assertNonNegativeCents(input.repairPaidCents, "repair paid");
  if (refunded > paid) throw new Error("refund exceeds diagnostic payment");
  const net = paid - refunded;

  if (input.repairApproved && input.policy === "apply_to_repair") {
    const credit = Math.min(net, Math.max(repairTotal - repairPaid, 0));
    const repairDue = repairTotal - repairPaid - credit;
    const overpaid = net - credit;
    return {
      diagnosticNetPaidCents: net,
      creditCents: credit,
      overpaidCents: overpaid,
      repairDueCents: repairDue,
      diagnosticDueCents: 0,
      squareRepairCents: repairDue,
      squareDiagnosticCents: 0,
      revenueCents: repairTotal,
    };
  }

  if (input.repairDeclined || !input.repairApproved) {
    const diagnosticDue = Math.max(diagnosticCharge - net, 0);
    return {
      diagnosticNetPaidCents: net,
      creditCents: 0,
      overpaidCents: Math.max(net - diagnosticCharge, 0),
      repairDueCents: input.repairApproved ? Math.max(repairTotal - repairPaid, 0) : 0,
      diagnosticDueCents: diagnosticDue,
      squareRepairCents: input.repairApproved ? Math.max(repairTotal - repairPaid, 0) : 0,
      squareDiagnosticCents: diagnosticDue,
      revenueCents: input.repairApproved ? repairTotal : input.repairDeclined ? diagnosticCharge : 0,
    };
  }

  const repairDue = Math.max(repairTotal - repairPaid, 0);
  const diagnosticDue = Math.max(diagnosticCharge - net, 0);
  return {
    diagnosticNetPaidCents: net,
    creditCents: 0,
    overpaidCents: Math.max(net - diagnosticCharge, 0),
    repairDueCents: repairDue,
    diagnosticDueCents: diagnosticDue,
    squareRepairCents: repairDue,
    squareDiagnosticCents: diagnosticDue,
    revenueCents: repairTotal + diagnosticCharge,
  };
}

export function lineExtension(line: QuoteLine): number {
  return line.unitCents * line.qty;
}

/**
 * Issued and approved quotes lock sell/labour lines. Auto-compose, template apply,
 * and option seed must not rewrite them — only draft (or not-yet-created) quotes may mutate.
 */
export function canMutateQuotePricing(status: string | null | undefined): boolean {
  const s = (status ?? "").trim().toLowerCase();
  return s === "" || s === "none" || s === "draft";
}
