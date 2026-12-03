import { can, formatAud, resolveSellPrice } from "@workshop/domain";
import type { Db } from "./db.js";
import { jobBundle } from "./readmodel.js";
import {
  DEFAULT_PRICING,
  DEFAULT_SHOP,
  HttpError,
  audit,
  brisbaneToday,
  id,
  many,
  nowIso,
  num,
  one,
  setting,
  str,
  type Actor,
} from "./util.js";

export async function pushNotification(
  db: Db,
  input: { kind: string; title: string; body: string; href?: string; dedupeKey?: string },
) {
  if (input.dedupeKey) {
    const existing = await one(db, `SELECT id FROM staff_notifications WHERE dedupe_key = $1`, [input.dedupeKey]);
    if (existing) return { id: str(existing.id), duplicate: true };
  }
  const notificationId = id();
  await db.query(
    `INSERT INTO staff_notifications(id, kind, title, body, href, dedupe_key, created_at) VALUES ($1,$2,$3,$4,$5,$6,$7)`,
    [notificationId, input.kind, input.title, input.body, input.href ?? null, input.dedupeKey ?? null, nowIso()],
  );
  return { id: notificationId, duplicate: false };
}

export async function ensureNotificationReadsSchema(db: Db) {
  await db.exec(`
    CREATE TABLE IF NOT EXISTS staff_notification_reads (
      notification_id TEXT NOT NULL,
      user_id TEXT NOT NULL,
      read_at TEXT NOT NULL,
      PRIMARY KEY (notification_id, user_id)
    );
  `);
}

export async function listNotifications(db: Db, actorId?: string, since?: string) {
  await ensureNotificationReadsSchema(db);
  const rows = since
    ? await many(db, `SELECT * FROM staff_notifications WHERE created_at > $1 ORDER BY created_at DESC LIMIT 100`, [since])
    : await many(db, `SELECT * FROM staff_notifications ORDER BY created_at DESC LIMIT 100`);
  const readIds = new Set<string>();
  if (actorId && rows.length) {
    const ids = rows.map((row) => str(row.id));
    const placeholders = ids.map((_, i) => `$${i + 2}`).join(",");
    const reads = await many(
      db,
      `SELECT notification_id FROM staff_notification_reads WHERE user_id = $1 AND notification_id IN (${placeholders})`,
      [actorId, ...ids],
    );
    for (const row of reads) readIds.add(str(row.notification_id));
  }
  return {
    notifications: rows.map((row) => ({
      id: str(row.id),
      kind: str(row.kind),
      title: str(row.title),
      body: str(row.body),
      href: row.href ? str(row.href) : null,
      createdAt: str(row.created_at),
      read: actorId ? readIds.has(str(row.id)) : false,
    })),
    unreadCount: actorId ? rows.filter((row) => !readIds.has(str(row.id))).length : rows.length,
  };
}

export async function markNotificationRead(db: Db, actorId: string, notificationId: string) {
  await ensureNotificationReadsSchema(db);
  const row = await one(db, `SELECT id FROM staff_notifications WHERE id = $1`, [notificationId]);
  if (!row) throw new HttpError(404, "Notification not found.");
  await db.query(
    `INSERT INTO staff_notification_reads(notification_id, user_id, read_at) VALUES ($1,$2,$3)
     ON CONFLICT (notification_id, user_id) DO NOTHING`,
    [notificationId, actorId, nowIso()],
  );
  return { ok: true, id: notificationId, read: true };
}

export async function markAllNotificationsRead(db: Db, actorId: string) {
  await ensureNotificationReadsSchema(db);
  const rows = await many(db, `SELECT id FROM staff_notifications ORDER BY created_at DESC LIMIT 200`);
  const at = nowIso();
  for (const row of rows) {
    await db.query(
      `INSERT INTO staff_notification_reads(notification_id, user_id, read_at) VALUES ($1,$2,$3)
       ON CONFLICT (notification_id, user_id) DO NOTHING`,
      [str(row.id), actorId, at],
    );
  }
  return { ok: true, marked: rows.length };
}

export async function createWalkIn(
  db: Db,
  actor: Actor,
  input: { name: string; phone?: string; device?: string; note?: string },
) {
  const walkInId = id();
  await db.query(
    `INSERT INTO walk_ins(id, name, phone, device, note, status, created_at, created_by) VALUES ($1,$2,$3,$4,$5,'waiting',$6,$7)`,
    [walkInId, input.name.trim(), input.phone?.trim() ?? "", input.device?.trim() ?? "", input.note?.trim() ?? "", nowIso(), actor.id],
  );
  await pushNotification(db, {
    kind: "walk_in",
    title: "Walk-in waiting",
    body: `${input.name.trim()}${input.device ? ` · ${input.device}` : ""}`,
    href: `walkin:${walkInId}`,
    dedupeKey: `walkin:${walkInId}`,
  });
  return { id: walkInId };
}

