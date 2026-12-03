import { can, formatAud, JOB_STATUS_LABEL, type JobStatus } from "@workshop/domain";
import { mkdir, writeFile, statfs } from "node:fs/promises";
import path from "node:path";
import type { Db } from "./db.js";
import { jobBundle, pricePart, type PartRow } from "./readmodel.js";
import {
  DEFAULT_PRICING,
  DEFAULT_SHOP,
  DEFAULT_SQUARE,
  HttpError,
  audit,
  brisbaneToday,
  id,
  many,
  nowIso,
  num,
  one,
  putSetting,
  randomToken,
  setting,
  sha256,
  str,
  type Actor,
} from "./util.js";
import { pushNotification } from "./shop-features.js";

export const DEFAULT_SMS_TEMPLATES = {
  quote: "{{shop}}: please review the quote for {{number}}.",
  parts_delay: "{{shop}}: update on {{number}} ({{device}}) — {{wait}}{{eta}}.",
  ready: "{{shop}}: your {{device}} is ready to collect. Quote {{number}}.{{balance}}",
  eta_update: "{{shop}}: ETA update for {{number}} ({{device}}) — {{wait}}{{eta}}.",
  checkin: "{{shop}}: we've checked in your {{device}} as {{number}}. We'll update you on the quote/repair.{{eta}}",
  pickup_nudge: "{{shop}}: friendly reminder — your {{device}} ({{number}}) is ready to collect.",
  parts_arrived: "{{shop}}: good news — parts for {{number}} ({{device}}) have arrived. We'll start work shortly.",
  uncollected_d3: "{{shop}}: friendly reminder — your {{device}} ({{number}}) is ready to collect.",
  uncollected_d7:
    "{{shop}}: your {{device}} ({{number}}) has been ready for a week. Please collect soon to avoid storage fees.",
  uncollected_d14:
    "{{shop}}: final notice — {{device}} ({{number}}) has been ready 14 days. Storage fees may apply; contact us today.",
};

export const DEFAULT_HANDOVER_SCRIPT = [
  "Confirm collector name matches the customer or authorised person",
  "Show unpaid balance and take payment if needed",
  "Confirm accessories returned (SIM, case, charger)",
  "State warranty days on parts and labour",
  "Ask them to check the device before leaving",
];

export const DEFAULT_SHIFT_OPEN = [
  "Count cash float",
  "Confirm Square Terminal is online",
  "Check Brother printer has labels",
  "Review overnight ready-for-pickup list",
  "Open waiting board on the TV if needed",
];

export const DEFAULT_SHIFT_CLOSE = [
  "Run cash-up and note Square vs cash",
  "Audit trays against open jobs",
  "Check uncollected reviews due this week",
  "Confirm backup completed today",
  "Lock the till and power down unused benches",
];

const FAULT_CHIPS = [
  "Screen",
  "Battery",
  "Charge port",
  "Camera",
  "Speaker",
  "Liquid",
  "No power",
  "Software",
  "Back glass",
  "Buttons",
  "Mic",
  "Overheating",
];

