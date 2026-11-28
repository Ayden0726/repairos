import { networkInterfaces } from "node:os";
import type { Db } from "./db.js";
import { APP_VERSION, versionLabel } from "./version.js";
import { DEFAULT_SHOP, HttpError, nowIso, one, putSetting, setting, sha256, str } from "./util.js";

const PAIRING_KEY = "pairing_code";
const ALPHABET = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

export function newPairingCode(): string {
  const chars: string[] = [];
  for (let i = 0; i < 4; i++) {
    chars.push(ALPHABET[Math.floor(Math.random() * ALPHABET.length)]!);
  }
  return `WOS-${chars.join("")}`;
}

export async function ensurePairingCode(db: Db): Promise<string> {
  const existing = await setting<unknown>(db, PAIRING_KEY, null);
  if (typeof existing === "string" && existing.trim()) {
    return existing.trim().toUpperCase();
  }
  if (existing && typeof existing === "object" && existing !== null && "code" in existing) {
    const code = str((existing as { code?: string }).code).trim().toUpperCase();
    if (code) return code;
  }
  const code = newPairingCode();
  await putSetting(db, PAIRING_KEY, code);
  return code;
}

export async function regeneratePairingCode(db: Db): Promise<string> {
  const code = newPairingCode();
  await putSetting(db, PAIRING_KEY, code);
  return code;
}

function lanUrls(port: number): string[] {
  const urls: string[] = [`http://127.0.0.1:${port}`];
  const nets = networkInterfaces();
  for (const entries of Object.values(nets)) {
    if (!entries) continue;
    for (const entry of entries) {
      if (entry.family !== "IPv4" || entry.internal) continue;
      urls.push(`http://${entry.address}:${port}`);
    }
  }
  return [...new Set(urls)];
}

export async function discoveryPayload(db: Db, requestHost?: string) {
  const shop = await setting(db, "shop", DEFAULT_SHOP);
  const owner = await one(db, `SELECT id FROM users WHERE role = 'owner' LIMIT 1`);
  const pairingCode = await ensurePairingCode(db);
  const port = Number(process.env.PORT ?? 4781);
  const suggestedUrls = lanUrls(port);
  if (requestHost) {
    const hostUrl = requestHost.replace(/\/$/, "");
    if (!suggestedUrls.includes(hostUrl)) suggestedUrls.unshift(hostUrl);
  }
  return {
    product: "Workshop OS",
    pairingCode,
    shopName: (shop.name || "").trim() || "Workshop",
    setupNeeded: !owner,
    setupCompleted: Boolean(owner),
    version: APP_VERSION.version,
    codename: APP_VERSION.codename,
    versionLabel: versionLabel(),
    port,
    suggestedUrls,
  };
}

export function connectPortalHtml(
  discovery: Awaited<ReturnType<typeof discoveryPayload>>,
  primaryUrl: string,
): string {
  const code = discovery.pairingCode;
  const shop = discovery.shopName;
  const urls = discovery.suggestedUrls.map((u) => `<li><code>${escapeHtml(u)}</code></li>`).join("");
  return `<!doctype html>
<html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>Workshop OS connect</title>
<style>
body{font-family:Segoe UI,system-ui,sans-serif;background:#111827;color:#f3f4f6;margin:0;padding:32px}
main{max-width:28rem;margin:auto;background:#1f2937;border:1px solid #374151;border-radius:16px;padding:28px}
h1{margin:0 0 4px;font-size:1.4rem;color:#fb923c}.sub{color:#9ca3af;margin:0 0 20px}
.code{font-size:2rem;letter-spacing:.12em;font-weight:700;background:#111827;padding:16px;border-radius:12px;text-align:center;margin:12px 0}
li{margin:6px 0} a{color:#fb923c} .foot{color:#9ca3af;font-size:.85rem;margin-top:20px}
</style></head><body><main>
<h1>Workshop OS</h1>
<p class="sub">${escapeHtml(shop)} · pair a Windows client</p>
<p>Pairing code</p>
<div class="code">${escapeHtml(code)}</div>
<p>Suggested addresses</p>
<ul>${urls}</ul>
<ol>
<li>Install Workshop OS on the Windows PC.</li>
<li>Enter pairing code <strong>${escapeHtml(code)}</strong>, or open <code>${escapeHtml(primaryUrl)}</code>.</li>
<li>First empty server: finish the owner setup wizard (no default password).</li>
</ol>
<p class="foot">Health: <a href="/health">/health</a> · Discovery: <a href="/api/discovery">/api/discovery</a></p>
</main></body></html>`;
}

function escapeHtml(value: string): string {
  return value.replace(/[&<>"']/g, (c) => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" })[c] ?? c);
}

/** Wipe users/sessions so the setup wizard can run again. */
export async function eraseServer(db: Db, opts: { confirm: string; ownerId?: string | null }) {
  if (opts.confirm !== "ERASE") {
    throw new HttpError(400, "Type ERASE to confirm wiping accounts on this server.");
  }
  const hasPostgres = Boolean(process.env.DATABASE_URL);
  const allowEnv = process.env.ALLOW_LOCAL_RESET === "1";
  if (hasPostgres && !allowEnv && !opts.ownerId) {
    throw new HttpError(
      403,
      "Erasing a shared Postgres server needs the owner signed in, or ALLOW_LOCAL_RESET=1 on the host.",
    );
  }

  await db.tx(async (tx) => {
    await tx.query(`DELETE FROM sessions`);
    await tx.query(`DELETE FROM users`);
    await putSetting(tx, "shop", { ...DEFAULT_SHOP });
    await putSetting(tx, PAIRING_KEY, newPairingCode());
  });

  return {
    ok: true,
    setupNeeded: true,
    pairingCode: await ensurePairingCode(db),
    at: nowIso(),
  };
}

export async function ownerIdFromBearer(db: Db, authorization: string | undefined): Promise<string | null> {
  if (!authorization?.startsWith("Bearer ")) return null;
  const token = authorization.slice(7);
  const row = await one(
    db,
    `SELECT u.id, u.role FROM sessions s JOIN users u ON u.id = s.user_id
     WHERE s.token_hash = $1 AND s.revoked_at IS NULL AND s.expires_at > $2 AND u.active = 1`,
    [sha256(token), nowIso()],
  );
  if (!row || str(row.role) !== "owner") return null;
  return str(row.id);
}