export async function listWalkIns(db: Db) {
  return {
    walkIns: await many(db, `SELECT * FROM walk_ins WHERE status = 'waiting' ORDER BY created_at`),
  };
}

export async function getWalkIn(db: Db, walkInId: string) {
  const row = await one(db, `SELECT * FROM walk_ins WHERE id = $1`, [walkInId]);
  if (!row) throw new HttpError(404, "Walk-in not found.");
  if (str(row.status) !== "waiting") throw new HttpError(409, "That walk-in is already closed.");
  return row;
}

export async function markWalkInConverted(db: Db, walkInId: string, jobId: string) {
  await db.query(`UPDATE walk_ins SET status = 'converted', job_id = $2, converted_at = $3 WHERE id = $1`, [
    walkInId,
    jobId,
    nowIso(),
  ]);
}

export async function dismissWalkIn(db: Db, walkInId: string) {
  await db.query(`UPDATE walk_ins SET status = 'dismissed', converted_at = $2 WHERE id = $1 AND status = 'waiting'`, [
    walkInId,
    nowIso(),
  ]);
  return { ok: true };
}

export async function createTradeIn(
  db: Db,
  actor: Actor,
  input: {
    customerName: string;
    customerPhone?: string;
    model: string;
    imei?: string;
    grade: string;
    payoutCents: number;
    note?: string;
  },
) {
  if (input.payoutCents < 0) throw new HttpError(400, "Payout cannot be negative.");
  const tradeId = id();
  await db.query(
    `INSERT INTO trade_ins(id, customer_name, customer_phone, model, imei, grade, payout_cents, note, status, created_at, actor_id)
     VALUES ($1,$2,$3,$4,$5,$6,$7,$8,'open',$9,$10)`,
    [
      tradeId,
      input.customerName.trim(),
      input.customerPhone?.trim() ?? "",
      input.model.trim(),
      input.imei?.trim() ?? "",
      input.grade.trim(),
      input.payoutCents,
      input.note?.trim() ?? "",
      nowIso(),
      actor.id,
    ],
  );
  await audit(db, actor.id, "tradein.create", "trade_in", tradeId, { payoutCents: input.payoutCents });
  await pushNotification(db, {
    kind: "trade_in",
    title: "Trade-in recorded",
    body: `${input.model} · ${input.grade} · ${formatAud(input.payoutCents)}`,
    href: `tradein:${tradeId}`,
  });
  return { id: tradeId };
}

export async function listTradeIns(db: Db) {
  return { tradeIns: await many(db, `SELECT * FROM trade_ins ORDER BY created_at DESC LIMIT 100`) };
}

export async function setPartsEta(db: Db, actor: Actor, jobId: string, eta: string, note?: string) {
  const job = await one(db, `SELECT * FROM jobs WHERE id = $1 OR number = $1`, [jobId]);
  if (!job) throw new HttpError(404, "Job not found.");
  await db.query(`UPDATE jobs SET parts_eta = $2, parts_eta_note = $3, updated_at = $4 WHERE id = $1`, [
    str(job.id),
    eta,
    note?.trim() ?? "",
    nowIso(),
  ]);
  await audit(db, actor.id, "job.parts_eta", "job", str(job.id), { eta, note });
  await pushNotification(db, {
    kind: "parts_eta",
    title: `Parts ETA · ${str(job.number)}`,
    body: note?.trim() ? `${eta} · ${note.trim()}` : eta,
    href: `job:${str(job.id)}`,
    dedupeKey: `parts_eta:${str(job.id)}:${eta}`,
  });
  return { ok: true, partsEta: eta };
}

export async function listPresets(db: Db, model?: string) {
  const rows = model
    ? await many(db, `SELECT * FROM presets WHERE lower(device_model) = lower($1) ORDER BY repair_type`, [model])
    : await many(db, `SELECT * FROM presets ORDER BY device_model, repair_type`);
  return { presets: rows };
}

export async function upsertPreset(
  db: Db,
  actor: Actor,
  input: {
    id?: string;
    deviceModel: string;
    repairType: string;
    partGrade?: string;
    labourCents: number;
    estimatedMinutes: number;
  },
) {
  if (!can(actor.role, "pricing.manage") && !can(actor.role, "users.manage")) {
    throw new HttpError(403, "You do not have permission to do that.");
  }
  const presetId = input.id ?? id();
  const existing = await one(db, `SELECT id FROM presets WHERE id = $1`, [presetId]);
  if (existing) {
    await db.query(
      `UPDATE presets SET device_model = $2, repair_type = $3, part_grade = $4, labour_cents = $5, estimated_minutes = $6 WHERE id = $1`,
      [presetId, input.deviceModel, input.repairType, input.partGrade ?? "", input.labourCents, input.estimatedMinutes],
    );
  } else {
    await db.query(
      `INSERT INTO presets(id, device_model, repair_type, part_grade, labour_mode, labour_cents, estimated_minutes, checks_json)
       VALUES ($1,$2,$3,$4,'fixed',$5,$6,'[]')`,
      [presetId, input.deviceModel, input.repairType, input.partGrade ?? "", input.labourCents, input.estimatedMinutes],
    );
  }
  return { id: presetId };
}