export async function ensureStandoutDefaults(db: Db) {
  const sms = await setting(db, "sms_templates", null as unknown as typeof DEFAULT_SMS_TEMPLATES | null);
  if (!sms) await putSetting(db, "sms_templates", DEFAULT_SMS_TEMPLATES);
  const chips = await setting(db, "fault_chips", null as unknown as string[] | null);
  if (!chips) await putSetting(db, "fault_chips", FAULT_CHIPS);
  const handover = await setting(db, "handover_script", null as unknown as string[] | null);
  if (!handover) await putSetting(db, "handover_script", DEFAULT_HANDOVER_SCRIPT);
  const open = await setting(db, "shift_open", null as unknown as string[] | null);
  if (!open) await putSetting(db, "shift_open", DEFAULT_SHIFT_OPEN);
  const close = await setting(db, "shift_close", null as unknown as string[] | null);
  if (!close) await putSetting(db, "shift_close", DEFAULT_SHIFT_CLOSE);

  const count = await one<{ n: number }>(db, `SELECT COUNT(*)::int AS n FROM model_knowledge`);
  if (num(count?.n) === 0) {
    const seeds = [
      {
        model: "iPhone 13",
        body: "Soft OLED often needs a frame kit. Mind True Tone after aftermarket panels. Battery adhesive is strong — heat first.",
        gotchas: "Do not force the charge port flex. Check Face ID after screen work.",
        torque: "Pentalobe 0.8 · Y000 · Tri-point",
      },
      {
        model: "iPhone 14",
        body: "Screen service packs vary by region. Always test Face ID and True Tone before handover.",
        gotchas: "Crash detection / satellite antennas sit near the frame — careful prying.",
        torque: "Pentalobe 0.8 · Y000",
      },
      {
        model: "Samsung S21",
        body: "Back glass and frame kits are common. UDC camera is fragile — avoid pressure on the display centre.",
        gotchas: "Fingerprint calibration may be needed after OLED swap.",
        torque: "Phillips #00",
      },
    ];
    for (const seed of seeds) {
      await db.query(
        `INSERT INTO model_knowledge(id, device_model, body, gotchas, torque_notes, updated_at) VALUES ($1,$2,$3,$4,$5,$6)`,
        [id(), seed.model, seed.body, seed.gotchas, seed.torque, nowIso()],
      );
    }
  }
}

export async function whosNext(db: Db) {
  const walkIn = await one(
    db,
    `SELECT id, name, phone, device, note, created_at FROM walk_ins WHERE status = 'waiting' ORDER BY created_at LIMIT 1`,
  );
  const ready = await one(
    db,
    `SELECT j.id, j.number, j.brand, j.model, j.tray, c.name AS customer_name, c.phone AS customer_phone
     FROM jobs j JOIN customers c ON c.id = j.customer_id
     WHERE j.status = 'ready_for_pickup' ORDER BY j.updated_at LIMIT 1`,
  );
  return {
    walkIn: walkIn
      ? {
          id: str(walkIn.id),
          name: str(walkIn.name),
          phone: str(walkIn.phone),
          device: str(walkIn.device),
          note: str(walkIn.note),
          createdAt: str(walkIn.created_at),
        }
      : null,
    ready: ready
      ? {
          id: str(ready.id),
          number: str(ready.number),
          device: `${str(ready.brand)} ${str(ready.model)}`.trim(),
          tray: ready.tray ? str(ready.tray) : null,
          customerName: str(ready.customer_name),
          customerPhone: str(ready.customer_phone),
        }
      : null,
  };
}

export async function promiseLoad(db: Db, date: string) {
  const open = await many(
    db,
    `SELECT id, number, brand, model, status, promised_on, estimate_minutes
     FROM jobs
     WHERE promised_on = $1 AND status NOT IN ('collected','cancelled')
     ORDER BY number`,
    [date],
  );
  const minutes = open.reduce((sum, row) => sum + num(row.estimate_minutes), 0);
  const softCap = 480;
  return {
    date,
    jobCount: open.length,
    estimateMinutes: minutes,
    softCapMinutes: softCap,
    overloaded: minutes >= softCap || open.length >= 12,
    warning:
      minutes >= softCap || open.length >= 12
        ? `Bench looks full on ${date}: ${open.length} jobs · ~${Math.round(minutes / 60)}h promised.`
        : null,
    jobs: open.map((row) => ({
      id: str(row.id),
      number: str(row.number),
      device: `${str(row.brand)} ${str(row.model)}`.trim(),
      status: str(row.status),
      estimateMinutes: num(row.estimate_minutes),
    })),
  };
}

/** Parse IMEI-ish or model sticker text into intake fields. */
export function parseIntakeScan(raw: string) {
  const text = raw.trim();
  const digits = text.replace(/\D/g, "");
  const imei = digits.length >= 15 ? digits.slice(0, 15) : digits.length === 15 ? digits : "";
  let brand = "";
  let model = text;
  const lower = text.toLowerCase();
  if (lower.includes("iphone") || lower.startsWith("ip")) {
    brand = "Apple";
    const m = text.match(/iPhone\s*[\w\s+]*/i);
    model = m ? m[0]!.trim() : "iPhone";
  } else if (lower.includes("samsung") || /\bs2[0-9]\b/i.test(text) || /\bgalaxy\b/i.test(text)) {
    brand = "Samsung";
    const m = text.match(/(Galaxy|SM-)[\w\s-]*/i);
    model = m ? m[0]!.trim() : text;
  } else if (lower.includes("pixel")) {
    brand = "Google";
    const m = text.match(/Pixel\s*[\w\s]*/i);
    model = m ? m[0]!.trim() : "Pixel";
  } else if (imei && !/[a-z]/i.test(text)) {
    brand = "";
    model = "";
  }
  return {
    imei: imei || null,
    brand: brand || null,
    model: model && model !== text || brand ? model : model || null,
    raw: text,
    faultChips: FAULT_CHIPS,
  };
}

