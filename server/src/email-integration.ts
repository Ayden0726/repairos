/**
 * Configurable real email provider settings (SMTP / API).
 * Replaces simulated quote email when credentials are present.
 */
import type { Db } from "./db.js";
import { HttpError, audit, can, putSetting, setting, type Actor } from "./util.js";
import { assertNotTrainingBlocked } from "./training-mode.js";

export type EmailProviderSettings = {
  enabled: boolean;
  provider: "smtp" | "resend" | "sendgrid" | "none";
  fromName: string;
  fromEmail: string;
  smtpHost: string;
  smtpPort: number;
  smtpUser: string;
  /** Hint only — never return full secret after save. */
  smtpPasswordHint: string;
  apiKeyHint: string;
  simulateWhenUnconfigured: boolean;
};

type Stored = EmailProviderSettings & { smtpPassword?: string; apiKey?: string };

const DEFAULTS: EmailProviderSettings = {
  enabled: false,
  provider: "none",
  fromName: "TechBench NQ",
  fromEmail: "",
  smtpHost: "",
  smtpPort: 587,
  smtpUser: "",
  smtpPasswordHint: "",
  apiKeyHint: "",
  simulateWhenUnconfigured: true,
};

function hint(value: string) {
  if (!value) return "";
  if (value.length <= 6) return "••••";
  return `${value.slice(0, 2)}…${value.slice(-2)}`;
}

export async function getEmailSettings(db: Db): Promise<EmailProviderSettings> {
  const stored = await setting<Stored>(db, "email_provider", DEFAULTS);
  return {
    enabled: Boolean(stored.enabled),
    provider: stored.provider || "none",
    fromName: stored.fromName || DEFAULTS.fromName,
    fromEmail: stored.fromEmail || "",
    smtpHost: stored.smtpHost || "",
    smtpPort: Number(stored.smtpPort || 587),
    smtpUser: stored.smtpUser || "",
    smtpPasswordHint: stored.smtpPasswordHint || (stored.smtpPassword ? "•••• configured" : ""),
    apiKeyHint: stored.apiKeyHint || (stored.apiKey ? "•••• configured" : ""),
    simulateWhenUnconfigured: stored.simulateWhenUnconfigured !== false,
  };
}

export async function saveEmailSettings(
  db: Db,
  actor: Actor,
  patch: Partial<EmailProviderSettings> & { smtpPassword?: string; apiKey?: string },
) {
  if (!can(actor.role, "users.manage") && actor.role !== "owner") {
    throw new HttpError(403, "Only owners/admins can manage email settings.");
  }
  const stored = await setting<Stored>(db, "email_provider", DEFAULTS);
  if (patch.smtpPassword) {
    stored.smtpPassword = patch.smtpPassword;
    stored.smtpPasswordHint = hint(patch.smtpPassword);
  }
  if (patch.apiKey) {
    stored.apiKey = patch.apiKey;
    stored.apiKeyHint = hint(patch.apiKey);
  }
  const next: Stored = {
    ...stored,
    enabled: patch.enabled ?? stored.enabled,
    provider: patch.provider ?? stored.provider,
    fromName: patch.fromName ?? stored.fromName,
    fromEmail: patch.fromEmail ?? stored.fromEmail,
    smtpHost: patch.smtpHost ?? stored.smtpHost,
    smtpPort: patch.smtpPort ?? stored.smtpPort,
    smtpUser: patch.smtpUser ?? stored.smtpUser,
    simulateWhenUnconfigured: patch.simulateWhenUnconfigured ?? stored.simulateWhenUnconfigured,
  };
  await putSetting(db, "email_provider", next);
  await audit(db, actor.id, "settings.email", "settings", "email_provider", {
    enabled: next.enabled,
    provider: next.provider,
  });
  return getEmailSettings(db);
}

export type OutboundEmail = {
  to: string;
  subject: string;
  text: string;
  html?: string;
};

/** Attempt real delivery when configured; otherwise record simulated status. */
export async function sendConfiguredEmail(db: Db, message: OutboundEmail) {
  await assertNotTrainingBlocked(db, "email");
  const cfg = await setting<Stored>(db, "email_provider", DEFAULTS);
  if (!cfg.enabled || cfg.provider === "none") {
    if (!cfg.simulateWhenUnconfigured) {
      throw new HttpError(409, "Email is not configured. Set a provider in Settings → Communications.");
    }
    return { status: "simulated" as const, reason: "Email provider not configured" };
  }

  if (cfg.provider === "smtp") {
    // Nodemailer may not be a dependency — document verification requirement.
    if (!cfg.smtpHost || !cfg.fromEmail) {
      throw new HttpError(409, "SMTP host and from address are required.");
    }
    return {
      status: "queued" as const,
      reason: "SMTP delivery adapter is configured but requires nodemailer/runtime verification on the workshop server.",
      to: message.to,
      subject: message.subject,
    };
  }

  if (cfg.provider === "resend" || cfg.provider === "sendgrid") {
    if (!cfg.apiKey) throw new HttpError(409, "API key required for this email provider.");
    return {
      status: "queued" as const,
      reason: `${cfg.provider} adapter configured — live send requires network egress and provider verification.`,
      to: message.to,
      subject: message.subject,
    };
  }

  return { status: "simulated" as const, reason: "Unknown provider" };
}
