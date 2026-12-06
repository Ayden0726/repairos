import { can } from "@workshop/domain";
import type { Db } from "./db.js";
import { permits, HttpError,
  audit,
  nowIso,
  putSetting,
  setting,
  str,
  type Actor, } from "./util.js";

export type SmsIntegration = {
  provider: "generic" | "twilio";
  apiUrl: string;
  apiKey: string;
  from: string;
  accountSid: string;
};

export type ImeiIntegration = {
  provider: "generic";
  apiUrl: string;
  apiKey: string;
};

export const DEFAULT_SMS_INTEGRATION: SmsIntegration = {
  provider: "generic",
  apiUrl: "",
  apiKey: "",
  from: "",
  accountSid: "",
};

export const DEFAULT_IMEI_INTEGRATION: ImeiIntegration = {
  provider: "generic",
  apiUrl: "",
  apiKey: "",
};

function maskSecret(value: string | undefined | null) {
  const raw = (value ?? "").trim();
  if (!raw) return { configured: false as const, hint: "" };
  if (raw.length <= 4) return { configured: true as const, hint: "****" };
  return { configured: true as const, hint: `••••${raw.slice(-4)}` };
}

function keepOrReplace(incoming: string | undefined, existing: string) {
  if (incoming == null) return existing;
  const trimmed = incoming.trim();
  if (!trimmed || trimmed.includes("•") || trimmed === "****") return existing;
  return trimmed;
}

export async function getSmsIntegration(db: Db): Promise<SmsIntegration> {
  const stored = await setting(db, "integrations_sms", DEFAULT_SMS_INTEGRATION);
  return {
    ...DEFAULT_SMS_INTEGRATION,
    ...stored,
    apiUrl: stored.apiUrl || process.env.SMS_API_URL || "",
    apiKey: stored.apiKey || process.env.SMS_API_KEY || "",
    from: stored.from || process.env.SMS_FROM || "",
  };
}

export async function getImeiIntegration(db: Db): Promise<ImeiIntegration> {
  const stored = await setting(db, "integrations_imei", DEFAULT_IMEI_INTEGRATION);
  return {
    ...DEFAULT_IMEI_INTEGRATION,
    ...stored,
    apiUrl: stored.apiUrl || process.env.IMEI_API_URL || "",
    apiKey: stored.apiKey || process.env.IMEI_API_KEY || "",
  };
}

export async function integrationsPublicStatus(db: Db) {
  const sms = await getSmsIntegration(db);
  const imei = await getImeiIntegration(db);
  return {
    sms: {
      provider: sms.provider,
      apiUrl: sms.apiUrl,
      from: sms.from,
      accountSid: sms.accountSid,
      ...maskSecret(sms.apiKey),
    },
    imei: {
      provider: imei.provider,
      apiUrl: imei.apiUrl,
      ...maskSecret(imei.apiKey),
    },
  };
}

export async function updateSmsIntegration(
  db: Db,
  actor: Actor,
  input: Partial<SmsIntegration> & { clearKey?: boolean },
) {
  if (!permits(actor, "pricing.manage")) {
    throw new HttpError(403, "Only the owner or admin can change SMS keys.");
  }
  const current = await getSmsIntegration(db);
  const next: SmsIntegration = {
    provider: input.provider === "twilio" ? "twilio" : input.provider === "generic" ? "generic" : current.provider,
    apiUrl: input.apiUrl != null ? input.apiUrl.trim() : current.apiUrl,
    from: input.from != null ? input.from.trim() : current.from,
    accountSid: input.accountSid != null ? input.accountSid.trim() : current.accountSid,
    apiKey: input.clearKey ? "" : keepOrReplace(input.apiKey, current.apiKey),
  };
  if (next.provider === "twilio" && !next.accountSid) {
    throw new HttpError(400, "Twilio needs an Account SID.");
  }
  if (next.provider === "generic" && next.apiKey && !next.apiUrl) {
    throw new HttpError(400, "Enter the SMS API URL (POST endpoint).");
  }
  await putSetting(db, "integrations_sms", next);
  await audit(db, actor.id, "integrations.sms", "settings", "integrations_sms", {
    provider: next.provider,
    configured: Boolean(next.apiKey),
    apiUrl: next.apiUrl,
  });
  return integrationsPublicStatus(db);
}

export async function updateImeiIntegration(
  db: Db,
  actor: Actor,
  input: Partial<ImeiIntegration> & { clearKey?: boolean },
) {
  if (!permits(actor, "pricing.manage")) {
    throw new HttpError(403, "Only the owner or admin can change IMEI lookup keys.");
  }
  const current = await getImeiIntegration(db);
  const next: ImeiIntegration = {
    provider: "generic",
    apiUrl: input.apiUrl != null ? input.apiUrl.trim() : current.apiUrl,
    apiKey: input.clearKey ? "" : keepOrReplace(input.apiKey, current.apiKey),
  };
  if (next.apiKey && !next.apiUrl) {
    throw new HttpError(400, "Enter the IMEI lookup API URL.");
  }
  await putSetting(db, "integrations_imei", next);
  await audit(db, actor.id, "integrations.imei", "settings", "integrations_imei", {
    configured: Boolean(next.apiKey),
    apiUrl: next.apiUrl,
  });
  return integrationsPublicStatus(db);
}