export async function deletePreset(db: Db, actor: Actor, presetId: string) {
  if (!can(actor.role, "pricing.manage") && !can(actor.role, "users.manage")) {
    throw new HttpError(403, "You do not have permission to do that.");
  }
  const existing = await one(db, `SELECT id, device_model, repair_type FROM presets WHERE id = $1`, [presetId]);
  if (!existing) throw new HttpError(404, "That repair service was not found.");
  await db.query(`DELETE FROM presets WHERE id = $1`, [presetId]);
  await audit(db, actor.id, "preset.delete", "preset", presetId, {
    device_model: str(existing.device_model),
    repair_type: str(existing.repair_type),
  });
  return { ok: true };
}

export async function cashUp(db: Db, actor: Actor, day = brisbaneToday()) {
  if (!can(actor.role, "reports.view")) throw new HttpError(403, "You do not have permission to do that.");
  const start = `${day}T00:00:00.000+10:00`;
  const end = `${day}T23:59:59.999+10:00`;
  const payments = await many(
    db,
    `SELECT method, kind, status, amount_cents FROM payments WHERE created_at >= $1 AND created_at <= $2 AND status = 'confirmed'`,
    [start, end],
  );
  const byMethod: Record<string, number> = {};
  let total = 0;
  for (const row of payments) {
    const method = str(row.method) || "other";
    byMethod[method] = (byMethod[method] ?? 0) + num(row.amount_cents);
    total += num(row.amount_cents);
  }
  const closed = await many(
    db,
    `SELECT id, number, status FROM jobs WHERE status = 'collected' AND updated_at >= $1 AND updated_at <= $2`,
    [start, end],
  );
  const credits = await many(
    db,
    `SELECT amount_cents FROM store_credit WHERE created_at >= $1 AND created_at <= $2`,
    [start, end],
  );
  const creditCents = credits.reduce((sum, row) => sum + num(row.amount_cents), 0);
  return {
    day,
    totalCents: total,
    byMethod,
    jobsClosed: closed.length,
    storeCreditCents: creditCents,
  };
}

export async function deadStock(db: Db, actor: Actor, days = 90) {
  if (!can(actor.role, "reports.view")) throw new HttpError(403, "You do not have permission to do that.");
  const cutoff = new Date(Date.now() - days * 86400000).toISOString();
  const rows = await many(
    db,
    `SELECT p.*, (
        SELECT MAX(at) FROM stock_movements m WHERE m.part_id = p.id AND m.kind IN ('fit','sale')
      ) AS last_fitted
     FROM parts p
     WHERE p.active = 1 AND p.on_hand > 0
     ORDER BY last_fitted NULLS FIRST, p.name`,
  );
  return {
    days,
    parts: rows
      .filter((row) => !row.last_fitted || str(row.last_fitted) < cutoff)
      .map((row) => ({
        id: str(row.id),
        sku: str(row.sku),
        name: str(row.name),
        onHand: num(row.on_hand),
        lastFitted: row.last_fitted ? str(row.last_fitted) : null,
      })),
  };
}

export async function techThroughput(db: Db, actor: Actor, days = 7) {
  if (!can(actor.role, "reports.view")) throw new HttpError(403, "You do not have permission to do that.");
  const cutoff = new Date(Date.now() - days * 86400000).toISOString();
  const completed = await many(
    db,
    `SELECT j.assignee_id, u.name, COUNT(*)::int AS jobs
     FROM jobs j
     LEFT JOIN users u ON u.id = j.assignee_id
     WHERE j.status = 'collected' AND j.updated_at >= $1
     GROUP BY j.assignee_id, u.name
     ORDER BY jobs DESC`,
    [cutoff],
  );
  const sessions = await many(
    db,
    `SELECT t.technician_id, u.name, t.started_at, t.paused_at, t.ended_at
     FROM timer_sessions t
     LEFT JOIN users u ON u.id = t.technician_id
     WHERE t.started_at >= $1`,
    [cutoff],
  );
  const byTech = new Map<string, { technician_id: string; name: string; seconds: number }>();
  const now = Date.now();
  for (const row of sessions) {
    const key = str(row.technician_id);
    const start = Date.parse(str(row.started_at));
    const end = row.ended_at ? Date.parse(str(row.ended_at)) : now;
    let seconds = Math.max(0, Math.floor((end - start) / 1000));
    if (row.paused_at && !row.ended_at) {
      seconds = Math.max(0, Math.floor((Date.parse(str(row.paused_at)) - start) / 1000));
    }
    const current = byTech.get(key) ?? { technician_id: key, name: str(row.name || "Unassigned"), seconds: 0 };
    current.seconds += seconds;
    byTech.set(key, current);
  }
  return { days, completed, timers: [...byTech.values()].sort((a, b) => b.seconds - a.seconds) };
}

