import {
  DIAGNOSTIC_POLICY_TEXT,
  DATA_LOSS_NOTICE,
  REFURBISHED_GOODS_NOTICE,
  computeJobMoney,
  orderQuoteLines,
  quoteTotals,
  resolveSellPrice,
  type GstTreatment,
  type JobMoney,
  type QuoteLine,
} from "@workshop/domain";
import type { Db } from "./db.js";
import {
  DEFAULT_DIAGNOSTIC,
  DEFAULT_NOTICES,
  DEFAULT_PRICING,
  DEFAULT_SHOP,
  many,
  num,
  one,
  setting,
  str,
  type DiagnosticSettings,
  type PricingSettings,
} from "./util.js";

export type PartRow = {
  id: string;
  sku: string;
  barcode: string;
  name: string;
  models: string;
  grade: string;
  supplier: string;
  category_id: string | null;
  cost_cents: number;
  manual_sell_cents: number | null;
  part_markup_bps: number | null;
  bin: string;
  reorder_point: number;
  on_hand: number;
  reserved: number;
  gst_treatment: GstTreatment;
  active: number;
};

export async function pricePart(db: Db, part: PartRow) {
  const pricing = await setting(db, "pricing", DEFAULT_PRICING);
  const category = part.category_id
    ? await one<{ markup_bps: number | null }>(db, `SELECT markup_bps FROM categories WHERE id = $1`, [part.category_id])
    : null;
  return {
    pricing,
    ...resolveSellPrice({
      costCents: num(part.cost_cents),
      manualSellCents: part.manual_sell_cents == null ? null : num(part.manual_sell_cents),
      partMarkupBps: part.part_markup_bps == null ? null : num(part.part_markup_bps),
      categoryMarkupBps: category?.markup_bps == null ? null : num(category.markup_bps),
      shopMarkupBps: pricing.shopMarkupBps,
    }),
  };
}

export function toLine(row: Record<string, unknown>): QuoteLine {
  return {
    id: str(row.id),
    kind: str(row.kind) as QuoteLine["kind"],
    repairTaskId: row.repair_task_id ? str(row.repair_task_id) : null,
    partId: row.part_id ? str(row.part_id) : null,
    sku: row.sku ? str(row.sku) : null,
    description: str(row.description),
    qty: num(row.qty),
    unitCents: num(row.unit_cents),
    costCents: row.cost_cents == null ? null : num(row.cost_cents),
    gstTreatment: str(row.gst_treatment) as GstTreatment,
  };
}

export async function linesFor(db: Db, table: "quote_lines" | "invoice_lines" | "pos_lines", parentColumn: string, parentId: string) {
  const rows = await many(db, `SELECT * FROM ${table} WHERE ${parentColumn} = $1 ORDER BY position`, [parentId]);
  return orderQuoteLines(rows.map(toLine));
}

