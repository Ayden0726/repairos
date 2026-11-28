import { formatAud } from "@workshop/domain";
import { formatDateOnly } from "./util.js";

function esc(value: unknown): string {
  return String(value ?? "").replace(/[&<>"']/g, (char) => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" })[char] ?? char);
}

export function customerPage(input: {
  state: "open" | "used" | "expired" | "missing" | "stale" | "done";
  token?: string;
  shopName?: string;
  jobNumber?: string;
  device?: string;
  statusLabel?: string;
  fault?: string;
  damage?: string;
  accessories?: string;
  document?: string;
  shownOn?: string;
  brief?: string;
  terms?: string;
  dataLoss?: string;
  refurbished?: string | null;
  policy?: string;
  diagnostic?: string;
  lines?: { description: string; qty: number; amountCents: number; kind: string }[];
  total?: string;
  message?: string;
}) {
  if (input.state !== "open") {
    const text =
      input.state === "done"
        ? "Saved. You can hand this screen back."
        : input.state === "used"
          ? "This link has already been used."
          : input.state === "expired"
            ? "This link has expired. Ask the shop for a new one."
            : input.state === "stale"
              ? "This quote changed. Ask the shop for a new link."
              : "This link is not valid.";
    const title = esc(input.shopName || "Workshop OS");
    return `<!doctype html><html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1"><title>${title}</title><style>body{font-family:Segoe UI,sans-serif;background:#f4f6f8;margin:0;padding:32px;color:#1c2430}main{max-width:36rem;margin:auto}</style></head><body><main><h1>${esc(text)}</h1></main></body></html>`;
  }
  const lines = (input.lines ?? [])
    .map(
      (line) =>
        `<tr><td>${esc(line.description)}</td><td>${line.qty}</td><td>${esc(formatAud(line.amountCents))}</td></tr>`,
    )
    .join("");
  const quoteBlock =
    input.document === "quote"
      ? `<h2>Quote ${esc(input.jobNumber)}</h2><table><tbody>${lines}</tbody></table><p><strong>Total ${esc(input.total ?? "")}</strong></p>`
      : "";
  const decision =
    input.document === "quote"
      ? `<button name="decision" value="approve" type="submit">Approve and sign</button><button name="decision" value="decline" type="submit" class="secondary">Decline the repair</button>`
      : `<button type="submit">Sign</button>`;
  return `<!doctype html><html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1"><title>${esc(input.shopName)} ${esc(input.jobNumber)}</title>
<style>
body{font-family:"Segoe UI",sans-serif;background:#f4f6f8;color:#1c2430;margin:0}
main{max-width:40rem;margin:auto;padding:24px 16px 48px}
h1{font-size:1.6rem;margin-bottom:.2rem}
.notice{background:#fff;border-left:4px solid #1f6feb;padding:12px 14px;margin:12px 0}
.terms{white-space:pre-wrap;background:#fff;padding:16px;border-radius:8px}
table{width:100%;border-collapse:collapse;background:#fff}
td{padding:8px;border-bottom:1px solid #e4e8ee}
button{background:#1f6feb;color:#fff;border:0;border-radius:8px;padding:12px 16px;font-size:1rem;margin:8px 8px 0 0}
button.secondary{background:#fff;color:#1c2430;border:1px solid #c5ceda}
canvas{background:#fff;border:1px solid #c5ceda;border-radius:8px;touch-action:none;width:100%;height:160px}
label{display:block;margin-top:12px}
input{font:inherit;padding:10px;width:100%;box-sizing:border-box}
:focus-visible{outline:2px solid #1f6feb;outline-offset:2px}
</style></head>
<body><main>
<p>${esc(input.shopName)}</p>
<h1>${esc(input.jobNumber)} · ${esc(input.device)}</h1>
<p>Status: ${esc(input.statusLabel ?? "")}</p>
${input.fault ? `<p>Reported fault: ${esc(input.fault)}</p>` : ""}
${input.damage ? `<p>Existing damage: ${esc(input.damage)}</p>` : ""}
${input.accessories ? `<p>Accessories: ${esc(input.accessories)}</p>` : ""}
<p>${esc(input.document)} · shown ${esc(input.shownOn ? formatDateOnly(input.shownOn) : "")}</p>
${input.dataLoss ? `<section class="notice"><strong>Repair notice — data</strong><p>${esc(input.dataLoss)}</p></section>` : ""}
${input.refurbished ? `<section class="notice"><strong>Repair notice — refurbished goods</strong><p>${esc(input.refurbished)}</p><p>Competition and Consumer Regulations 2010 (Cth) reg 91(2). This wording is prescribed.</p></section>` : ""}
${input.terms ? `<h2>Repair terms</h2><div class="terms">${esc(input.terms)}</div>` : ""}
${input.diagnostic ? `<p>${esc(input.diagnostic)}</p>` : ""}
${input.policy ? `<p>${esc(input.policy)}</p>` : ""}
${quoteBlock}
<form method="post">
<label>Your name<input name="signerName" required autocomplete="name"></label>
<p>${esc(input.brief)}</p>
<canvas id="pad" width="640" height="160"></canvas>
<input type="hidden" name="image" id="image">
${decision}
</form>
<script>
const canvas = document.getElementById("pad");
const ctx = canvas.getContext("2d");
let drawing = false;
function pos(event){const r=canvas.getBoundingClientRect();const src=event.touches?event.touches[0]:event;return {x:(src.clientX-r.left)*(canvas.width/r.width),y:(src.clientY-r.top)*(canvas.height/r.height)}}
function start(event){drawing=true;const p=pos(event);ctx.beginPath();ctx.moveTo(p.x,p.y);event.preventDefault()}
function move(event){if(!drawing)return;const p=pos(event);ctx.lineWidth=2;ctx.lineTo(p.x,p.y);ctx.stroke();event.preventDefault()}
canvas.addEventListener("pointerdown", start);canvas.addEventListener("pointermove", move);canvas.addEventListener("pointerup", ()=>drawing=false);
document.querySelector("form").addEventListener("submit", ()=>{document.getElementById("image").value=canvas.toDataURL("image/png")});
</script>
</main></body></html>`;
}