export async function importPartsCsv(db: Db, actor: Actor, csv: string) {
  if (!can(actor.role, "stock.adjust")) throw new HttpError(403, "You do not have permission to do that.");
  const pricing = await setting(db, "pricing", DEFAULT_PRICING);
  const lines = csv
    .split(/\r?\n/)
    .map((line) => line.trim())
    .filter(Boolean);
  if (lines.length === 0) throw new HttpError(400, "The CSV is empty.");
  const header = lines[0]!.toLowerCase();
  const start = header.includes("sku") ? 1 : 0;
  let created = 0;
  let updated = 0;
  const preview: Array<{ sku: string; name: string; costCents: number; sellCents: number }> = [];
  for (const line of lines.slice(start)) {
    const cols = line.split(",").map((c) => c.trim().replace(/^"|"$/g, ""));
    const sku = cols[0] ?? "";
    const name = cols[1] ?? sku;
    const costCents = Math.round(Number(cols[2] ?? "0") * (String(cols[2] ?? "").includes(".") ? 100 : 1));
    if (!sku) continue;
    const sell = resolveSellPrice({
      costCents: Number.isFinite(costCents) ? costCents : 0,
      manualSellCents: null,
      partMarkupBps: null,
      categoryMarkupBps: null,
      shopMarkupBps: pricing.shopMarkupBps,
    });
    preview.push({ sku, name, costCents: Number.isFinite(costCents) ? costCents : 0, sellCents: sell.sellCents });
    const existing = await one(db, `SELECT id FROM parts WHERE sku = $1 OR barcode = $1`, [sku]);
    if (existing) {
      await db.query(`UPDATE parts SET name = $2, cost_cents = $3 WHERE id = $1`, [
        str(existing.id),
        name,
        Number.isFinite(costCents) ? costCents : 0,
      ]);
      updated += 1;
    } else {
      const partId = id();
      await db.query(
        `INSERT INTO parts(id, sku, barcode, name, models, grade, supplier, category_id, cost_cents, bin, reorder_point, on_hand, reserved, gst_treatment, active)
         VALUES ($1,$2,$2,$3,'','','',NULL,$4,'',0,0,0,'inclusive',1)`,
        [partId, sku, name, Number.isFinite(costCents) ? costCents : 0],
      );
      created += 1;
    }
  }
  await audit(db, actor.id, "parts.import", "parts", "csv", { created, updated });
  return { created, updated, preview: preview.slice(0, 40) };
}

export async function waitingBoard(db: Db) {
  const { waitTimeLabel } = await import("./board-pairing.js");
  const shop = await setting(db, "shop", DEFAULT_SHOP);
  const rows = await many(
    db,
    `SELECT number, status, brand, model, tray, next_action, promised_on, parts_eta, parts_eta_note, estimate_minutes
     FROM jobs
     WHERE status IN (
       'checked_in','diagnosing','awaiting_approval','awaiting_parts',
       'in_repair','testing','ready_for_pickup'
     )
     ORDER BY
       CASE status
         WHEN 'ready_for_pickup' THEN 0
         WHEN 'in_repair' THEN 1
         WHEN 'testing' THEN 1
         WHEN 'awaiting_parts' THEN 2
         WHEN 'awaiting_approval' THEN 3
         WHEN 'diagnosing' THEN 4
         ELSE 5
       END,
       CASE WHEN promised_on IS NULL OR promised_on = '' THEN 1 ELSE 0 END,
       promised_on,
       created_at`,
  );
  return {
    shopName: (shop.name || "").trim() || "Workshop",
    updatedAt: nowIso(),
    jobs: rows.map((row) => {
      const status = str(row.status);
      const promisedOn = row.promised_on ? str(row.promised_on) : null;
      const partsEta = row.parts_eta ? str(row.parts_eta) : null;
      const estimateMinutes = row.estimate_minutes == null ? null : Number(row.estimate_minutes);
      return {
        number: str(row.number),
        status,
        device: `${str(row.brand)} ${str(row.model)}`.trim(),
        tray: row.tray ? str(row.tray) : null,
        nextAction: str(row.next_action),
        promisedOn,
        partsEta,
        partsEtaNote: row.parts_eta_note ? str(row.parts_eta_note) : null,
        waitLabel: waitTimeLabel({ status, promisedOn, partsEta, estimateMinutes }),
      };
    }),
  };
}

