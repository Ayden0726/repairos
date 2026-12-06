/**
 * Workshop OS 3.0 — aggregated system health (no secrets).
 */
import { readFileSync } from "node:fs";
import { statfs } from "node:fs/promises";
import path from "node:path";
import { fileURLToPath } from "node:url";
import type { Db } from "./db.js";
import { getBackupSchedule } from "./ops-complete.js";
import { APP_VERSION, versionLabel } from "./version.js";
import {
  DEFAULT_DIAGNOSTIC,
  DEFAULT_PRICING,
  DEFAULT_SHOP,
  DEFAULT_SQUARE,
  HttpError,
  can, permits,
  many,
  nowIso,
  num,
  one,
  setting,
  str,
  type Actor,
} from "./util.js";
import { getEmailSettings } from "./email-integration.js";
import { getWebsiteIntegration } from "./website-integration.js";

export type IntegrationStatus = "ok" | "warning" | "off" | "unknown";

function level(ok: boolean, warn = false): IntegrationStatus {
  if (ok) return "ok";
  if (warn) return "warning";
  return "off";
}

function readServerPackageVersion(): string {
  try {
    const pkg = JSON.parse(
      readFileSync(path.resolve(path.dirname(fileURLToPath(import.meta.url)), "../package.json"), "utf8"),
    ) as { version?: string };
    return pkg.version ?? APP_VERSION.version;
  } catch {
    return APP_VERSION.version;
  }
}

async function probeDatabase(db: Db): Promise<{ ok: boolean; latencyMs: number | null }> {
  const start = Date.now();
  try {
    await one(db, `SELECT 1 AS ok`);
    return { ok: true, latencyMs: Date.now() - start };
  } catch {
    return { ok: false, latencyMs: null };
  }
}

export async function healthDetail(db: Db, dataDir: string) {
  const shop = await setting(db, "shop", DEFAULT_SHOP);
  const square = await setting(db, "square", DEFAULT_SQUARE);
  const pricing = await setting(db, "pricing", DEFAULT_PRICING);
  const diagnostic = await setting(db, "diagnostic", DEFAULT_DIAGNOSTIC);
  const backup = await one(db, `SELECT * FROM backups ORDER BY created_at DESC LIMIT 1`);
  const schedule = await getBackupSchedule(db);
  const database = await probeDatabase(db);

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
  const email = await getEmailSettings(db);
  const website = await getWebsiteIntegration(db);

  const smsConfigured = Boolean(sms.apiKey && (sms.provider === "twilio" ? sms.accountSid : sms.apiUrl));
  const imeiConfigured = Boolean(imei.apiKey && imei.apiUrl);
  const emailConfigured =
    email.enabled &&
    email.provider !== "none" &&
    Boolean(
      (email.provider === "smtp" && email.smtpHost && email.fromEmail) ||
        ((email.provider === "resend" || email.provider === "sendgrid") && email.apiKeyHint),
    );
  const websiteConfigured = website.enabled && Boolean(website.tokenHint);

  const squareMode = process.env.SQUARE_ACCESS_TOKEN
    ? process.env.SQUARE_ENV === "production"
      ? "production"
      : "sandbox-token"
    : square.environment === "production"
      ? "production"
      : "sandbox";

  const backupAgeHours = backup ? Math.round((Date.now() - Date.parse(str(backup.created_at))) / 3600000) : null;
  const backupStale = backupAgeHours == null || backupAgeHours > 36;
  const printQueueDepth = num(
    (await one<{ n: number }>(db, `SELECT COUNT(*)::int AS n FROM print_queue WHERE status = 'queued'`))?.n,
  );

  const ownerCount = num((await one<{ n: number }>(db, `SELECT COUNT(*)::int AS n FROM users WHERE role = 'owner'`))?.n);
  const setupNeeded = ownerCount === 0;

  return {
    shopName: shop.name,
    time: nowIso(),
    zone: "Australia/Brisbane",
    setupNeeded,
    server: { ok: true, service: "workshop-os" },
    database: { ok: database.ok, latencyMs: database.latencyMs },
    version: {
      product: APP_VERSION.product,
      majorLine: APP_VERSION.majorLine,
      version: APP_VERSION.version,
      codename: APP_VERSION.codename,
      released: APP_VERSION.released,
      versionLabel: versionLabel(),
      serverPackage: readServerPackageVersion(),
    },
    pricing: {
      gstRegistered: Boolean(pricing.gstRegistered),
      diagnosticFeeCents: num(diagnostic.feeCents),
    },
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
    backupStale,
    backupScheduleEnabled: Boolean(schedule.enabled),
    diskFreeBytes,
    printQueueDepth,
    pendingOfflineSync: null as number | null,
    pendingOfflineNote:
      "Offline queue depth is tracked on each Windows client. Server-side sync backlog is not recorded.",
    integrations: {
      square: {
        status: level(squareMode === "production" && Boolean(square.accountVerifiedAt), squareMode === "sandbox"),
        mode: squareMode,
        accountVerified: Boolean(square.accountVerifiedAt),
        terminalTested: Boolean(square.terminalTestedAt),
        summary:
          squareMode === "production"
            ? square.accountVerifiedAt
              ? "Square production linked"
              : "Production token set — verify account in Settings"
            : "Sandbox / not linked — configure in Settings → Square",
      },
      sms: {
        status: level(smsConfigured),
        mode: smsConfigured ? "live" : "simulated",
        provider: sms.provider,
        summary: smsConfigured ? `SMS live (${sms.provider})` : "SMS simulated until keys are added",
      },
      email: {
        status: level(emailConfigured, email.enabled && !emailConfigured),
        provider: email.provider,
        fromConfigured: Boolean(email.fromEmail),
        summary: emailConfigured
          ? `Email live (${email.provider})`
          : email.enabled
            ? "Email enabled but incomplete — finish provider settings"
            : "Email simulated — enable in Settings → Communications",
      },
      website: {
        status: level(websiteConfigured, website.enabled && !websiteConfigured),
        enabled: website.enabled,
        summary: websiteConfigured
          ? "Website integration active"
          : website.enabled
            ? "Enabled — rotate token in Settings"
            : "Off — enable when your site is ready",
      },
    },
    overallStatus: computeOverall({
      databaseOk: database.ok,
      backupStale,
      smsConfigured,
      emailConfigured,
      squareVerified: Boolean(square.accountVerifiedAt),
      setupNeeded,
    }),
  };
}

