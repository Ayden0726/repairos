import type { Db, Row } from "./db.js";
import { HttpError, assertCan, audit, str, type Actor } from "./util.js";

export type PostQcSummary = {
  total: number;
  pending: number;
  failed: number;
  satisfied: number;
  failLabels: string[];
};

export function summarisePostQc(items: Row[]): PostQcSummary {
  let pending = 0;
  let failed = 0;
  let satisfied = 0;
  const failLabels: string[] = [];
  for (const item of items) {
    const result = str(item.result);
    if (result === "pass" || result === "na") satisfied += 1;
    else if (result === "fail") {
      failed += 1;
      failLabels.push(str(item.label));
    } else pending += 1;
  }
  return { total: items.length, pending, failed, satisfied, failLabels };
}

/** Post-repair QC must be complete (or explicitly excepted) before ready / collected. */
export function assertPostQcAllowsProgress(
  items: Row[],
  exceptionReason: string | undefined,
  actor: Actor,
  action: "ready" | "collected",
): void {
  const summary = summarisePostQc(items);
  const trimmed = exceptionReason?.trim() ?? "";
  const hasException = trimmed.length > 0;

  if (summary.failed > 0 && !hasException) {
    throw new HttpError(
      409,
      `Post-repair checks failed (${summary.failLabels.join(", ")}). Re-test or record an authorised exception.`,
    );
  }
  if ((summary.pending > 0 || summary.total === 0) && !hasException) {
    throw new HttpError(
      409,
      action === "ready"
        ? "Finish the post-repair checks, or record an authorised exception."
        : "Finish the post-repair checks, or confirm an authorised QC exception before handover.",
    );
  }
  if (hasException) {
    assertCan(actor, "checklist.exception");
  }
}

export async function auditQcException(
  db: Db,
  actor: Actor,
  jobId: string,
  reason: string,
  action: "ready" | "handover",
  summary: PostQcSummary,
): Promise<void> {
  await db.query(`UPDATE jobs SET ready_exception = $2 WHERE id = $1`, [jobId, reason]);
  await audit(db, actor.id, "checklist.exception", "job", jobId, {
    action,
    reason,
    postQc: summary,
  });
}