export function waitingBoardPairHtml(opts: { shopName: string; code: string }): string {
  const shop = escapeBoardHtml(opts.shopName);
  const code = escapeBoardHtml(opts.code);
  return `<!doctype html><html><head><meta charset="utf-8"/>
<meta name="viewport" content="width=device-width,initial-scale=1"/>
<title>${shop} · Pair waiting board</title>
<style>
  html,body{height:100%;margin:0}
  body{font-family:"Segoe UI",system-ui,sans-serif;background:#0b1016;color:#f4f6f8;
    display:flex;align-items:center;justify-content:center}
  main{text-align:center;padding:32px;max-width:36rem}
  h1{margin:0 0 8px;font-size:clamp(28px,5vw,48px);font-weight:650}
  .sub{opacity:.7;margin:0 0 28px;font-size:clamp(16px,2vw,22px)}
  .code{font-size:clamp(42px,10vw,96px);letter-spacing:.14em;font-weight:700;
    background:#141c24;border:1px solid #2a5f9e;border-radius:20px;padding:28px 36px;margin:0 auto 24px}
  ol{text-align:left;margin:0 auto;max-width:28rem;font-size:clamp(15px,1.8vw,20px);line-height:1.55;opacity:.9}
  .status{margin-top:28px;opacity:.55;font-size:16px}
</style></head><body><main>
  <h1>${shop}</h1>
  <p class="sub">Pair this waiting board in Workshop OS</p>
  <div class="code">${code}</div>
  <ol>
    <li>Open <strong>Waiting board</strong> on a staff PC.</li>
    <li>Enter this code and tap <strong>Pair board</strong>.</li>
    <li>This screen unlocks with open-job wait times.</li>
  </ol>
  <p class="status" id="st">Waiting for pairing…</p>
</main>
<script>
async function tick(){
  try{
    const r = await fetch('/api/board/session',{credentials:'same-origin'});
    if(!r.ok) return;
    const j = await r.json();
    if(j.paired){ location.reload(); return; }
    document.getElementById('st').textContent = 'Waiting for pairing… code ' + (j.code||'');
  }catch(e){}
}
setInterval(tick, 3000);
tick();
</script></body></html>`;
}

type BoardHtmlJob = {
  number: string;
  status: string;
  device: string;
  tray: string | null;
  promisedOn: string | null;
  partsEta: string | null;
  partsEtaNote: string | null;
  waitLabel: string;
  statusUrl?: string | null;
};

