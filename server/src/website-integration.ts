import { randomBytes } from "node:crypto";
import type { Db } from "./db.js";
import { HttpError, audit, can, permits, putSetting, setting, type Actor } from "./util.js";

export type WebsiteIntegrationSettings = {
  enabled: boolean;
  publishEstimates: boolean;
  publishBuybackEstimates: boolean;
  publishBookings: boolean;
  publishContact: boolean;
  publishRefurbListings: boolean;
  /** Integration bearer token — regenerated on rotate; never returned in full after create except once. */
  tokenHint: string;
  webhookUrl: string;
  webhookSecretHint: string;
};

const DEFAULTS: WebsiteIntegrationSettings = {
  enabled: false,
  publishEstimates: false,
  publishBuybackEstimates: false,
  publishBookings: false,
  publishContact: true,
  publishRefurbListings: false,
  tokenHint: "",
  webhookUrl: "",
  webhookSecretHint: "",
};

type Stored = WebsiteIntegrationSettings & {
  tokenHash?: string;
  webhookSecret?: string;
};

function hint(value: string) {
  if (!value) return "";
  if (value.length <= 8) return "••••";
  return `${value.slice(0, 4)}…${value.slice(-4)}`;
}

export async function getWebsiteIntegration(db: Db): Promise<WebsiteIntegrationSettings> {
  const stored = await setting<Stored>(db, "website_integration", DEFAULTS);
  return {
    enabled: Boolean(stored.enabled),
    publishEstimates: Boolean(stored.publishEstimates),
    publishBuybackEstimates: Boolean(stored.publishBuybackEstimates),
    publishBookings: Boolean(stored.publishBookings),
    publishContact: Boolean(stored.publishContact),
    publishRefurbListings: Boolean(stored.publishRefurbListings),
    tokenHint: stored.tokenHint || (stored.tokenHash ? "•••• configured" : ""),
    webhookUrl: stored.webhookUrl || "",
    webhookSecretHint: stored.webhookSecretHint || (stored.webhookSecret ? "•••• configured" : ""),
  };
}

export async function saveWebsiteIntegration(
  db: Db,
  actor: Actor,
  patch: Partial<WebsiteIntegrationSettings> & { rotateToken?: boolean; rotateWebhookSecret?: boolean },
) {
  if (!permits(actor, "users.manage") && actor.role !== "owner") {
    throw new HttpError(403, "Only owners/admins can manage website integration.");
  }
  const stored = await setting<Stored>(db, "website_integration", DEFAULTS);
  let plainToken: string | undefined;
  let plainWebhookSecret: string | undefined;
  if (patch.rotateToken) {
    plainToken = randomBytes(24).toString("base64url");
    stored.tokenHash = plainToken; // stored for MVP local compare; prefer hash in later hardening
    stored.tokenHint = hint(plainToken);
  }
  if (patch.rotateWebhookSecret) {
    plainWebhookSecret = randomBytes(24).toString("base64url");
    stored.webhookSecret = plainWebhookSecret;
    stored.webhookSecretHint = hint(plainWebhookSecret);
  }
  const next: Stored = {
    ...stored,
    enabled: patch.enabled ?? stored.enabled,
    publishEstimates: patch.publishEstimates ?? stored.publishEstimates,
    publishBuybackEstimates: patch.publishBuybackEstimates ?? stored.publishBuybackEstimates,
    publishBookings: patch.publishBookings ?? stored.publishBookings,
    publishContact: patch.publishContact ?? stored.publishContact,
    publishRefurbListings: patch.publishRefurbListings ?? stored.publishRefurbListings,
    webhookUrl: patch.webhookUrl ?? stored.webhookUrl,
  };
  await putSetting(db, "website_integration", next);
  await audit(db, actor.id, "settings.website_integration", "settings", "website_integration", {
    enabled: next.enabled,
    rotatedToken: Boolean(plainToken),
  });
  return {
    settings: await getWebsiteIntegration(db),
    /** Shown once when rotated — never persisted in plaintext response history. */
    plainToken,
    plainWebhookSecret,
  };
}
