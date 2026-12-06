import { describe, expect, it } from "vitest";
import {
  DATA_LOSS_NOTICE,
  DRAFT_REPAIR_TERMS,
  DEFAULT_LABOUR_CENTS,
  LabourRequiredError,
  REFURBISHED_GOODS_NOTICE,
  addPartToPos,
  addPartToRepairQuote,
  applyMarkup,
  benchSeconds,
  can,
  assertPermissionOverridesAllowed,
  delegatablePermissions,
  effectivePermissions,
  resolveEffectivePermissions,
  permissionsForRole,
  ROLE_SUMMARY,
  computeJobMoney,
  disposalAllowed,
  fitReserved,
  formatAud,
  gstIncludedCents,
  isJobBarcode,
  jobBarcodePayload,
  orderQuoteLines,
  pauseTimer,
  pushScanKey,
  quoteTotals,
  releaseJobReservations,
  reserveStock,
  resolveSellPrice,
  reviewTaskDue,
  sixMonthReviewDate,
  startTimer,
  TimerOverlapError,
  voluntarySurrenderAllowed,
  allocateReceipt,
  canMutateQuotePricing,
  type QuoteLine,
} from "./index.js";

const part = (id: string, unit = 8800): QuoteLine => ({
  id,
  kind: "part",
  repairTaskId: "screen",
  partId: id,
  sku: id,
  description: id,
  qty: 1,
  unitCents: unit,
  costCents: 8000,
  gstTreatment: "inclusive",
});