export function waitingBoardHtml(board: {
  shopName: string;
  updatedAt: string;
  layout?: string;
  quietHours?: { active?: boolean; message?: string };
  jobs: BoardHtmlJob[];
}): string {
  const groups: Record<string, BoardHtmlJob[]> = {
    ready_for_pickup: [],
    in_repair: [],
    waiting_parts: [],
    other: [],
  };
  for (const job of board.jobs) {
    if (job.status === "ready_for_pickup") groups.ready_for_pickup!.push(job);
    else if (job.status === "in_repair" || job.status === "testing") groups.in_repair!.push(job);
    else if (job.status === "awaiting_parts") groups.waiting_parts!.push(job);
    else groups.other!.push(job);
  }
  const card = (j: BoardHtmlJob) => {
    const bits = [
      j.tray ? `Tray ${escapeBoardHtml(j.tray)}` : "",
      j.promisedOn ? `Promise ${escapeBoardHtml(j.promisedOn.slice(0, 10))}` : "",
      j.partsEta ? `Parts ${escapeBoardHtml(j.partsEta)}` : "",
    ].filter(Boolean);
    const qr = "statusUrl" in j && j.statusUrl
      ? `<div class="qr">Scan status · ${escapeBoardHtml(String(j.statusUrl).split("/").pop() || j.number)}</div>`
      : "";
    return `<li>
      <div class="row">
        <div class="job"><span class="num">${escapeBoardHtml(j.number)}</span><span class="dev">${escapeBoardHtml(j.device)}</span></div>
        <div class="wait">${escapeBoardHtml(j.waitLabel)}</div>
      </div>
      ${bits.length ? `<div class="eta">${bits.join(" · ")}</div>` : ""}
      ${j.partsEtaNote ? `<div class="note">${escapeBoardHtml(j.partsEtaNote)}</div>` : ""}
      ${qr}
    </li>`;
  };
  const section = (title: string, jobs: BoardHtmlJob[], tone: string) =>
    `<section class="${tone}"><h2>${title}<span class="count">${jobs.length}</span></h2><ul>${
      jobs.length ? jobs.map(card).join("") : "<li class=\"empty\">Nothing here</li>"
    }</ul></section>`;
  const updated = board.updatedAt.slice(11, 16);
  const shop = escapeBoardHtml(board.shopName);
  const layout = "layout" in board ? String((board as { layout?: string }).layout || "full") : "full";
  const quiet = "quietHours" in board ? (board as { quietHours?: { active?: boolean; message?: string } }).quietHours : null;
  const quietActive = Boolean(quiet?.active) || layout === "quiet";
  const layoutLabel = quietActive
    ? "Quiet hours · ready only"
    : layout === "pickup"
      ? "Pickup only"
      : layout === "bench"
        ? "Bench & parts"
        : "Full board";
  const quietBanner = quietActive
    ? `<div class="quiet">${escapeBoardHtml(quiet?.message || "Shop closed — pickups resume at opening.")}</div>`
    : "";
  return `<!doctype html><html><head><meta charset="utf-8"/><meta http-equiv="refresh" content="15"/>
<meta name="viewport" content="width=device-width,initial-scale=1"/>
<title>${shop} · Waiting board</title>
<style>
  html,body{height:100%;margin:0}
  body{font-family:"Segoe UI",system-ui,sans-serif;background:#0b1016;color:#f4f6f8;overflow:hidden${quietActive ? ";filter:saturate(.85) brightness(.92)" : ""}}
  header{display:flex;justify-content:space-between;align-items:flex-end;padding:28px 36px 18px;background:linear-gradient(180deg,#152029,#0b1016)}
  h1{margin:0;font-size:clamp(28px,4.5vw,56px);font-weight:650;letter-spacing:-.02em}
  .meta{opacity:.65;font-size:clamp(14px,1.6vw,22px)}
  .quiet{margin:0 28px 8px;padding:14px 18px;border-radius:14px;background:#1a1520;border:1px solid #5a3a6a;color:#e8d4f0;font-size:clamp(16px,1.8vw,24px)}
  main{display:grid;grid-template-columns:${quietActive || layout === "pickup" ? "1fr" : "repeat(4,minmax(0,1fr))"};gap:18px;padding:8px 28px 28px;height:calc(100vh - 110px);box-sizing:border-box}
  @media (max-width:1100px){main{grid-template-columns:1fr 1fr}}
  section{background:#141c24;border:1px solid #243040;border-radius:18px;padding:18px 18px 8px;overflow:auto;min-height:0}
  section.ready{border-color:#1f6f4a}
  section.bench{border-color:#2a5f9e}
  section.parts{border-color:#8a5a00}
  h2{margin:0 0 10px;font-size:clamp(16px,1.8vw,26px);display:flex;justify-content:space-between;align-items:center}
  .ready h2{color:#6ddea8}.bench h2{color:#7eb6ff}.parts h2{color:#f0c674}.other h2{color:#a9b4c0}
  .count{font-size:.8em;opacity:.7;background:#0b1016;border-radius:999px;padding:2px 10px}
  ul{list-style:none;margin:0;padding:0}
  li{padding:14px 4px;border-bottom:1px solid #243040}
  li:last-child{border:0}
  .row{display:flex;justify-content:space-between;gap:12px;align-items:baseline;flex-wrap:wrap}
  .job{display:flex;gap:12px;align-items:baseline;flex-wrap:wrap;font-size:clamp(16px,1.7vw,24px)}
  .num{font-weight:700}
  .dev{opacity:.9}
  .wait{font-weight:700;color:#9ed0ff;font-size:clamp(16px,1.8vw,26px);white-space:nowrap}
  .eta{margin-top:4px;opacity:.75;font-size:clamp(13px,1.4vw,18px)}
  .note{margin-top:2px;opacity:.65;font-size:clamp(12px,1.2vw,16px)}
  .qr{margin-top:4px;opacity:.55;font-size:clamp(11px,1.1vw,14px)}
  .empty{opacity:.45;font-size:18px;border:0}
</style></head><body>
<header>
  <div><h1>${shop}</h1><div class="meta">${layoutLabel} · wait times · no prices · auto-refresh</div></div>
  <div class="meta">Updated ${updated}</div>
</header>
${quietBanner}
<main>
${section("Ready for pickup", groups.ready_for_pickup!, "ready")}
${quietActive || layout === "pickup" ? "" : section("On the bench", groups.in_repair!, "bench")}
${quietActive || layout === "pickup" ? "" : section("Waiting on parts", groups.waiting_parts!, "parts")}
${layout === "full" && !quietActive ? section("In progress", groups.other!, "other") : ""}
</main></body></html>`;
}

function escapeBoardHtml(value: string): string {
  return value.replace(/[&<>"']/g, (c) => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" })[c] ?? c);
}