function computeOverall(input: {
  databaseOk: boolean;
  backupStale: boolean;
  setupNeeded: boolean;
  smsConfigured: boolean;
  emailConfigured: boolean;
  squareVerified: boolean;
}): "healthy" | "attention" | "critical" {
  if (!input.databaseOk || input.setupNeeded) return "critical";
  if (input.backupStale) return "attention";
  if (!input.smsConfigured && !input.emailConfigured && !input.squareVerified) return "attention";
  return "healthy";
}

export async function exportHealthDiagnostics(db: Db, actor: Actor, dataDir: string) {
  if (actor.role !== "owner" && actor.role !== "admin" && !permits(actor, "backup.manage")) {
    throw new HttpError(403, "Only owner or admin can export diagnostics.");
  }
  const detail = await healthDetail(db, dataDir);
  const counts = {
    users: num((await one<{ n: number }>(db, `SELECT COUNT(*)::int AS n FROM users`))?.n),
    jobs: num((await one<{ n: number }>(db, `SELECT COUNT(*)::int AS n FROM jobs`))?.n),
    customers: num((await one<{ n: number }>(db, `SELECT COUNT(*)::int AS n FROM customers`))?.n),
    parts: num((await one<{ n: number }>(db, `SELECT COUNT(*)::int AS n FROM parts`))?.n),
    printQueueQueued: detail.printQueueDepth,
  };
  const recentAudit = await many(db, `SELECT action, entity, at FROM audit_log ORDER BY at DESC LIMIT 20`);
  return {
    exportedAt: nowIso(),
    exportedBy: { id: actor.id, role: actor.role },
    secretsRedacted: true,
    health: detail,
    counts,
    recentAudit: recentAudit.map((r) => ({
      action: str(r.action),
      entity: str(r.entity),
      at: str(r.at),
    })),
  };
}