describe("pricing and the iPhone 13 example", () => {
  it("marks up A$80 by 10% to A$88 and places A$50 labour last", () => {
    expect(applyMarkup(8000, 1000)).toBe(8800);
    expect(formatAud(8800)).toBe("A$88.00");
    const task = { id: "screen", description: "Screen replacement labour", labourCents: DEFAULT_LABOUR_CENTS, estimatedMinutes: 45 };
    const once = addPartToRepairQuote([], part("screen-panel"), task);
    const twice = addPartToRepairQuote(once, { ...part("seal"), description: "Seal", unitCents: 0, costCents: 0 }, task);
    const adhesive = addPartToRepairQuote(twice, { ...part("adhesive"), description: "Adhesive", unitCents: 0, costCents: 0 }, task);
    expect(adhesive.filter((line) => line.kind === "labour")).toHaveLength(1);
    expect(adhesive.at(-1)?.kind).toBe("labour");
    const totals = quoteTotals(adhesive, true, 1000);
    expect(totals.partsCents).toBe(8800);
    expect(totals.labourCents).toBe(5000);
    expect(totals.totalCents).toBe(13800);
    expect(totals.gstCents).toBe(1255);
    const money = computeJobMoney({
      repairApproved: true,
      repairDeclined: false,
      repairTotalCents: totals.totalCents,
      diagnosticChargeCents: 3000,
      diagnosticPaidCents: 3000,
      diagnosticRefundedCents: 0,
      repairPaidCents: 0,
      policy: "apply_to_repair",
    });
    expect(money.creditCents).toBe(3000);
    expect(money.squareRepairCents).toBe(10800);
    expect(money.revenueCents).toBe(13800);
  });

  it("uses manual, part, category, then shop markup", () => {
    expect(resolveSellPrice({ costCents: 8000, manualSellCents: 9900, partMarkupBps: 2000, categoryMarkupBps: 3000, shopMarkupBps: 1000 }).source).toBe("manual");
    expect(resolveSellPrice({ costCents: 8000, manualSellCents: null, partMarkupBps: 2000, categoryMarkupBps: 3000, shopMarkupBps: 1000 }).sellCents).toBe(9600);
    expect(resolveSellPrice({ costCents: 8000, manualSellCents: null, partMarkupBps: null, categoryMarkupBps: 5000, shopMarkupBps: 1000 }).sellCents).toBe(12000);
    expect(resolveSellPrice({ costCents: 8000, manualSellCents: null, partMarkupBps: null, categoryMarkupBps: null, shopMarkupBps: 1000 }).sellCents).toBe(8800);
  });

  it("locks quote pricing once issued or approved", () => {
    expect(canMutateQuotePricing(null)).toBe(true);
    expect(canMutateQuotePricing("none")).toBe(true);
    expect(canMutateQuotePricing("draft")).toBe(true);
    expect(canMutateQuotePricing("issued")).toBe(false);
    expect(canMutateQuotePricing("approved")).toBe(false);
    expect(canMutateQuotePricing("declined")).toBe(false);
    expect(canMutateQuotePricing("superseded")).toBe(false);
  });

  it("adds no labour on a standalone sale unless a service is chosen", () => {
    const sold = addPartToPos([], { ...part("cable"), repairTaskId: null, unitCents: 2000 }, null);
    expect(sold.some((line) => line.kind === "labour")).toBe(false);
  });

  it("asks for labour when no preset matches", () => {
    expect(() => addPartToRepairQuote([], part("unknown"), null)).toThrow(LabourRequiredError);
  });

  it("keeps labour after parts when tasks are mixed", () => {
    const lines = orderQuoteLines([
      { ...part("a"), kind: "labour", repairTaskId: "a", partId: null, description: "Labour A", unitCents: 5000, costCents: null },
      part("b"),
      { ...part("c"), kind: "discount", unitCents: -100, costCents: null, description: "Discount" },
    ]);
    expect(lines.map((line) => line.kind)).toEqual(["part", "labour", "discount"]);
  });

  it("removes diagnostic credit after a refund and does not double count revenue", () => {
    const refunded = computeJobMoney({
      repairApproved: true,
      repairDeclined: false,
      repairTotalCents: 13800,
      diagnosticChargeCents: 3000,
      diagnosticPaidCents: 3000,
      diagnosticRefundedCents: 3000,
      repairPaidCents: 0,
      policy: "apply_to_repair",
    });
    expect(refunded.creditCents).toBe(0);
    expect(refunded.squareRepairCents).toBe(13800);
    expect(refunded.revenueCents).toBe(13800);
    const declined = computeJobMoney({
      repairApproved: false,
      repairDeclined: true,
      repairTotalCents: 13800,
      diagnosticChargeCents: 3000,
      diagnosticPaidCents: 0,
      diagnosticRefundedCents: 0,
      repairPaidCents: 0,
      policy: "apply_to_repair",
    });
    expect(declined.squareDiagnosticCents).toBe(3000);
    expect(declined.squareRepairCents).toBe(0);
    expect(declined.revenueCents).toBe(3000);
  });

  it("caps credit at the repair balance", () => {
    const money = computeJobMoney({
      repairApproved: true,
      repairDeclined: false,
      repairTotalCents: 2000,
      diagnosticChargeCents: 3000,
      diagnosticPaidCents: 3000,
      diagnosticRefundedCents: 0,
      repairPaidCents: 0,
      policy: "apply_to_repair",
    });
    expect(money.creditCents).toBe(2000);
    expect(money.overpaidCents).toBe(1000);
    expect(money.squareRepairCents).toBe(0);
  });
});

describe("stock", () => {
  it("stops a second job taking the last part and treats retries as the same reservation", () => {
    const first = reserveStock(
      { onHand: 1, reserved: 0, reservations: [] },
      { id: "r1", jobId: "job-a", partId: "p", qty: 1, idempotencyKey: "a" },
    );
    expect(first.ok && first.reservedNow).toBe(1);
    const retry = reserveStock(first.ok ? first.stock : { onHand: 0, reserved: 0, reservations: [] }, {
      id: "r1b",
      jobId: "job-a",
      partId: "p",
      qty: 1,
      idempotencyKey: "a",
    });
    expect(retry.ok && retry.replay).toBe(true);
    const second = reserveStock(first.ok ? first.stock : { onHand: 0, reserved: 0, reservations: [] }, {
      id: "r2",
      jobId: "job-b",
      partId: "p",
      qty: 1,
      idempotencyKey: "b",
    });
    expect(second.ok && second.shortfall).toBe(1);
    expect(second.ok && second.reservedNow).toBe(0);
  });

  it("allocates a partial receipt to the approved job and free stock when cancelled", () => {
    expect(allocateReceipt({ qty: 2, jobStatus: "approved", stillNeeded: 1 })).toMatchObject({
      allocatedToJob: 1,
      availableAdded: 1,
    });
    expect(allocateReceipt({ qty: 2, jobStatus: "cancelled", stillNeeded: 1 })).toMatchObject({
      allocatedToJob: 0,
      availableAdded: 2,
    });
  });

  it("fits reserved stock and releases the rest on cancel", () => {
    const reserved = reserveStock(
      { onHand: 2, reserved: 0, reservations: [] },
      { id: "r1", jobId: "job-a", partId: "p", qty: 1, idempotencyKey: "a" },
    );
    if (!reserved.ok) throw new Error("reserve failed");
    const fitted = fitReserved(reserved.stock, { jobId: "job-a", partId: "p", qty: 1 });
    expect(fitted.onHand).toBe(1);
    expect(fitted.reserved).toBe(0);
    const held = reserveStock(fitted, { id: "r2", jobId: "job-b", partId: "p", qty: 1, idempotencyKey: "b" });
    if (!held.ok) throw new Error("reserve failed");
    const released = releaseJobReservations(held.stock, "job-b");
    expect(released.reserved).toBe(0);
    expect(released.onHand).toBe(1);
  });
});