export async function lookupIntake(db: Db, raw: string) {
  const parsed = parseIntakeScan(raw);
  const chips = await setting(db, "fault_chips", FAULT_CHIPS);
  parsed.faultChips = Array.isArray(chips) && chips.length ? chips : FAULT_CHIPS;
  let customer: { id: string; name: string; phone: string } | null = null;
  if (parsed.imei) {
    const job = await one(
      db,
      `SELECT c.id, c.name, c.phone FROM jobs j JOIN customers c ON c.id = j.customer_id
       WHERE j.imei = $1 ORDER BY j.created_at DESC LIMIT 1`,
      [parsed.imei],
    );
    if (job) customer = { id: str(job.id), name: str(job.name), phone: str(job.phone) };
  }
  const knowledge = parsed.model
    ? await one(db, `SELECT * FROM model_knowledge WHERE lower(device_model) = lower($1) LIMIT 1`, [parsed.model])
    : null;
  return { ...parsed, customer, knowledge };
}

export async function createStatusLink(db: Db, actor: Actor, jobId: string, baseUrl: string) {
  const job = await one(db, `SELECT * FROM jobs WHERE id = $1 OR number = $1`, [jobId]);
  if (!job) throw new HttpError(404, "Job not found.");
  const token = randomToken();
  const linkId = id();
  const expires = new Date(Date.now() + 30 * 86400000).toISOString();
  await db.query(
    `INSERT INTO status_links(id, job_id, token, created_at, expires_at, created_by) VALUES ($1,$2,$3,$4,$5,$6)`,
    [linkId, str(job.id), token, nowIso(), expires, actor.id],
  );
  await audit(db, actor.id, "status_link.create", "job", str(job.id), {});
  const url = `${baseUrl.replace(/\/$/, "")}/s/${token}`;
  return { id: linkId, url, token, expiresAt: expires };
}

export async function statusSnapshot(db: Db, token: string) {
  const link = await one(db, `SELECT * FROM status_links WHERE token = $1`, [token]);
  if (!link) return null;
  if (str(link.expires_at) < nowIso()) return { state: "expired" as const };
  const bundle = await jobBundle(db, str(link.job_id));
  if (!bundle) return { state: "missing" as const };
  const status = str(bundle.job.status) as JobStatus;
  const photos = (bundle.attachments ?? []).filter((row) => {
    const kind = str(row.kind);
    return kind === "intake" || kind === "ready" || kind === "photo";
  });
  return {
    state: "open" as const,
    shopName: str(bundle.shop.name),
    jobNumber: str(bundle.job.number),
    device: `${str(bundle.job.brand)} ${str(bundle.job.model)}`.trim(),
    status,
    statusLabel: JOB_STATUS_LABEL[status] ?? status,
    nextAction: str(bundle.job.next_action),
    partsEta: bundle.job.parts_eta ? str(bundle.job.parts_eta) : null,
    partsEtaNote: bundle.job.parts_eta_note ? str(bundle.job.parts_eta_note) : null,
    promisedOn: bundle.job.promised_on ? str(bundle.job.promised_on) : null,
    photos: photos.map((row) => ({
      id: str(row.id),
      kind: str(row.kind),
      filename: str(row.filename),
    })),
  };
}