export async function listQuotesDeck(
  db: Db,
  statusFilter?: string,
  pagination?: { limit: number; offset: number },
) {
  const today = brisbaneToday();
  const limit = pagination?.limit ?? 200;
  const offset = pagination?.offset ?? 0;
  const rows = await many(
    db,
    `SELECT j.id AS job_id, j.number, j.status AS job_status, j.brand, j.model, j.fault, j.promised_on, j.parts_eta, j.next_action, j.created_at AS job_created,
            c.name AS customer_name, c.phone AS customer_phone,
            q.id AS quote_id, q.status AS quote_status, q.version, q.total_cents, q.expires_on, q.issued_at, q.created_at AS quote_created
     FROM jobs j
     JOIN customers c ON c.id = j.customer_id
     LEFT JOIN LATERAL (
       SELECT * FROM quotes qq WHERE qq.job_id = j.id AND qq.status <> 'superseded'
       ORDER BY CASE qq.status WHEN 'draft' THEN 0 WHEN 'issued' THEN 1 WHEN 'approved' THEN 2 WHEN 'declined' THEN 3 ELSE 4 END, qq.version DESC
       LIMIT 1
     ) q ON true
     WHERE j.status NOT IN ('collected','cancelled')
     ORDER BY
       CASE COALESCE(q.status,'none')
         WHEN 'issued' THEN 0
         WHEN 'draft' THEN 1
         WHEN 'approved' THEN 2
         ELSE 3
       END,
       j.updated_at DESC
     LIMIT $1 OFFSET $2`,
    [limit, offset],
  );
  const mapped = rows.map((row) => {
    const expiresOn = row.expires_on ? str(row.expires_on) : null;
    const quoteStatus = row.quote_status ? str(row.quote_status) : "none";
    const expired = quoteStatus === "issued" && !!expiresOn && expiresOn < today;
    return {
      jobId: str(row.job_id),
      number: str(row.number),
      jobStatus: str(row.job_status),
      customerName: str(row.customer_name),
      customerPhone: str(row.customer_phone ?? ""),
      device: `${str(row.brand)} ${str(row.model)}`.trim(),
      fault: str(row.fault ?? ""),
      quoteId: row.quote_id ? str(row.quote_id) : null,
      quoteStatus: expired ? "expired" : quoteStatus,
      version: row.version == null ? null : Number(row.version),
      totalCents: row.total_cents == null ? null : Number(row.total_cents),
      expiresOn,
      createdAt: row.quote_created ? str(row.quote_created) : row.job_created ? str(row.job_created) : null,
      issuedAt: row.issued_at ? str(row.issued_at) : null,
      promisedOn: row.promised_on ? str(row.promised_on) : null,
      partsEta: row.parts_eta ? str(row.parts_eta) : null,
      nextAction: str(row.next_action ?? ""),
    };
  });
  const filter = (statusFilter ?? "active").toLowerCase();
  const filtered =
    filter === "all"
      ? mapped
      : filter === "active" || filter === "attention"
        ? mapped.filter(
            (row) =>
              row.quoteStatus === "draft" ||
              row.quoteStatus === "issued" ||
              row.quoteStatus === "expired" ||
              row.jobStatus === "awaiting_approval" ||
              row.jobStatus === "diagnosing",
          )
        : filter === "awaiting" || filter === "awaiting_approval"
          ? mapped.filter((row) => row.quoteStatus === "issued" || row.jobStatus === "awaiting_approval")
          : filter === "accepted"
            ? mapped.filter((row) => row.quoteStatus === "approved")
            : mapped.filter((row) => row.quoteStatus === filter);
  return { quotes: filtered, limit, offset };
}

/** Duplicate an existing quote into a new draft ticket (customer + device + lines). */
export async function duplicateQuote(db: Db, actor: Actor, jobId: string) {
  const job = await one(db, `SELECT * FROM jobs WHERE id = $1 OR number = $1`, [jobId]);
  if (!job) throw new HttpError(404, "Job not found.");
  const customer = await one(db, `SELECT * FROM customers WHERE id = $1`, [str(job.customer_id)]);
  if (!customer) throw new HttpError(404, "Customer not found.");
  const { createSoftQuote } = await import("./counter-hub.js");
  const created = await createSoftQuote(db, actor, {
    customerId: str(customer.id),
    deviceType: str(job.device_type || "phone"),
    brand: str(job.brand),
    model: str(job.model),
    imei: job.imei ? str(job.imei) : undefined,
    serialNumber: job.serial_number ? str(job.serial_number) : undefined,
    fault: str(job.fault || "Duplicated quote"),
  });
  const oldQuote = await one(db, `SELECT * FROM quotes WHERE job_id = $1 ORDER BY version DESC LIMIT 1`, [str(job.id)]);
  if (oldQuote && created.quoteId) {
    const lines = await many(db, `SELECT * FROM quote_lines WHERE quote_id = $1 ORDER BY position`, [str(oldQuote.id)]);
    let total = 0;
    let position = 0;
    for (const line of lines) {
      position += 1;
      const unit = num(line.unit_cents);
      const qty = num(line.qty);
      total += unit * qty;
      await db.query(
        `INSERT INTO quote_lines(id, quote_id, position, kind, repair_task_id, part_id, sku, description, qty, unit_cents, cost_cents, gst_treatment)
         VALUES ($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,$12)`,
        [
          id(),
          created.quoteId,
          position,
          str(line.kind),
          line.repair_task_id ? str(line.repair_task_id) : null,
          line.part_id ? str(line.part_id) : null,
          line.sku ? str(line.sku) : null,
          str(line.description),
          qty,
          unit,
          line.cost_cents == null ? null : num(line.cost_cents),
          str(line.gst_treatment || "inclusive"),
        ],
      );
    }
    const pricing = await setting(db, "pricing", DEFAULT_PRICING);
    const gst = pricing.gstRegistered
      ? Math.round((total * pricing.gstRateBps) / (10000 + pricing.gstRateBps))
      : 0;
    await db.query(`UPDATE quotes SET total_cents = $2, gst_cents = $3 WHERE id = $1`, [created.quoteId, total, gst]);
  }
  await audit(db, actor.id, "quote.duplicate", "job", created.id, { from: str(job.id) });
  return created;
}