describe("Queensland uncollected devices", () => {
  it("counts six months from the formal notice and only creates a review", () => {
    expect(sixMonthReviewDate("2026-03-01")).toBe("2026-09-01");
    expect(sixMonthReviewDate("2026-08-31")).toBe("2027-02-28");
    expect(reviewTaskDue("2026-08-31", "2026-03-01")).toBe(false);
    expect(reviewTaskDue("2026-09-01", "2026-03-01")).toBe(true);
    expect(reviewTaskDue("2026-09-01", null)).toBe(false);
    expect(disposalAllowed().allowed).toBe(false);
    expect(voluntarySurrenderAllowed().allowed).toBe(false);
  });
});

describe("bench timer, access, barcodes, notices", () => {
  it("blocks overlapping timers and ignores paused time", () => {
    const started = startTimer([], {
      id: "t1",
      technicianId: "tech",
      jobId: "job",
      startedAt: "2026-03-01T00:00:00.000Z",
      pausedAt: null,
      endedAt: null,
    });
    expect(() =>
      startTimer(started, {
        id: "t2",
        technicianId: "tech",
        jobId: "other",
        startedAt: "2026-03-01T00:10:00.000Z",
        pausedAt: null,
        endedAt: null,
      }),
    ).toThrow(TimerOverlapError);
    const paused = pauseTimer(started, "t1", "2026-03-01T00:10:00.000Z");
    expect(benchSeconds(paused, "job", "2026-03-01T01:00:00.000Z")).toBe(600);
  });

  it("applies employee deny overrides after grants", () => {
    const denied = resolveEffectivePermissions({
      baseRole: "manager",
      employeeOverrides: { grant: ["pricing.manage"], deny: ["reports.view", "pricing.manage"] },
    });
    expect(denied).not.toContain("reports.view");
    expect(denied).not.toContain("pricing.manage");
    expect(effectivePermissions("manager", { grant: ["pricing.manage"], deny: [] })).toContain("pricing.manage");
  });

  it("keeps reports on owner/manager/accounts and pricing with owner/admin", () => {
    expect(can("owner", "reports.view")).toBe(true);
    expect(can("manager", "reports.view")).toBe(true);
    expect(can("accounts", "reports.view")).toBe(true);
    expect(can("admin", "reports.view")).toBe(false);
    expect(can("owner", "inventory.costs")).toBe(true);
    expect(can("admin", "inventory.costs")).toBe(true);
    expect(can("manager", "inventory.costs")).toBe(true);
    expect(can("accounts", "inventory.costs")).toBe(true);
    expect(can("counter", "inventory.costs")).toBe(false);
    expect(can("technician", "inventory.costs")).toBe(false);
    expect(can("inventory", "inventory.costs")).toBe(false);
    expect(can("admin", "pricing.manage")).toBe(true);
    expect(can("manager", "pricing.manage")).toBe(false);
    expect(can("manager", "users.manage")).toBe(false);
    expect(can("manager", "square.manage")).toBe(false);
    expect(can("manager", "backup.manage")).toBe(false);
    expect(can("manager", "notices.manage")).toBe(false);
    expect(can("manager", "refunds.manage")).toBe(true);
    expect(can("technician", "pricing.manage")).toBe(false);
    expect(can("counter", "payments.take")).toBe(true);
    expect(can("technician", "payments.take")).toBe(false);
    expect(can("inventory", "inventory.view")).toBe(true);
    expect(can("inventory", "stock.adjust")).toBe(true);
    expect(can("inventory", "quotes.edit")).toBe(true);
    expect(can("inventory", "payments.take")).toBe(false);
    expect(can("inventory", "jobs.edit")).toBe(false);
    expect(can("accounts", "expenses.manage")).toBe(true);
    expect(can("accounts", "refunds.manage")).toBe(true);
    expect(can("accounts", "jobs.edit")).toBe(false);
    expect(can("trainee", "jobs.edit")).toBe(true);
    expect(can("trainee", "quotes.edit")).toBe(true);
    expect(can("trainee", "inventory.view")).toBe(true);
    expect(can("trainee", "payments.take")).toBe(false);
    expect(can("trainee", "stock.adjust")).toBe(false);
  });

  it("puts only the job number in the barcode", () => {
    expect(jobBarcodePayload("TB-2026-000001")).toBe("TB-2026-000001");
    expect(isJobBarcode("TB-2026-000001")).toBe(true);
    expect(jobBarcodePayload("TB-2026-000001").includes("0412")).toBe(false);
  });

  it("assembles a keyboard-wedge scan", () => {
    let buffer = { text: "", lastAt: 0 };
    let done: string | null = null;
    for (const key of ["T", "B", "-", "1", "Enter"]) {
      const step = pushScanKey(buffer, key, buffer.lastAt + 10);
      buffer = step.buffer;
      done = step.complete ?? done;
    }
    expect(done).toBe("TB-1");
  });

  it("keeps the prescribed notice and the draft terms intact", () => {
    expect(REFURBISHED_GOODS_NOTICE).toBe(
      "Goods presented for repair may be replaced by refurbished goods of the same type rather than being repaired. Refurbished parts may be used to repair the goods.",
    );
    expect(DATA_LOSS_NOTICE).toContain("loss of the data");
    expect(DRAFT_REPAIR_TERMS).toContain("Australian Consumer Law");
    expect(DRAFT_REPAIR_TERMS).not.toContain(REFURBISHED_GOODS_NOTICE);
    expect(gstIncludedCents(5000, 1000)).toBe(455);
  });
});