export function statusPageHtml(snap: Awaited<ReturnType<typeof statusSnapshot>> | { state: "missing" }): string {
  if (!snap || snap.state !== "open") {
    const msg = snap && "state" in snap && snap.state === "expired" ? "This status link has expired. Ask the shop for a new one." : "This link is not valid.";
    return `<!doctype html><html><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>Repair status</title>
<style>body{font-family:Segoe UI,sans-serif;background:#f4f6f8;color:#1c2430;padding:32px}</style></head><body><h1>${msg}</h1></body></html>`;
  }
  const photos = snap.photos
    .map((p) => `<figure><img src="/api/public-attachments/${p.id}" alt="${p.kind}"/><figcaption>${p.kind}</figcaption></figure>`)
    .join("");
  return `<!doctype html><html><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><meta http-equiv="refresh" content="60"/>
<title>${snap.shopName} · ${snap.jobNumber}</title>
<style>
body{margin:0;font-family:Segoe UI,system-ui,sans-serif;background:#0f141a;color:#f4f6f8}
main{max-width:40rem;margin:auto;padding:28px 18px 48px}
.badge{display:inline-block;background:#1f6feb;padding:6px 12px;border-radius:999px;font-size:.9rem}
h1{font-size:1.8rem;margin:.6rem 0}
.card{background:#182029;border-radius:14px;padding:16px;margin:14px 0}
figure{margin:0 0 12px;background:#11171e;border-radius:12px;overflow:hidden}
img{width:100%;display:block;max-height:280px;object-fit:cover}
figcaption{padding:8px 12px;opacity:.7;font-size:.85rem;text-transform:capitalize}
</style></head><body><main>
<p>${snap.shopName}</p>
<span class="badge">${snap.statusLabel}</span>
<h1>${snap.jobNumber}</h1>
<p>${snap.device}</p>
<div class="card">
<p><strong>Next step</strong><br>${snap.nextAction || "In progress at the workshop"}</p>
${snap.partsEta ? `<p><strong>Parts ETA</strong><br>${snap.partsEta}${snap.partsEtaNote ? ` · ${snap.partsEtaNote}` : ""}</p>` : ""}
${snap.promisedOn ? `<p><strong>Promised</strong><br>${snap.promisedOn}</p>` : ""}
</div>
${photos ? `<h2>Photos</h2>${photos}` : ""}
<p style="opacity:.6;font-size:.85rem">Updates every minute. This page never shows prices or payments.</p>
</main></body></html>`;
}

export async function getKnowledge(db: Db, model: string) {
  const row = await one(db, `SELECT * FROM model_knowledge WHERE lower(device_model) = lower($1) LIMIT 1`, [model]);
  return {
    knowledge: row
      ? {
          id: str(row.id),
          deviceModel: str(row.device_model),
          body: str(row.body),
          gotchas: str(row.gotchas),
          torqueNotes: str(row.torque_notes),
        }
      : null,
    faultChips: FAULT_CHIPS,
  };
}

export async function saveKnowledge(
  db: Db,
  actor: Actor,
  input: { deviceModel: string; body: string; gotchas?: string; torqueNotes?: string },
) {
  if (!can(actor.role, "users.manage") && !can(actor.role, "pricing.manage")) {
    throw new HttpError(403, "You do not have permission to do that.");
  }
  const existing = await one(db, `SELECT id FROM model_knowledge WHERE lower(device_model) = lower($1)`, [input.deviceModel]);
  if (existing) {
    await db.query(
      `UPDATE model_knowledge SET body = $2, gotchas = $3, torque_notes = $4, updated_at = $5 WHERE id = $1`,
      [str(existing.id), input.body, input.gotchas ?? "", input.torqueNotes ?? "", nowIso()],
    );
    return { id: str(existing.id) };
  }
  const kid = id();
  await db.query(
    `INSERT INTO model_knowledge(id, device_model, body, gotchas, torque_notes, updated_at) VALUES ($1,$2,$3,$4,$5,$6)`,
    [kid, input.deviceModel, input.body, input.gotchas ?? "", input.torqueNotes ?? "", nowIso()],
  );
  return { id: kid };
}