export async function jobMoney(db: Db, job: Record<string, unknown>) {
  const jobId = str(job.id);
  const quotes = await many(db, `SELECT * FROM quotes WHERE job_id = $1 ORDER BY version`, [jobId]);
  const approved = [...quotes].reverse().find((row) => row.status === "approved");
  const issued = [...quotes].reverse().find((row) => row.status === "issued");
  const needsFreshApproval = Boolean(issued && (!approved || num(issued.version) > num(approved.version)));
  const repairApproved = Boolean(approved) && !needsFreshApproval;
  const repairDeclined = !repairApproved && quotes.some((row) => row.status === "declined");
  const pricing = await setting<PricingSettings>(db, "pricing", DEFAULT_PRICING);
  const diagnostic = await setting<DiagnosticSettings>(db, "diagnostic", DEFAULT_DIAGNOSTIC);
  const payments = await many(db, `SELECT * FROM payments WHERE job_id = $1`, [jobId]);
  const refunds = await many(
    db,
    `SELECT r.* FROM refunds r JOIN payments p ON p.id = r.payment_id WHERE p.job_id = $1 AND r.status = 'confirmed'`,
    [jobId],
  );
  const sumKind = (kind: string) => {
    const rows = payments.filter((row) => row.kind === kind && row.status === "confirmed");
    const paid = rows.reduce((sum, row) => sum + num(row.amount_cents), 0);
    const ids = new Set(rows.map((row) => str(row.id)));
    const refunded = refunds.filter((row) => ids.has(str(row.payment_id))).reduce((sum, row) => sum + num(row.amount_cents), 0);
    return { paid, refunded };
  };
  const diag = sumKind("diagnostic");
  const repair = sumKind("repair");
  const deposit = sumKind("deposit");
  const active = repairApproved ? approved : null;
  const money: JobMoney = computeJobMoney({
    repairApproved,
    repairDeclined,
    repairTotalCents: active ? num(active.total_cents) : 0,
    diagnosticChargeCents: num(job.diagnostic_cents),
    diagnosticPaidCents: diag.paid,
    diagnosticRefundedCents: diag.refunded,
    // Deposits count toward the repair balance once a quote is approved.
    repairPaidCents: Math.max(repair.paid + deposit.paid - repair.refunded - deposit.refunded, 0),
    policy: diagnostic.policy,
  });
  const quoteId = str((active ?? issued ?? quotes.at(-1))?.id ?? "") || null;
  const invoice = active
    ? await one(db, `SELECT * FROM invoices WHERE quote_id = $1 AND status = 'open' ORDER BY created_at DESC LIMIT 1`, [str(active.id)])
    : null;
  return {
    money,
    needsFreshApproval,
    pendingTotalCents: needsFreshApproval ? num(issued?.total_cents) : null,
    repairApproved,
    repairDeclined,
    quotes,
    payments,
    refunds,
    quoteId,
    invoice,
    pricing,
    diagnostic,
    policyText: DIAGNOSTIC_POLICY_TEXT,
  };
}