describe("roles and permissions", () => {
  it("exposes a summary for every role and counter can quote but not manage users", () => {
    expect(ROLE_SUMMARY.owner).toContain("Full access");
    expect(ROLE_SUMMARY.technician).toContain("bench");
    expect(ROLE_SUMMARY.manager).toContain("Floor lead");
    expect(ROLE_SUMMARY.inventory).toContain("Parts");
    expect(ROLE_SUMMARY.accounts).toContain("Money");
    expect(ROLE_SUMMARY.trainee).toContain("Restricted");
    expect(can("counter", "quotes.edit")).toBe(true);
    expect(can("counter", "users.manage")).toBe(false);
    expect(permissionsForRole("technician")).toContain("quotes.edit");
    expect(permissionsForRole("technician")).not.toContain("payments.take");
    expect(permissionsForRole("trainee")).toEqual(["jobs.edit", "inventory.view", "quotes.edit"]);
    expect(can("owner", "refurb.seller.view")).toBe(true);
    expect(can("admin", "refurb.seller.view")).toBe(true);
    expect(can("manager", "refurb.seller.view")).toBe(false);
    expect(can("counter", "refurb.seller.view")).toBe(false);
    expect(can("technician", "refurb.seller.view")).toBe(false);
    expect(can("owner", "notices.manage")).toBe(true);
    expect(can("admin", "notices.manage")).toBe(false);
    expect(can("manager", "notices.manage")).toBe(false);
  });

  it("applies grant/deny overrides within delegatable authority", () => {
    expect(delegatablePermissions("admin")).not.toContain("backup.manage");
    expect(() =>
      assertPermissionOverridesAllowed("admin", "counter", { grant: ["backup.manage"], deny: [] }),
    ).toThrow(/cannot grant/);
    const effective = effectivePermissions("counter", { grant: ["reports.view"], deny: ["payments.take"] });
    expect(effective).toContain("reports.view");
    expect(effective).not.toContain("payments.take");
  });
});
