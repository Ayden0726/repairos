/**
 * Restricted customer-facing display for counter tablets / secondary screens.
 * Shows quote review, totals, payment status, and terms/signature only —
 * never staff UI, wholesale costs, other customers, or admin controls.
 * Sessions are short-lived and cleared when finished or expired.
 */
import {
  DATA_LOSS_NOTICE,
  JOB_STATUS_LABEL,
  REFURBISHED_GOODS_NOTICE,
  formatAud,
  type JobStatus,
} from "@workshop/domain";
import type { Db } from "./db.js";
import { approveQuote, declineQuote, saveSignature } from "./commands.js";
import {
  DEFAULT_SHOP,
  HttpError,
  audit,
  id,
  many,
  nowIso,
  num,
  one,
  randomToken,
  setting,
  str,
  type Actor,
} from "./util.js";

const DISPLAY_TTL_MS = 15 * 60 * 1000;
const PAID_STATUSES = new Set(["confirmed", "captured", "succeeded", "paid", "completed"]);

export async function ensureCustomerDisplaySchema(db: Db) {
  await db.exec(`CREATE TABLE IF NOT EXISTS customer_displays (
    id TEXT PRIMARY KEY,
    job_id TEXT NOT NULL,
    token TEXT NOT NULL UNIQUE,
    created_at TEXT NOT NULL,
    expires_at TEXT NOT NULL,
    created_by TEXT,
    cleared_at TEXT,
    signed_at TEXT
  )`);
  await db.exec(`CREATE INDEX IF NOT EXISTS customer_displays_job_idx ON customer_displays(job_id)`);
}

function customerBaseUrl(baseUrl: string) {
  return (process.env.CUSTOMER_BASE_URL ?? baseUrl).replace(/\/$/, "");
}

/** Staff opens a short-lived customer display for one job. Prior open sessions for that job are cleared. */
export async function createCustomerDisplay(db: Db, actor: Actor, jobId: string, baseUrl: string) {
  await ensureCustomerDisplaySchema(db);
  const job = await one(db, `SELECT * FROM jobs WHERE id = $1 OR number = $1`, [jobId]);
  if (!job) throw new HttpError(404, "Job not found.");
  const at = nowIso();
  await db.query(
    `UPDATE customer_displays SET cleared_at = $2 WHERE job_id = $1 AND cleared_at IS NULL AND signed_at IS NULL`,
    [str(job.id), at],
  );
  const token = randomToken();
  const expires = new Date(Date.now() + DISPLAY_TTL_MS).toISOString();
  const displayId = id();
  await db.query(
    `INSERT INTO customer_displays(id, job_id, token, created_at, expires_at, created_by)
     VALUES ($1,$2,$3,$4,$5,$6)`,
    [displayId, str(job.id), token, at, expires, actor.id],
  );
  const url = `${customerBaseUrl(baseUrl)}/d/${token}`;
  await audit(db, actor.id, "customer_display.create", "job", str(job.id), { displayId, expiresAt: expires });
  return {
    id: displayId,
    url,
    token,
    expiresAt: expires,
    ttlSeconds: Math.floor(DISPLAY_TTL_MS / 1000),
  };
}

/** Staff clears the active customer display for a job (hand the tablet back). */
export async function clearCustomerDisplayForJob(db: Db, actor: Actor, jobId: string) {
  await ensureCustomerDisplaySchema(db);
  const job = await one(db, `SELECT id FROM jobs WHERE id = $1 OR number = $1`, [jobId]);
  if (!job) throw new HttpError(404, "Job not found.");
  const at = nowIso();
  const open = await many(
    db,
    `SELECT id FROM customer_displays WHERE job_id = $1 AND cleared_at IS NULL AND signed_at IS NULL AND expires_at >= $2`,
    [str(job.id), at],
  );
  await db.query(
    `UPDATE customer_displays SET cleared_at = $2 WHERE job_id = $1 AND cleared_at IS NULL AND signed_at IS NULL`,
    [str(job.id), at],
  );
  await audit(db, actor.id, "customer_display.clear", "job", str(job.id), { count: open.length });
  return { ok: true, cleared: open.length };
}