export async function partConflicts(db: Db, partId: string, model?: string) {
  const part = await one(db, `SELECT * FROM parts WHERE id = $1 OR sku = $1 OR barcode = $1`, [partId]);
  if (!part) throw new HttpError(404, "Part not found.");
  const name = str(part.name).toLowerCase();
  const warnings: string[] = [];
  if (/oled|screen|display/.test(name) && !/frame/.test(name)) {
    warnings.push("This OLED/screen often needs a matching frame kit — confirm before reserving.");
  }
  if (/battery/.test(name)) {
    warnings.push("Have adhesive strips and a proper battery tool ready before opening.");
  }
  if (/charge|dock|usb/.test(name)) {
    warnings.push("Charge-port jobs can disturb nearby mics and signal antennas — plan a full function test.");
  }
  if (model && str(part.models) && !str(part.models).toLowerCase().includes(model.toLowerCase().split(" ")[0] ?? "")) {
    warnings.push(`Part models field (${str(part.models)}) may not match ${model}.`);
  }
  const kit = /oled|screen|display/.test(name)
    ? await many(
        db,
        `SELECT id, sku, name FROM parts WHERE active = 1 AND (lower(name) LIKE '%frame%' OR lower(sku) LIKE '%frame%')
         AND ($1 = '' OR lower(models) LIKE lower($2)) LIMIT 5`,
        [model ?? "", model ? `%${model}%` : "%"],
      )
    : [];
  return {
    part: { id: str(part.id), sku: str(part.sku), name: str(part.name) },
    warnings,
    suggestedKits: kit.map((row) => ({ id: str(row.id), sku: str(row.sku), name: str(row.name) })),
  };
}

export async function enrichJobMoney(db: Db, jobId: string) {
  const bundle = await jobBundle(db, jobId);
  if (!bundle) throw new HttpError(404, "Job not found.");
  const lines = bundle.quote?.lines ?? [];
  const partCost = lines.filter((l) => l.kind === "part" || l.kind === "consumable").reduce((s, l) => s + (l.costCents ?? 0) * l.qty, 0);
  const partSell = lines.filter((l) => l.kind === "part" || l.kind === "consumable").reduce((s, l) => s + l.unitCents * l.qty, 0);
  const labour = lines.filter((l) => l.kind === "labour").reduce((s, l) => s + l.unitCents * l.qty, 0);
  const contribution = partSell + labour - partCost;
  return {
    partCostCents: partCost,
    partSellCents: partSell,
    labourCents: labour,
    contributionCents: contribution,
    explanation: explainQuoteLines(lines, partCost, partSell, labour),
  };
}

export function explainQuoteLines(
  lines: { description: string; kind: string; qty: number; unitCents: number; costCents?: number | null }[],
  partCost: number,
  partSell: number,
  labour: number,
) {
  const bits: string[] = [];
  for (const line of lines) {
    if (line.kind === "part" || line.kind === "consumable") {
      const cost = (line.costCents ?? 0) * line.qty;
      const sell = line.unitCents * line.qty;
      bits.push(`${line.description}: sells ${formatAud(sell)} (parts cost ${formatAud(cost)}).`);
    } else if (line.kind === "labour") {
      bits.push(`${line.description}: labour ${formatAud(line.unitCents * line.qty)} (not a parts cost).`);
    } else if (line.kind === "discount") {
      bits.push(`${line.description}: discount ${formatAud(line.unitCents * line.qty)}.`);
    }
  }
  bits.push(
    `Contribution margin on this quote is about ${formatAud(partSell + labour - partCost)} (sell ${formatAud(partSell + labour)} minus part cost ${formatAud(partCost)}). Labour is revenue, not a deducted cost.`,
  );
  return bits;
}

