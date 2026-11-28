import type { Db } from "./db.js";
import {
  HttpError,
  audit,
  brisbaneToday,
  id,
  nowIso,
  one,
  many,
  sha256,
  str,
  type Actor,
} from "./util.js";

const ALPHABET = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
export const BOARD_COOKIE = "wos_board";

export function newBoardPairingCode(): string {
  const chars: string[] = [];
  for (let i = 0; i < 4; i++) {
    chars.push(ALPHABET[Math.floor(Math.random() * ALPHABET.length)]!);
  }
  return `WB-${chars.join("")}`;
}

function newSecret(): string {
  return sha256(id() + nowIso()).slice(0, 32);
}

export function parseBoardCookie(raw: string | undefined): { displayId: string; secret: string } | null {
  if (!raw) return null;
  const value = raw.trim();
  const dot = value.indexOf(".");
  if (dot < 8) return null;
  const displayId = value.slice(0, dot);
  const secret = value.slice(dot + 1);
  if (!displayId || secret.length < 16) return null;
  return { displayId, secret };
}

export function boardCookieValue(displayId: string, secret: string): string {
  return `${displayId}.${secret}`;
}

export type BoardDisplayRow = {
  id: string;
  code: string;
  name: string;
  paired: boolean;
  pairedAt: string | null;
  lastSeenAt: string | null;
  createdAt: string;
};

function mapDisplay(row: Record<string, unknown>): BoardDisplayRow {
  return {
    id: str(row.id),
    code: str(row.code),
    name: str(row.name || "Waiting board"),
    paired: Boolean(row.paired_at) && !row.revoked_at,
    pairedAt: row.paired_at ? str(row.paired_at) : null,
    lastSeenAt: row.last_seen_at ? str(row.last_seen_at) : null,
    createdAt: str(row.created_at),
  };
}

export async function claimBoardDisplay(db: Db, existingCookie?: string) {
  const parsed = parseBoardCookie(existingCookie);
  if (parsed) {
    const row = await one(
      db,
      `SELECT * FROM board_displays WHERE id = $1 AND revoked_at IS NULL`,
      [parsed.displayId],
    );
    if (row && sha256(parsed.secret) === str(row.secret_hash)) {
      await db.query(`UPDATE board_displays SET last_seen_at = $2 WHERE id = $1`, [parsed.displayId, nowIso()]);
      return {
        display: mapDisplay(row),
        secret: parsed.secret,
        cookie: boardCookieValue(parsed.displayId, parsed.secret),
        fresh: false,
      };
    }
  }

  const displayId = id();
  const secret = newSecret();
  let code = newBoardPairingCode();
  for (let attempt = 0; attempt < 8; attempt++) {
    const clash = await one(db, `SELECT id FROM board_displays WHERE code = $1 AND revoked_at IS NULL`, [code]);
    if (!clash) break;
    code = newBoardPairingCode();
  }
  const createdAt = nowIso();
  await db.query(
    `INSERT INTO board_displays(id, code, secret_hash, name, paired_at, paired_by, last_seen_at, created_at, revoked_at)
     VALUES ($1,$2,$3,'Waiting board',NULL,NULL,$4,$4,NULL)`,
    [displayId, code, sha256(secret), createdAt],
  );
  return {
    display: {
      id: displayId,
      code,
      name: "Waiting board",
      paired: false,
      pairedAt: null,
      lastSeenAt: createdAt,
      createdAt,
    },
    secret,
    cookie: boardCookieValue(displayId, secret),
    fresh: true,
  };
}

export async function boardSessionFromCookie(db: Db, cookie: string | undefined) {
  const parsed = parseBoardCookie(cookie);
  if (!parsed) return null;
  const row = await one(
    db,
    `SELECT * FROM board_displays WHERE id = $1 AND revoked_at IS NULL`,
    [parsed.displayId],
  );
  if (!row || sha256(parsed.secret) !== str(row.secret_hash)) return null;
  await db.query(`UPDATE board_displays SET last_seen_at = $2 WHERE id = $1`, [parsed.displayId, nowIso()]);
  return mapDisplay(row);
}

