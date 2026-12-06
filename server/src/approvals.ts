/**
 * Workshop OS 3.0 — manager/owner approval requests for restricted actions.
 */
import { can } from "@workshop/domain";
import type { Db } from "./db.js";
import { permits, HttpError,
  audit,
  id,
  many,
  nowIso,
  num,
  one,
  str,
  type Actor, } from "./util.js";

export async function ensureApprovalsSchema(db: Db) {
  await db.exec(`
    CREATE TABLE IF NOT EXISTS approval_requests (
      id TEXT PRIMARY KEY,
      kind TEXT NOT NULL,
      status TEXT NOT NULL DEFAULT 'pending',
      requester_id TEXT NOT NULL,
      record_type TEXT NOT NULL,
      record_id TEXT NOT NULL,
      record_version TEXT,
      payload_json TEXT NOT NULL DEFAULT '{}',
      reason TEXT NOT NULL DEFAULT '',
      impact_cents INTEGER,
      decided_by TEXT,
      decided_at TEXT,
      expires_at TEXT NOT NULL,
      created_at TEXT NOT NULL
    );
  `);
}

export async function createApprovalRequest(
  db: Db,
  actor: Actor,
  input: {
    kind: string;
    recordType: string;
    recordId: string;
    recordVersion?: string;
    payload?: Record<string, unknown>;
    reason?: string;
    impactCents?: number;
    expiresMinutes?: number;
  },
) {
  const approvalId = id();
  const at = nowIso();
  const expires = new Date(Date.now() + (input.expiresMinutes ?? 30) * 60_000).toISOString();
  await db.query(
    `INSERT INTO approval_requests(id, kind, status, requester_id, record_type, record_id, record_version, payload_json, reason, impact_cents, expires_at, created_at)
     VALUES ($1,$2,'pending',$3,$4,$5,$6,$7,$8,$9,$10,$11)`,
    [
      approvalId,
      input.kind,
      actor.id,
      input.recordType,
      input.recordId,
      input.recordVersion ?? null,
      JSON.stringify(input.payload ?? {}),
      input.reason ?? "",
      input.impactCents ?? null,
      expires,
      at,
    ],
  );
  await audit(db, actor.id, "approval.request", "approval", approvalId, {
    kind: input.kind,
    recordId: input.recordId,
  });
  return { id: approvalId, expiresAt: expires, status: "pending" };
}

export async function listPendingApprovals(db: Db, actor: Actor) {
  if (!permits(actor, "refunds.manage") && !permits(actor, "users.manage") && actor.role !== "manager") {
    throw new HttpError(403, "You do not have permission to review approvals.");
  }
  const rows = await many(
    db,
    `SELECT * FROM approval_requests WHERE status = 'pending' AND expires_at > $1 ORDER BY created_at`,
    [nowIso()],
  );
  return {
    approvals: rows.map((row) => ({
      id: str(row.id),
      kind: str(row.kind),
      requesterId: str(row.requester_id),
      recordType: str(row.record_type),
      recordId: str(row.record_id),
      reason: str(row.reason),
      impactCents: row.impact_cents == null ? null : num(row.impact_cents),
      expiresAt: str(row.expires_at),
      createdAt: str(row.created_at),
    })),
  };
}

export async function decideApproval(
  db: Db,
  actor: Actor,
  approvalId: string,
  decision: "approved" | "denied",
) {
  if (!permits(actor, "refunds.manage") && !permits(actor, "users.manage") && actor.role !== "manager") {
    throw new HttpError(403, "You do not have permission to decide approvals.");
  }
  const row = await one(db, `SELECT * FROM approval_requests WHERE id = $1`, [approvalId]);
  if (!row) throw new HttpError(404, "Approval not found.");
  if (str(row.status) !== "pending") throw new HttpError(409, "That approval is no longer pending.");
  if (str(row.expires_at) < nowIso()) {
    await db.query(`UPDATE approval_requests SET status = 'expired' WHERE id = $1`, [approvalId]);
    throw new HttpError(409, "That approval has expired.");
  }
  if (str(row.requester_id) === actor.id) {
    throw new HttpError(403, "You cannot approve your own request.");
  }
  const at = nowIso();
  await db.query(
    `UPDATE approval_requests SET status = $2, decided_by = $3, decided_at = $4 WHERE id = $1 AND status = 'pending'`,
    [approvalId, decision, actor.id, at],
  );
  await audit(db, actor.id, `approval.${decision}`, "approval", approvalId, {
    kind: str(row.kind),
    recordId: str(row.record_id),
  });
  return { id: approvalId, status: decision };
}