export async function jobBundle(db: Db, jobId: string) {
  const job = await one(db, `SELECT * FROM jobs WHERE id = $1 OR number = $1`, [jobId]);
  if (!job) return null;
  const customer = await one(db, `SELECT * FROM customers WHERE id = $1`, [str(job.customer_id)]);
  const finance = await jobMoney(db, job);
  const draft = [...finance.quotes].reverse().find((row) => row.status === "draft");
  const shownQuote = draft ?? [...finance.quotes].reverse().find((row) => row.status === "issued") ?? [...finance.quotes].reverse().find((row) => row.status === "approved");
  const quoteLines = shownQuote ? await linesFor(db, "quote_lines", "quote_id", str(shownQuote.id)) : [];
  const invoiceLines = finance.invoice ? await linesFor(db, "invoice_lines", "invoice_id", str(finance.invoice.id)) : [];
  const [notes, events, trays, attachments, orders, reservations, checks, timers, signatures, messages, handover, claims] = await Promise.all([
    many(db, `SELECT n.*, u.name AS actor_name FROM job_notes n LEFT JOIN users u ON u.id = n.actor_id WHERE n.job_id = $1 ORDER BY n.at`, [str(job.id)]),
    many(db, `SELECT e.*, u.name AS actor_name FROM job_events e LEFT JOIN users u ON u.id = e.actor_id WHERE e.job_id = $1 ORDER BY e.at`, [str(job.id)]),
    many(db, `SELECT * FROM tray_moves WHERE job_id = $1 ORDER BY at`, [str(job.id)]),
    many(db, `SELECT id, kind, filename, mime, bytes, created_at FROM attachments WHERE job_id = $1 ORDER BY created_at`, [str(job.id)]),
    many(db, `SELECT o.*, p.name AS part_name, p.sku FROM supplier_orders o JOIN parts p ON p.id = o.part_id WHERE o.job_id = $1 ORDER BY o.created_at`, [str(job.id)]),
    many(db, `SELECT * FROM reservations WHERE job_id = $1 ORDER BY created_at`, [str(job.id)]),
    many(db, `SELECT * FROM checklist_items WHERE job_id = $1 ORDER BY phase, label`, [str(job.id)]),
    many(db, `SELECT t.*, u.name AS technician_name FROM timer_sessions t JOIN users u ON u.id = t.technician_id WHERE t.job_id = $1 ORDER BY t.started_at`, [str(job.id)]),
    many(db, `SELECT id, document, signer_name, signed_at, method, staff_user_id, square_action_id, sandbox, terms_version_id, quote_id, brief FROM signatures WHERE job_id = $1 ORDER BY signed_at`, [str(job.id)]),
    many(db, `SELECT id, template, body, status, created_at, to_phone FROM sms_messages WHERE job_id = $1 ORDER BY created_at`, [str(job.id)]),
    one(db, `SELECT h.*, u.name AS staff_name FROM handovers h JOIN users u ON u.id = h.staff_user_id WHERE h.job_id = $1`, [str(job.id)]),
    many(db, `SELECT * FROM warranty_claims WHERE job_id = $1 ORDER BY created_at`, [str(job.id)]),
  ]);
  const qld = await one(db, `SELECT * FROM qld_cases WHERE job_id = $1`, [str(job.id)]);
  const qldEvents = qld ? await many(db, `SELECT * FROM qld_events WHERE case_id = $1 ORDER BY at`, [str(qld.id)]) : [];
  const notices = await setting(db, "notices", DEFAULT_NOTICES);
  const shop = await setting(db, "shop", DEFAULT_SHOP);
  let familyVisit = null as Awaited<ReturnType<typeof import("./shop-floor-pack.js").familyVisitForJob>> | null;
  try {
    const floor = await import("./shop-floor-pack.js");
    familyVisit = await floor.familyVisitForJob(db, str(job.id));
  } catch {
    familyVisit = null;
  }
  return {
    job,
    customer,
    familyVisit,
    shop,
    notices: {
      dataLoss: DATA_LOSS_NOTICE,
      refurbished: notices.refurbishedPractice ? REFURBISHED_GOODS_NOTICE : null,
    },
    quote: shownQuote
      ? {
          ...shownQuote,
          lines: quoteLines,
          summary: quoteTotals(quoteLines, finance.pricing.gstRegistered, finance.pricing.gstRateBps),
          total_cents: num(shownQuote.total_cents),
          gst_cents: num(shownQuote.gst_cents),
        }
      : null,
    quotes: finance.quotes,
    invoice: finance.invoice
      ? { ...finance.invoice, lines: invoiceLines, total_cents: num(finance.invoice.total_cents), gst_cents: num(finance.invoice.gst_cents) }
      : null,
    money: finance.money,
    needsFreshApproval: finance.needsFreshApproval,
    pendingTotalCents: finance.pendingTotalCents,
    policyText: finance.policyText,
    payments: finance.payments,
    refunds: finance.refunds,
    notes,
    events,
    trays,
    attachments,
    supplierOrders: orders,
    reservations,
    checks,
    timers,
    signatures,
    messages,
    handover,
    warrantyClaims: claims,
    qld: qld ? { ...qld, events: qldEvents } : null,
  };
}

export function publicSnapshot(bundle: Awaited<ReturnType<typeof jobBundle>>, document: string) {
  if (!bundle) return null;
  const snapshot = bundle.job.terms_snapshot ? JSON.parse(str(bundle.job.terms_snapshot)) : null;
  return {
    document,
    jobNumber: bundle.job.number,
    device: `${bundle.job.brand} ${bundle.job.model}`.trim(),
    fault: bundle.job.fault,
    intakeMode: bundle.job.intake_mode,
    terms: snapshot,
    quote: bundle.quote,
    money: {
      partsCents: bundle.money ? undefined : undefined,
      totalCents: bundle.quote?.summary.totalCents ?? null,
      diagnosticCents: num(bundle.job.diagnostic_cents),
      creditCents: bundle.money.creditCents,
      dueCents: bundle.money.squareRepairCents,
      diagnosticDueCents: bundle.money.squareDiagnosticCents,
    },
    policyText: bundle.policyText,
    shop: bundle.shop,
  };
}