async function loadDisplayRow(db: Db, token: string) {
  await ensureCustomerDisplaySchema(db);
  return one(db, `SELECT * FROM customer_displays WHERE token = $1`, [token]);
}

export async function displaySnapshot(db: Db, token: string) {
  const row = await loadDisplayRow(db, token);
  if (!row) return { state: "missing" as const };
  if (row.cleared_at) return { state: "cleared" as const };
  if (row.signed_at) return { state: "done" as const };
  if (str(row.expires_at) < nowIso()) return { state: "expired" as const };

  const job = await one(db, `SELECT * FROM jobs WHERE id = $1`, [str(row.job_id)]);
  if (!job) return { state: "missing" as const };
  const customer = await one(db, `SELECT name FROM customers WHERE id = $1`, [str(job.customer_id)]);
  const shop = await setting(db, "shop", DEFAULT_SHOP);

  const quote = await one(
    db,
    `SELECT * FROM quotes WHERE job_id = $1 AND status IN ('issued','approved','draft') ORDER BY
       CASE status WHEN 'issued' THEN 0 WHEN 'approved' THEN 1 ELSE 2 END, version DESC LIMIT 1`,
    [str(job.id)],
  );
  const lines = quote
    ? await many(db, `SELECT description, qty, unit_cents, kind FROM quote_lines WHERE quote_id = $1 ORDER BY position`, [
        str(quote.id),
      ])
    : [];

  const payments = await many(
    db,
    `SELECT kind, amount_cents, method, status, created_at FROM payments WHERE job_id = $1 ORDER BY created_at`,
    [str(job.id)],
  );
  const paidCents = payments
    .filter((p) => PAID_STATUSES.has(str(p.status)))
    .reduce((sum, p) => sum + num(p.amount_cents), 0);
  const pendingCents = payments
    .filter((p) => str(p.status) === "pending")
    .reduce((sum, p) => sum + num(p.amount_cents), 0);
  const totalCents = quote ? num(quote.total_cents) : 0;
  const balanceCents = Math.max(totalCents - paidCents, 0);

  let terms = "";
  let dataLoss = DATA_LOSS_NOTICE;
  let refurbished: string | null = null;
  if (job.terms_snapshot) {
    try {
      const snap = JSON.parse(str(job.terms_snapshot)) as {
        terms?: string;
        dataLossNotice?: string;
        refurbishedNotice?: string | null;
      };
      terms = snap.terms ?? "";
      dataLoss = snap.dataLossNotice ?? DATA_LOSS_NOTICE;
      refurbished = snap.refurbishedNotice ?? null;
    } catch {
      /* ignore bad snapshot */
    }
  }
  if (!terms) {
    const published = await one(db, `SELECT body FROM terms_versions WHERE status = 'published' ORDER BY version DESC LIMIT 1`);
    terms = published ? str(published.body) : "";
    const notices = await setting(db, "notices", { refurbishedPractice: false });
    if (notices.refurbishedPractice) refurbished = REFURBISHED_GOODS_NOTICE;
  }

  const quoteStatus = quote ? str(quote.status) : null;
  const status = str(job.status) as JobStatus;
  const paymentRows = payments.map((p) => {
    const statusLabel =
      str(p.status) === "confirmed" || PAID_STATUSES.has(str(p.status))
        ? "Paid"
        : str(p.status) === "pending"
          ? "Pending confirmation"
          : str(p.status);
    return {
      kind: str(p.kind),
      method: str(p.method),
      amountCents: num(p.amount_cents),
      amountLabel: formatAud(num(p.amount_cents)),
      status: str(p.status),
      statusLabel,
    };
  });

  return {
    state: "open" as const,
    token,
    expiresAt: str(row.expires_at),
    shopName: (shop.name || "Workshop").trim() || "Workshop",
    shopPhone: shop.phone || "",
    jobNumber: str(job.number),
    device: `${str(job.brand)} ${str(job.model)}`.trim(),
    customerName: customer ? str(customer.name) : "",
    status,
    statusLabel: JOB_STATUS_LABEL[status] ?? status,
    quoteStatus,
    lines: lines.map((l) => ({
      description: str(l.description),
      qty: num(l.qty),
      amountCents: num(l.unit_cents) * num(l.qty),
      kind: str(l.kind),
    })),
    totalCents,
    totalLabel: totalCents ? formatAud(totalCents) : "—",
    paidCents,
    paidLabel: formatAud(paidCents),
    pendingCents,
    pendingLabel: formatAud(pendingCents),
    balanceCents,
    balanceLabel: formatAud(balanceCents),
    paymentStatusLabel:
      !quote || totalCents <= 0
        ? "No quote total yet"
        : balanceCents <= 0
          ? "Paid in full"
          : pendingCents > 0
            ? `Balance ${formatAud(balanceCents)} · ${formatAud(pendingCents)} pending`
            : `Balance owing ${formatAud(balanceCents)}`,
    payments: paymentRows,
    terms,
    dataLoss,
    refurbished,
    canSign: quoteStatus === "issued",
    canDecline: quoteStatus === "issued",
    alreadyApproved: quoteStatus === "approved",
  };
}