export async function reissueQuote(db: Db, actor: Actor, jobId: string) {
  const job = await one(db, `SELECT * FROM jobs WHERE id = $1 OR number = $1`, [jobId]);
  if (!job) throw new HttpError(404, "Job not found.");
  const old = await one(db, `SELECT * FROM quotes WHERE job_id = $1 ORDER BY version DESC LIMIT 1`, [str(job.id)]);
  if (!old) throw new HttpError(409, "There is no quote to reissue.");
  const oldLines = await many(db, `SELECT * FROM quote_lines WHERE quote_id = $1 ORDER BY position`, [str(old.id)]);
  const pricing = await setting(db, "pricing", DEFAULT_PRICING);
  const document = await setting(db, "quote_document", { validityDays: 14 });
  const validityDays = Math.max(1, Math.min(90, Number(document.validityDays) || 14));
  return db.tx(async (tx) => {
    const version = num(old.version) + 1;
    const quoteId = id();
    const at = nowIso();
    const expires = new Date(Date.now() + validityDays * 86400000).toISOString().slice(0, 10);
    let position = 0;
    let total = 0;
    const refreshed = [];
    for (const line of oldLines) {
      position += 1;
      let unit = num(line.unit_cents);
      let cost = line.cost_cents == null ? null : num(line.cost_cents);
      if (line.part_id) {
        const part = await one(tx, `SELECT * FROM parts WHERE id = $1`, [str(line.part_id)]);
        if (part) {
          const priced = await pricePart(tx, part as unknown as PartRow);
          unit = priced.sellCents;
          cost = num(part.cost_cents);
        }
      }
      await tx.query(
        `INSERT INTO quote_lines(id, quote_id, position, kind, repair_task_id, part_id, sku, description, qty, unit_cents, cost_cents, gst_treatment)
         VALUES ($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,$12)`,
        [
          id(),
          quoteId,
          position,
          str(line.kind),
          line.repair_task_id ? str(line.repair_task_id) : null,
          line.part_id ? str(line.part_id) : null,
          line.sku ? str(line.sku) : null,
          str(line.description),
          num(line.qty),
          unit,
          cost,
          str(line.gst_treatment),
        ],
      );
      total += unit * num(line.qty);
      refreshed.push({ description: str(line.description), unitCents: unit, qty: num(line.qty) });
    }
    const gst = pricing.gstRegistered ? Math.round((total * pricing.gstRateBps) / (10000 + pricing.gstRateBps)) : 0;
    await tx.query(
      `INSERT INTO quotes(id, job_id, version, status, total_cents, gst_cents, created_at, expires_on) VALUES ($1,$2,$3,'draft',$4,$5,$6,$7)`,
      [quoteId, str(job.id), version, total, gst, at, expires],
    );
    await tx.query(`UPDATE quotes SET status = 'superseded' WHERE id = $1 AND status IN ('draft','issued')`, [str(old.id)]);
    await audit(tx, actor.id, "quote.reissue", "quote", quoteId, { from: str(old.id), version });
    try {
      const { markApprovalRequiredIfChanged } = await import("./techbench-nq.js");
      await markApprovalRequiredIfChanged(tx, str(job.id), quoteId);
    } catch {
      /* optional on older schemas */
    }
    return { id: quoteId, version, totalCents: total, expiresOn: expires, lines: refreshed };
  });
}

export async function cashDrift(db: Db, actor: Actor, day = brisbaneToday()) {
  if (!can(actor.role, "reports.view") && !can(actor.role, "payments.take")) {
    throw new HttpError(403, "You do not have permission to do that.");
  }
  const start = `${day}T00:00:00.000+10:00`;
  const end = `${day}T23:59:59.999+10:00`;
  const rows = await many(
    db,
    `SELECT method, SUM(amount_cents)::int AS total FROM payments
     WHERE created_at >= $1 AND created_at <= $2 AND status = 'confirmed'
     GROUP BY method`,
    [start, end],
  );
  const byMethod: Record<string, number> = {};
  for (const row of rows) byMethod[str(row.method) || "other"] = num(row.total);
  const cash = byMethod.cash ?? 0;
  const square = (byMethod.square ?? 0) + (byMethod.card ?? 0) + (byMethod.terminal ?? 0);
  const total = Object.values(byMethod).reduce((a, b) => a + b, 0);
  const drift = Math.abs(cash - square);
  const alert =
    total > 0 && cash > 0 && square > 0 && drift > Math.max(5000, Math.round(total * 0.35))
      ? `Cash ${formatAud(cash)} and card/Square ${formatAud(square)} look far apart today — check the till.`
      : null;
  return { day, byMethod, cashCents: cash, squareCents: square, totalCents: total, alert };
}

