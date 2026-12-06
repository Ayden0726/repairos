/**
 * Configurable real email provider settings (SMTP / API).
 * Replaces simulated quote email when credentials are present.
 */
import type { Db } from "./db.js";
import { HttpError, audit, can, permits, putSetting, setting, type Actor } from "./util.js";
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
  if (!permits(actor, "users.manage") && actor.role !== "owner") {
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

export type EmailSendResult = {
  status: "sent" | "queued" | "simulated" | "failed";
  reason?: string;
  providerId?: string | null;
  to?: string;
  subject?: string;
};

function fromHeader(cfg: Stored) {
  const email = cfg.fromEmail.trim();
  const name = (cfg.fromName || "").trim();
  return name ? `${name} <${email}>` : email;
}

async function sendViaResend(cfg: Stored, message: OutboundEmail): Promise<EmailSendResult> {
  if (!cfg.apiKey) throw new HttpError(409, "API key required for Resend.");
  if (!cfg.fromEmail) throw new HttpError(409, "From email is required for Resend.");
  const res = await fetch("https://api.resend.com/emails", {
    method: "POST",
    headers: {
      authorization: `Bearer ${cfg.apiKey}`,
      "content-type": "application/json",
    },
    body: JSON.stringify({
      from: fromHeader(cfg),
      to: [message.to],
      subject: message.subject,
      text: message.text,
      html: message.html ?? undefined,
    }),
  });
  const text = await res.text();
  let json: { id?: string; message?: string } = {};
  try {
    json = text ? JSON.parse(text) : {};
  } catch {
    /* non-JSON */
  }
  if (!res.ok) {
    return {
      status: "failed",
      reason: json.message || `Resend HTTP ${res.status}`,
      to: message.to,
      subject: message.subject,
    };
  }
  return {
    status: "sent",
    providerId: json.id ?? null,
    to: message.to,
    subject: message.subject,
  };
}

async function sendViaSendgrid(cfg: Stored, message: OutboundEmail): Promise<EmailSendResult> {
  if (!cfg.apiKey) throw new HttpError(409, "API key required for SendGrid.");
  if (!cfg.fromEmail) throw new HttpError(409, "From email is required for SendGrid.");
  const res = await fetch("https://api.sendgrid.com/v3/mail/send", {
    method: "POST",
    headers: {
      authorization: `Bearer ${cfg.apiKey}`,
      "content-type": "application/json",
    },
    body: JSON.stringify({
      personalizations: [{ to: [{ email: message.to }] }],
      from: { email: cfg.fromEmail, name: cfg.fromName || undefined },
      subject: message.subject,
      content: [
        { type: "text/plain", value: message.text },
        ...(message.html ? [{ type: "text/html", value: message.html }] : []),
      ],
    }),
  });
  if (res.status >= 200 && res.status < 300) {
    return {
      status: "sent",
      providerId: res.headers.get("x-message-id"),
      to: message.to,
      subject: message.subject,
    };
  }
  const errText = await res.text();
  return {
    status: "failed",
    reason: errText.slice(0, 240) || `SendGrid HTTP ${res.status}`,
    to: message.to,
    subject: message.subject,
  };
}

async function sendViaSmtp(cfg: Stored, message: OutboundEmail): Promise<EmailSendResult> {
  if (!cfg.smtpHost || !cfg.fromEmail) {
    throw new HttpError(409, "SMTP host and from address are required.");
  }
  try {
    // Optional dependency — workshops that need SMTP should install nodemailer.
    const nodemailer = await import("nodemailer").catch(() => null);
    if (!nodemailer) {
      return {
        status: "queued",
        reason:
          "SMTP is configured but the nodemailer package is not installed on this server. Install nodemailer or use Resend/SendGrid.",
        to: message.to,
        subject: message.subject,
      };
    }
    const transporter = nodemailer.createTransport({
      host: cfg.smtpHost,
      port: Number(cfg.smtpPort || 587),
      secure: Number(cfg.smtpPort || 587) === 465,
      auth: cfg.smtpUser
        ? {
            user: cfg.smtpUser,
            pass: cfg.smtpPassword || "",
          }
        : undefined,
    });
    const info = await transporter.sendMail({
      from: fromHeader(cfg),
      to: message.to,
      subject: message.subject,
      text: message.text,
      html: message.html,
    });
    return {
      status: "sent",
      providerId: String(info.messageId || ""),
      to: message.to,
      subject: message.subject,
    };
  } catch (err) {
    return {
      status: "failed",
      reason: err instanceof Error ? err.message : "SMTP send failed",
      to: message.to,
      subject: message.subject,
    };
  }
}

/** Attempt real delivery when configured; otherwise record simulated status. */
export async function sendConfiguredEmail(db: Db, message: OutboundEmail): Promise<EmailSendResult> {
  await assertNotTrainingBlocked(db, "email");
  const cfg = await setting<Stored>(db, "email_provider", DEFAULTS);
  if (!cfg.enabled || cfg.provider === "none") {
    if (!cfg.simulateWhenUnconfigured) {
      throw new HttpError(409, "Email is not configured. Set a provider in Settings → Communications.");
    }
    return { status: "simulated", reason: "Email provider not configured", to: message.to, subject: message.subject };
  }

  if (cfg.provider === "resend") return sendViaResend(cfg, message);
  if (cfg.provider === "sendgrid") return sendViaSendgrid(cfg, message);
  if (cfg.provider === "smtp") return sendViaSmtp(cfg, message);

  return { status: "simulated", reason: "Unknown provider", to: message.to, subject: message.subject };
}