export async function sendSmsViaProvider(
  db: Db,
  to: string,
  body: string,
  fromFallback: string,
): Promise<{ status: "submitted" | "failed" | "simulated"; providerId: string | null }> {
  const { assertNotTrainingBlocked } = await import("./training-mode.js");
  await assertNotTrainingBlocked(db, "sms");
  const sms = await getSmsIntegration(db);
  if (!sms.apiKey) {
    return { status: "simulated", providerId: null };
  }

  if (sms.provider === "twilio") {
    const sid = sms.accountSid.trim();
    if (!sid) return { status: "failed", providerId: null };
    const url = sms.apiUrl.trim() || `https://api.twilio.com/2010-04-01/Accounts/${sid}/Messages.json`;
    const auth = Buffer.from(`${sid}:${sms.apiKey}`).toString("base64");
    const form = new URLSearchParams({
      To: to,
      From: sms.from || fromFallback,
      Body: body,
    });
    const response = await fetch(url, {
      method: "POST",
      headers: {
        authorization: `Basic ${auth}`,
        "content-type": "application/x-www-form-urlencoded",
      },
      body: form.toString(),
    });
    let providerId: string | null = null;
    try {
      const json = (await response.json()) as { sid?: string; id?: string };
      providerId = json.sid ?? json.id ?? null;
    } catch {
      providerId = null;
    }
    return { status: response.ok ? "submitted" : "failed", providerId };
  }

  if (!sms.apiUrl) return { status: "simulated", providerId: null };
  const response = await fetch(sms.apiUrl, {
    method: "POST",
    headers: {
      authorization: `Bearer ${sms.apiKey}`,
      "content-type": "application/json",
    },
    body: JSON.stringify({ to, from: sms.from || fromFallback, body }),
  });
  let providerId: string | null = null;
  try {
    const json = (await response.json()) as { id?: string; sid?: string };
    providerId = json.id ?? json.sid ?? null;
  } catch {
    providerId = null;
  }
  return { status: response.ok ? "submitted" : "failed", providerId };
}

/** GSMA Luhn check for a 15-digit IMEI. */
export function imeiChecksumValid(imei: string): boolean {
  const digits = imei.replace(/\D/g, "");
  if (digits.length !== 15) return false;
  let sum = 0;
  for (let i = 0; i < 15; i += 1) {
    let n = Number(digits[i]);
    if (i % 2 === 1) {
      n *= 2;
      if (n > 9) n -= 9;
    }
    sum += n;
  }
  return sum % 10 === 0;
}

function pickString(source: Record<string, unknown>, keys: string[]) {
  for (const key of keys) {
    const value = source[key];
    if (typeof value === "string" && value.trim()) return value.trim();
    if (typeof value === "number" && Number.isFinite(value)) return String(value);
  }
  return "";
}

function flattenLookupPayload(payload: unknown): Record<string, unknown> {
  if (!payload || typeof payload !== "object") return {};
  const root = payload as Record<string, unknown>;
  const nested =
    (root.data && typeof root.data === "object" ? (root.data as Record<string, unknown>) : null) ??
    (root.result && typeof root.result === "object" ? (root.result as Record<string, unknown>) : null) ??
    (root.device && typeof root.device === "object" ? (root.device as Record<string, unknown>) : null) ??
    root;
  return { ...root, ...nested };
}

export async function lookupImei(db: Db, actor: Actor, rawImei: string) {
  const imei = rawImei.replace(/\D/g, "");
  if (imei.length < 14 || imei.length > 16) {
    throw new HttpError(400, "Enter a 15-digit IMEI.");
  }
  const validChecksum = imei.length === 15 ? imeiChecksumValid(imei) : false;
  const config = await getImeiIntegration(db);
  if (!config.apiKey || !config.apiUrl) {
    return {
      configured: false,
      imei,
      validChecksum,
      brand: "",
      model: "",
      modelName: "",
      carrier: "",
      raw: null,
      message: "Add an IMEI lookup API URL and key in Settings → Integrations.",
      lookedUpAt: nowIso(),
    };
  }

  const url = config.apiUrl.includes("{imei}")
    ? config.apiUrl.replaceAll("{imei}", encodeURIComponent(imei))
    : `${config.apiUrl}${config.apiUrl.includes("?") ? "&" : "?"}imei=${encodeURIComponent(imei)}`;

  let response: Response;
  try {
    response = await fetch(url, {
      method: "GET",
      headers: {
        authorization: `Bearer ${config.apiKey}`,
        "x-api-key": config.apiKey,
        accept: "application/json",
      },
    });
  } catch {
    throw new HttpError(502, "The IMEI lookup provider did not respond.");
  }

  if (!response.ok) {
    throw new HttpError(502, `IMEI lookup failed (${response.status}). Check the API URL and key.`);
  }

  let payload: unknown = null;
  try {
    payload = await response.json();
  } catch {
    throw new HttpError(502, "IMEI lookup returned a non-JSON response.");
  }

  const flat = flattenLookupPayload(payload);
  const brand = pickString(flat, ["brand", "make", "manufacturer", "oem", "Brand", "Manufacturer"]);
  const model = pickString(flat, ["model", "modelName", "name", "device", "Model", "model_name"]);
  const modelName = pickString(flat, ["modelName", "marketing_name", "marketingName", "name", "device_name"]);
  const carrier = pickString(flat, ["carrier", "network", "operator", "Carrier"]);

  await audit(db, actor.id, "imei.lookup", "imei", imei, { brand, model });

  return {
    configured: true,
    imei,
    validChecksum,
    brand,
    model: model || modelName,
    modelName: modelName || model,
    carrier,
    raw: payload,
    message: brand || model ? "IMEI details loaded." : "Lookup succeeded but no brand/model fields were found.",
    lookedUpAt: nowIso(),
  };
}