function esc(value: unknown): string {
  return String(value ?? "").replace(/[&<>"']/g, (char) =>
    ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" })[char] ?? char,
  );
}

export function displayPageHtml(snap: Awaited<ReturnType<typeof displaySnapshot>>): string {
  if (snap.state !== "open") {
    const msg =
      snap.state === "expired"
        ? "This customer display has expired. Ask the shop to open it again."
        : snap.state === "cleared"
          ? "This display was cleared. You can hand the screen back."
          : snap.state === "done"
            ? "Saved. You can hand this screen back."
            : "This display link is not valid.";
    return `<!doctype html><html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>Workshop</title>
<style>body{font-family:Segoe UI,system-ui,sans-serif;background:#10151c;color:#f4f6f8;margin:0;padding:32px}main{max-width:36rem;margin:auto}h1{font-weight:600;font-size:1.5rem}</style></head>
<body><main><h1>${esc(msg)}</h1></main></body></html>`;
  }

  const lines = snap.lines
    .map((l) => `<tr><td>${esc(l.description)}</td><td>${l.qty}</td><td>${esc(formatAud(l.amountCents))}</td></tr>`)
    .join("");
  const paymentRows = snap.payments.length
    ? snap.payments
        .map(
          (p) =>
            `<tr><td>${esc(p.kind)} · ${esc(p.method)}</td><td>${esc(p.statusLabel)}</td><td>${esc(p.amountLabel)}</td></tr>`,
        )
        .join("")
    : `<tr><td colspan="3">No payments recorded yet</td></tr>`;

  const signBlock = snap.canSign
    ? `<form method="post" action="/d/${esc(snap.token)}/sign" class="card">
  <h2>Approve &amp; sign</h2>
  <p class="muted">By signing you accept the quote and repair terms shown above.</p>
  <label>Your name<input name="signerName" required autocomplete="name" /></label>
  <canvas id="pad" width="640" height="160"></canvas>
  <input type="hidden" name="image" id="image" />
  <button name="decision" value="approve" type="submit">Approve and sign</button>
  <button name="decision" value="decline" type="submit" class="secondary">Decline</button>
</form>
<script>
const canvas=document.getElementById("pad");const ctx=canvas.getContext("2d");let drawing=false;
function pos(e){const r=canvas.getBoundingClientRect();const s=e.touches?e.touches[0]:e;return{x:(s.clientX-r.left)*(canvas.width/r.width),y:(s.clientY-r.top)*(canvas.height/r.height)}}
function start(e){drawing=true;const p=pos(e);ctx.beginPath();ctx.moveTo(p.x,p.y);e.preventDefault()}
function move(e){if(!drawing)return;const p=pos(e);ctx.lineWidth=2;ctx.lineTo(p.x,p.y);ctx.stroke();e.preventDefault()}
canvas.addEventListener("pointerdown",start);canvas.addEventListener("pointermove",move);canvas.addEventListener("pointerup",()=>drawing=false);
document.querySelector("form").addEventListener("submit",()=>{document.getElementById("image").value=canvas.toDataURL("image/png")});
</script>`
    : snap.alreadyApproved
      ? `<p class="ok card">Quote approved. Thanks.</p>`
      : snap.quoteStatus
        ? `<p class="card muted">Quote status: ${esc(snap.quoteStatus)}. Ask the shop if you need to sign.</p>`
        : `<p class="card muted">No quote issued yet.</p>`;

  return `<!doctype html><html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><meta http-equiv="refresh" content="45"/>
<title>${esc(snap.shopName)} · ${esc(snap.jobNumber)}</title>
<style>
body{margin:0;font-family:Segoe UI,system-ui,sans-serif;background:#10151c;color:#f4f6f8}
main{max-width:42rem;margin:auto;padding:24px 16px 56px}
.badge{display:inline-block;background:#f08460;color:#10151c;padding:6px 12px;border-radius:8px;font-size:.85rem;font-weight:600}
.card{background:#19212b;border-radius:12px;padding:16px;margin:14px 0;border:1px solid #2a3442}
table{width:100%;border-collapse:collapse}td{padding:10px 6px;border-bottom:1px solid #2a3442}
h1{font-size:1.75rem;margin:.5rem 0;font-weight:650}h2{font-size:1.1rem;margin:0 0 10px}
.muted{opacity:.7;font-size:.9rem}.ok{color:#7dcea0;font-weight:600}
.totals{display:grid;grid-template-columns:1fr 1fr;gap:8px;margin-top:12px}
.totals div{background:#10151c;border-radius:8px;padding:10px 12px}
.totals strong{display:block;font-size:1.05rem;margin-top:2px}
button{background:#f08460;color:#10151c;border:0;border-radius:8px;padding:12px 16px;font-size:1rem;margin:8px 8px 0 0;font-weight:600}
button.secondary{background:transparent;color:#f4f6f8;border:1px solid #4a5568}
canvas{background:#fff;border-radius:8px;touch-action:none;width:100%;height:160px;margin-top:8px}
label{display:block;margin-top:12px}input{font:inherit;padding:10px;width:100%;box-sizing:border-box;margin-top:4px;border-radius:8px;border:1px solid #4a5568;background:#10151c;color:#f4f6f8}
.notice{border-left:4px solid #f08460;padding:10px 12px;margin:10px 0;background:#10151c;border-radius:0 8px 8px 0}
.terms{white-space:pre-wrap;max-height:14rem;overflow:auto;background:#10151c;padding:12px;border-radius:8px;font-size:.9rem}
.foot{opacity:.55;font-size:.8rem;margin-top:24px}
</style></head><body><main>
<p>${esc(snap.shopName)}${snap.shopPhone ? ` · ${esc(snap.shopPhone)}` : ""}</p>
<span class="badge">${esc(snap.statusLabel)}</span>
<h1>${esc(snap.jobNumber)}</h1>
<p>${esc(snap.device)}${snap.customerName ? ` · ${esc(snap.customerName)}` : ""}</p>

<div class="card">
<h2>Quote review</h2>
<table><thead><tr><td>Item</td><td>Qty</td><td>Amount</td></tr></thead>
<tbody>${lines || "<tr><td colspan=3>No quote lines yet</td></tr>"}</tbody></table>
<div class="totals">
  <div>Total<strong>${esc(snap.totalLabel)}</strong></div>
  <div>Paid<strong>${esc(snap.paidLabel)}</strong></div>
  <div>Pending<strong>${esc(snap.pendingLabel)}</strong></div>
  <div>Balance<strong>${esc(snap.balanceLabel)}</strong></div>
</div>
<p class="muted" style="margin-top:12px">${esc(snap.paymentStatusLabel)}</p>
</div>

<div class="card">
<h2>Payment status</h2>
<table><tbody>${paymentRows}</tbody></table>
</div>

<div class="card">
<h2>Terms &amp; notices</h2>
${snap.dataLoss ? `<section class="notice"><strong>Repair notice — data</strong><p>${esc(snap.dataLoss)}</p></section>` : ""}
${snap.refurbished ? `<section class="notice"><strong>Refurbished goods</strong><p>${esc(snap.refurbished)}</p></section>` : ""}
${snap.terms ? `<div class="terms">${esc(snap.terms)}</div>` : `<p class="muted">Ask the shop for written terms if they are not shown here.</p>`}
</div>

${signBlock}

<p class="foot">Customer display only · this session expires soon · updates every 45 seconds · counter controls stay on the workshop PC</p>
</main></body></html>`;
}

async function displayStaffActor(db: Db, createdBy: string | null): Promise<Actor> {
  if (createdBy) {
    const staff = await one(db, `SELECT id, name, email, role FROM users WHERE id = $1 AND active = 1`, [createdBy]);
    if (staff) {
      return { id: str(staff.id), name: str(staff.name), email: str(staff.email), role: str(staff.role) as Actor["role"] };
    }
  }
  const owner = await one(db, `SELECT id, name, email, role FROM users WHERE role = 'owner' AND active = 1 LIMIT 1`);
  if (!owner) throw new HttpError(409, "Shop is not set up.");
  return { id: str(owner.id), name: str(owner.name), email: str(owner.email), role: str(owner.role) as Actor["role"] };
}

/** Customer signs / approves / declines on the display; session is then closed. */
export async function consumeCustomerDisplay(
  db: Db,
  token: string,
  input: { signerName: string; imageBase64: string; decision?: "approve" | "decline" },
) {
  const row = await loadDisplayRow(db, token);
  if (!row) throw new HttpError(404, "This display is not valid.");
  if (row.cleared_at || row.signed_at) throw new HttpError(409, "This display is already finished.");
  if (str(row.expires_at) < nowIso()) throw new HttpError(410, "This display has expired.");

  const snap = await displaySnapshot(db, token);
  if (snap.state !== "open") throw new HttpError(409, "This display is not open.");
  if (!snap.canSign && !snap.canDecline) throw new HttpError(409, "Nothing to sign on this display.");

  const actor = await displayStaffActor(db, row.created_by ? str(row.created_by) : null);
  const at = nowIso();

  if (input.decision === "decline") {
    await declineQuote(db, actor, str(row.job_id));
    await db.query(`UPDATE customer_displays SET signed_at = $2, cleared_at = $2 WHERE id = $1`, [str(row.id), at]);
    await audit(db, actor.id, "customer_display.decline", "job", str(row.job_id), { token: str(row.id) });
    return { done: "declined" as const };
  }

  if (!input.signerName.trim()) throw new HttpError(400, "Enter the signer's name.");
  const pngOk =
    input.imageBase64.startsWith("data:image/png;base64,") ||
    /^[A-Za-z0-9+/=]+$/.test(input.imageBase64.slice(0, 40));
  if (!pngOk) throw new HttpError(400, "Sign in the box before submitting.");

  // Record terms delivery if missing so approveQuote can proceed.
  const job = await one(db, `SELECT terms_delivered_at FROM jobs WHERE id = $1`, [str(row.job_id)]);
  if (job && !job.terms_delivered_at) {
    await db.query(
      `UPDATE jobs SET terms_delivered_at = $2,
        terms_delivery_method = COALESCE(NULLIF(terms_delivery_method,''), 'in_person')
       WHERE id = $1`,
      [str(row.job_id), at],
    );
  }

  await saveSignature(db, {
    jobId: str(row.job_id),
    document: "quote",
    signerName: input.signerName.trim(),
    method: "browser",
    staffUserId: actor.id,
    squareActionId: null,
    sandbox: false,
    imageBase64: input.imageBase64,
  });

  try {
    const { recordQuoteAcceptance } = await import("./quote-complete.js");
    await recordQuoteAcceptance(db, actor, str(row.job_id), {
      method: "signature",
      customerName: input.signerName.trim(),
      signatureData: input.imageBase64.slice(0, 120),
    });
  } catch {
    /* optional ledger */
  }

  await approveQuote(db, actor, str(row.job_id), `display-${str(row.id)}`);
  await db.query(`UPDATE customer_displays SET signed_at = $2, cleared_at = $2 WHERE id = $1`, [str(row.id), at]);
  await audit(db, actor.id, "customer_display.approve", "job", str(row.job_id), { token: str(row.id) });
  return { done: "approved" as const };
}