export async function healthDetail(db: Db, dataDir: string) {
  const shop = await setting(db, "shop", DEFAULT_SHOP);
  const square = await setting(db, "square", DEFAULT_SQUARE);
  const backup = await one(db, `SELECT * FROM backups ORDER BY created_at DESC LIMIT 1`);
  let diskFreeBytes: number | null = null;
  try {
    const fsStat = await statfs(dataDir);
    diskFreeBytes = Number(fsStat.bavail) * Number(fsStat.bsize);
  } catch {
    diskFreeBytes = null;
  }
  const { getSmsIntegration, getImeiIntegration } = await import("./integrations.js");
  const sms = await getSmsIntegration(db);
  const imei = await getImeiIntegration(db);
  const smsConfigured = Boolean(sms.apiKey && (sms.provider === "twilio" ? sms.accountSid : sms.apiUrl));
  const imeiConfigured = Boolean(imei.apiKey && imei.apiUrl);
  const squareMode = process.env.SQUARE_ACCESS_TOKEN
    ? process.env.SQUARE_ENV === "production"
      ? "production"
      : "sandbox-token"
    : "sandbox";
  const backupAgeHours = backup ? Math.round((Date.now() - Date.parse(str(backup.created_at))) / 3600000) : null;
  return {
    shopName: shop.name,
    time: nowIso(),
    zone: "Australia/Brisbane",
    smsConfigured,
    smsStatus: smsConfigured
      ? `provider configured (${sms.provider})`
      : "simulated (add SMS keys in Settings → Integrations)",
    imeiConfigured,
    imeiStatus: imeiConfigured
      ? "IMEI lookup configured"
      : "IMEI lookup off (add keys in Settings → Integrations)",
    squareMode,
    squareVerified: Boolean(square.accountVerifiedAt),
    terminalTested: Boolean(square.terminalTestedAt),
    lastBackupAt: backup ? str(backup.created_at) : null,
    lastBackupAgeHours: backupAgeHours,
    backupStale: backupAgeHours == null || backupAgeHours > 36,
    diskFreeBytes,
    printQueueDepth: num((await one<{ n: number }>(db, `SELECT COUNT(*)::int AS n FROM print_queue WHERE status = 'queued'`))?.n),
  };
}

export async function exportFailover(db: Db, actor: Actor, dir: string) {
  if (!can(actor.role, "backup.manage")) throw new HttpError(403, "You do not have permission to do that.");
  const tables = [
    "users",
    "customers",
    "jobs",
    "job_events",
    "job_notes",
    "quotes",
    "quote_lines",
    "invoices",
    "invoice_lines",
    "payments",
    "parts",
    "reservations",
    "walk_ins",
    "trade_ins",
    "model_knowledge",
    "settings",
  ];
  const dump: Record<string, unknown[]> = { meta: [{ exportedAt: nowIso(), purpose: "second-pc-failover" }] as unknown as unknown[] };
  for (const table of tables) dump[table] = await many(db, `SELECT * FROM ${table}`);
  const body = JSON.stringify(dump);
  await mkdir(dir, { recursive: true });
  const fileId = id();
  const filePath = path.join(dir, `failover-${fileId}.json`);
  await writeFile(filePath, body);
  await audit(db, actor.id, "failover.export", "backup", fileId, { bytes: Buffer.byteLength(body) });
  return { id: fileId, path: filePath, bytes: Buffer.byteLength(body), sha256: sha256(body) };
}

export async function enqueuePrint(
  db: Db,
  actor: Actor,
  input: { kind: string; jobId?: string; path: string; label: string },
) {
  const printId = id();
  await db.query(
    `INSERT INTO print_queue(id, kind, job_id, path, label, status, attempts, created_at, created_by)
     VALUES ($1,$2,$3,$4,$5,'queued',0,$6,$7)`,
    [printId, input.kind, input.jobId ?? null, input.path, input.label, nowIso(), actor.id],
  );
  return { id: printId };
}

export async function listPrintQueue(db: Db) {
  return {
    items: await many(db, `SELECT * FROM print_queue WHERE status IN ('queued','failed') ORDER BY created_at`),
  };
}

export async function markPrint(db: Db, printId: string, status: "done" | "failed" | "queued" | "cancelled") {
  const bump = status === "queued" ? 0 : 1;
  await db.query(`UPDATE print_queue SET status = $2, attempts = attempts + $3, last_error = $4 WHERE id = $1`, [
    printId,
    status,
    bump,
    status === "failed" ? "Printer did not accept the job" : status === "cancelled" ? "Cancelled from Print center" : null,
  ]);
  return { ok: true };
}