export async function listBoardDisplays(db: Db) {
  const rows = await many(
    db,
    `SELECT * FROM board_displays WHERE revoked_at IS NULL ORDER BY
       CASE WHEN paired_at IS NULL THEN 0 ELSE 1 END,
       created_at DESC`,
  );
  return { displays: rows.map(mapDisplay) };
}

export async function pairBoardDisplay(db: Db, actor: Actor, codeRaw: string, name?: string) {
  const code = codeRaw.trim().toUpperCase().replace(/\s+/g, "");
  if (!code.startsWith("WB-") || code.length < 7) {
    throw new HttpError(400, "Enter the code shown on the waiting board (WB-XXXX).");
  }
  const row = await one(
    db,
    `SELECT * FROM board_displays WHERE code = $1 AND revoked_at IS NULL`,
    [code],
  );
  if (!row) throw new HttpError(404, "No waiting board is showing that code. Open /board on the Pi first.");
  if (row.paired_at) {
    return mapDisplay(row);
  }
  const pairedAt = nowIso();
  const displayName = (name ?? "").trim() || str(row.name) || "Waiting board";
  await db.query(
    `UPDATE board_displays SET paired_at = $2, paired_by = $3, name = $4, last_seen_at = $2 WHERE id = $1`,
    [str(row.id), pairedAt, actor.id, displayName],
  );
  await audit(db, actor.id, "board.pair", "board_display", str(row.id), { code, name: displayName });
  return mapDisplay({ ...row, paired_at: pairedAt, paired_by: actor.id, name: displayName });
}

export async function revokeBoardDisplay(db: Db, actor: Actor, displayId: string) {
  const row = await one(db, `SELECT id FROM board_displays WHERE id = $1 AND revoked_at IS NULL`, [displayId]);
  if (!row) throw new HttpError(404, "Waiting board not found.");
  await db.query(`UPDATE board_displays SET revoked_at = $2 WHERE id = $1`, [displayId, nowIso()]);
  await audit(db, actor.id, "board.revoke", "board_display", displayId, {});
  return { ok: true };
}

/** Human wait / ETA line for the public board (no prices, no customer names). */
export function waitTimeLabel(job: {
  status: string;
  promisedOn: string | null;
  partsEta: string | null;
  estimateMinutes?: number | null;
}): string {
  if (job.status === "ready_for_pickup") return "Ready now";
  if (job.status === "awaiting_parts" || job.status === "waiting_parts" || job.status === "waiting_for_parts") {
    return job.partsEta ? `Parts ${job.partsEta}` : "Waiting on parts";
  }
  if (job.promisedOn) {
    const today = brisbaneToday();
    const promise = job.promisedOn.slice(0, 10);
    if (promise < today) return "Overdue";
    if (promise === today) return "Due today";
    const tomorrow = new Date(`${today}T12:00:00+10:00`);
    tomorrow.setDate(tomorrow.getDate() + 1);
    const tomorrowIso = brisbaneToday(tomorrow);
    if (promise === tomorrowIso) return "Due tomorrow";
    // Show remaining calendar days in Brisbane
    const start = new Date(`${today}T12:00:00+10:00`).getTime();
    const end = new Date(`${promise}T12:00:00+10:00`).getTime();
    const days = Math.round((end - start) / 86_400_000);
    if (days > 0 && days <= 14) return `~${days} day${days === 1 ? "" : "s"}`;
    return `Due ${promise}`;
  }
  if (job.status === "in_repair" || job.status === "testing") {
    if (job.estimateMinutes && job.estimateMinutes > 0) {
      if (job.estimateMinutes < 60) return `~${job.estimateMinutes} min`;
      const hours = Math.round(job.estimateMinutes / 60);
      return `~${hours} hr`;
    }
    return "On the bench";
  }
  if (job.status === "quoted" || job.status === "diagnosis" || job.status === "diagnosing" || job.status === "awaiting_approval") {
    return "Awaiting approval";
  }
  return "In progress";
}