export async function trayMap(db: Db) {
  const rows = await many(
    db,
    `SELECT number, status, brand, model, tray, parts_eta, customer_id FROM jobs
     WHERE tray IS NOT NULL AND tray <> '' AND status NOT IN ('collected','cancelled')
     ORDER BY tray, number`,
  );
  return {
    trays: rows.map((row) => ({
      tray: str(row.tray),
      number: str(row.number),
      status: str(row.status),
      device: `${str(row.brand)} ${str(row.model)}`.trim(),
      partsEta: row.parts_eta ? str(row.parts_eta) : null,
    })),
  };
}

export async function uncollectedCalendar(db: Db, actor: Actor) {
  if (!can(actor.role, "reports.view")) throw new HttpError(403, "You do not have permission to do that.");
  const tasks = await many(
    db,
    `SELECT t.*, j.number, j.tray, j.status, j.brand, j.model, c.name AS customer_name, c.phone AS customer_phone
     FROM qld_tasks t
     JOIN jobs j ON j.id = t.job_id
     JOIN customers c ON c.id = j.customer_id
     ORDER BY t.review_on`,
  );
  return {
    reviews: tasks.map((row) => ({
      jobId: str(row.job_id),
      number: str(row.number),
      reviewOn: str(row.review_on),
      status: str(row.status),
      tray: row.tray ? str(row.tray) : null,
      customerName: str(row.customer_name),
      customerPhone: str(row.customer_phone),
      device: `${str(row.brand)} ${str(row.model)}`.trim(),
    })),
  };
}

export async function createWarrantyFromJob(db: Db, actor: Actor, jobId: string, issue: string) {
  const job = await one(db, `SELECT * FROM jobs WHERE id = $1 OR number = $1`, [jobId]);
  if (!job) throw new HttpError(404, "Job not found.");
  const invoice = await one(db, `SELECT id FROM invoices WHERE job_id = $1 ORDER BY created_at DESC LIMIT 1`, [str(job.id)]);
  const claimId = id();
  await db.query(
    `INSERT INTO warranty_claims(id, job_id, invoice_id, part_id, issue, assessment, resolution, created_at)
     VALUES ($1,$2,$3,NULL,$4,'','',$5)`,
    [claimId, str(job.id), invoice ? str(invoice.id) : null, issue.trim(), nowIso()],
  );
  await audit(db, actor.id, "warranty.create", "warranty", claimId, { fromJob: str(job.number) });
  await pushNotification(db, {
    kind: "warranty",
    title: `Warranty · ${str(job.number)}`,
    body: issue.trim(),
    href: `job:${str(job.id)}`,
  });
  return { id: claimId, invoiceId: invoice ? str(invoice.id) : null };
}

export async function readyBalanceText(db: Db, jobId: string): Promise<string> {
  try {
    const bundle = await jobBundle(db, jobId);
    if (!bundle) return "";
    const due = num(bundle.money.repairDueCents) + num(bundle.money.diagnosticDueCents);
    return due > 0 ? ` Balance owing ${formatAud(due)}.` : "";
  } catch {
    return "";
  }
}

export async function snapshotInbox(db: Db) {
  const ready = await many(
    db,
    `SELECT j.id, j.number, j.brand, j.model, c.name AS customer_name
     FROM jobs j JOIN customers c ON c.id = j.customer_id
     WHERE j.status = 'ready_for_pickup' ORDER BY j.updated_at DESC LIMIT 20`,
  );
  const low = await many(
    db,
    `SELECT id, sku, name, on_hand, reserved, reorder_point FROM parts
     WHERE active = 1 AND (on_hand - reserved) <= reorder_point ORDER BY name LIMIT 20`,
  );
  const walkIns = await many(db, `SELECT id, name, device, created_at FROM walk_ins WHERE status = 'waiting' ORDER BY created_at`);
  return {
    readyCount: ready.length,
    lowStockCount: low.length,
    walkInCount: walkIns.length,
    ready: ready.map((row) => ({
      id: str(row.id),
      number: str(row.number),
      device: `${str(row.brand)} ${str(row.model)}`.trim(),
      customerName: str(row.customer_name),
    })),
    lowStock: low.map((row) => ({
      id: str(row.id),
      sku: str(row.sku),
      name: str(row.name),
      available: num(row.on_hand) - num(row.reserved),
      reorderPoint: num(row.reorder_point),
    })),
    walkIns: walkIns.map((row) => ({
      id: str(row.id),
      name: str(row.name),
      device: str(row.device),
      createdAt: str(row.created_at),
    })),
  };
}