/** Cancel every queued/failed print so the Windows client stops retrying a backlog. */
export async function clearPendingPrints(db: Db, actor: Actor) {
  const before = await one<{ n: number }>(
    db,
    `SELECT COUNT(*)::int AS n FROM print_queue WHERE status IN ('queued','failed')`,
  );
  await db.query(
    `UPDATE print_queue SET status = 'cancelled', last_error = 'Cleared pending queue' WHERE status IN ('queued','failed')`,
  );
  await audit(db, actor.id, "print.clear", "print_queue", "pending", { cleared: num(before?.n) });
  return { ok: true, cleared: num(before?.n) };
}

export async function getSmsTemplates(db: Db) {
  return setting(db, "sms_templates", DEFAULT_SMS_TEMPLATES);
}

export async function saveSmsTemplates(db: Db, actor: Actor, templates: typeof DEFAULT_SMS_TEMPLATES) {
  if (!can(actor.role, "terms.publish") && !can(actor.role, "users.manage")) {
    throw new HttpError(403, "You do not have permission to do that.");
  }
  await putSetting(db, "sms_templates", templates);
  await audit(db, actor.id, "sms_templates.update", "settings", "sms_templates", {});
  return { ok: true };
}

export async function renderSmsTemplate(
  db: Db,
  template: keyof typeof DEFAULT_SMS_TEMPLATES | string,
  vars: { shop: string; number: string; device: string; eta?: string; balance?: string; wait?: string },
) {
  const templates = await getSmsTemplates(db);
  const raw =
    (templates as Record<string, string>)[template] ??
    (DEFAULT_SMS_TEMPLATES as Record<string, string>)[template] ??
    DEFAULT_SMS_TEMPLATES.ready;
  const etaBit =
    template === "checkin" && vars.eta
      ? ` Promise ${vars.eta}.`
      : vars.eta
        ? ` (ETA ${vars.eta})`
        : "";
  return raw
    .replaceAll("{{shop}}", vars.shop)
    .replaceAll("{{number}}", vars.number)
    .replaceAll("{{device}}", vars.device)
    .replaceAll("{{wait}}", vars.wait ?? "")
    .replaceAll("{{eta}}", etaBit)
    .replaceAll("{{balance}}", vars.balance ?? "");
}

export async function getHandoverScript(db: Db) {
  return { steps: await setting(db, "handover_script", DEFAULT_HANDOVER_SCRIPT) };
}

export async function shiftChecklist(db: Db, kind: "open" | "close") {
  const key = kind === "open" ? "shift_open" : "shift_close";
  const defaults = kind === "open" ? DEFAULT_SHIFT_OPEN : DEFAULT_SHIFT_CLOSE;
  return { kind, steps: await setting(db, key, defaults) };
}

export async function completeShift(
  db: Db,
  actor: Actor,
  kind: "open" | "close",
  checked: string[],
  note?: string,
) {
  const shiftId = id();
  await db.query(
    `INSERT INTO shift_logs(id, kind, actor_id, checked_json, note, at) VALUES ($1,$2,$3,$4,$5,$6)`,
    [shiftId, kind, actor.id, JSON.stringify(checked), note ?? "", nowIso()],
  );
  await pushNotification(db, {
    kind: "shift",
    title: kind === "open" ? "Shift opened" : "Shift closed",
    body: `${actor.name} · ${checked.length} checks`,
    href: "shift",
  });
  return { id: shiftId };
}

export async function latestShift(db: Db) {
  const open = await one(db, `SELECT * FROM shift_logs WHERE kind = 'open' ORDER BY at DESC LIMIT 1`);
  const close = await one(db, `SELECT * FROM shift_logs WHERE kind = 'close' ORDER BY at DESC LIMIT 1`);
  return {
    lastOpenAt: open ? str(open.at) : null,
    lastCloseAt: close ? str(close.at) : null,
  };
}

export async function publicAttachmentMeta(db: Db, attachmentId: string) {
  const row = await one(db, `SELECT * FROM attachments WHERE id = $1`, [attachmentId]);
  if (!row) return null;
  const kind = str(row.kind);
  if (!["intake", "ready", "photo"].includes(kind)) return null;
  return row;
}
