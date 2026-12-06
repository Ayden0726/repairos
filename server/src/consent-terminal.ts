/**
 * Square Terminal consent actions (SIGNATURE / CONFIRMATION) with QR fallback.
 * Uses official CreateTerminalAction — never invents unsupported fields.
 */
import type { Db } from "./db.js";
import {
  createConsentRequest,
  finalizeConsentSignature,
  type ConsentType,
} from "./consent.js";
import { buildConsentSigningLink } from "./customer-public-url.js";
import { getSquareCredentials, pickSquareDeviceId, squareHost } from "./square.js";
import { HttpError, assertCan, audit, id, nowIso, one, str, type Actor } from "./util.js";

export type TerminalConsentResult =
  | {
      mode: "square_terminal";
      consentId: string;
      actionId: string;
      status: string;
      deviceId: string;
    }
  | {
      mode: "qr_fallback";
      consentId: string;
      signingToken: string;
      signingUrl: string;
      qrDataUrl: string;
      publicConfigured: boolean;
      localOnly: boolean;
      reason: string;
    };

async function squareFetch(
  creds: { accessToken: string; environment: "sandbox" | "production" },
  path: string,
  init?: RequestInit,
) {
  const response = await fetch(`${squareHost(creds.environment)}${path}`, {
    ...init,
    headers: {
      Authorization: `Bearer ${creds.accessToken}`,
      "Content-Type": "application/json",
      "Square-Version": "2025-10-16",
      ...(init?.headers ?? {}),
    },
  });
  const json = (await response.json().catch(() => ({}))) as Record<string, unknown>;
  return { ok: response.ok, status: response.status, json };
}

/** Prefer Terminal SIGNATURE when a paired device + token exist; otherwise QR. */
export async function requestConsentWithTerminalFallback(
  db: Db,
  actor: Actor,
  input: {
    jobId: string;
    consentType: ConsentType;
    deviceId?: string;
    title?: string;
    body?: string;
    deviceCategory?: string;
    conditionFlags?: string[];
  },
): Promise<TerminalConsentResult> {
  assertCan(actor, "jobs.edit");
  const creds = await getSquareCredentials(db);
  const deviceId = str(input.deviceId).trim() || str((await pickSquareDeviceId(db)) ?? "").trim();

  if (!creds.accessToken || !deviceId || deviceId.startsWith("code_")) {
    const created = await createConsentRequest(db, actor, {
      jobId: input.jobId,
      consentType: input.consentType,
      method: "qr_web",
      deviceCategory: input.deviceCategory,
      conditionFlags: input.conditionFlags,
    });
    const link = await buildConsentSigningLink(created.signingToken);
    return {
      mode: "qr_fallback",
      consentId: created.consent.id,
      signingToken: created.signingToken,
      signingUrl: link.signingUrl,
      qrDataUrl: link.qrDataUrl,
      publicConfigured: link.publicConfigured,
      localOnly: link.localOnly,
      reason: !creds.accessToken
        ? "Square is not connected. Use the QR signing link."
        : "No paired Square Terminal available. Use the QR signing link.",
    };
  }

  const created = await createConsentRequest(db, actor, {
    jobId: input.jobId,
    consentType: input.consentType,
    method: "square_terminal",
    deviceCategory: input.deviceCategory,
    conditionFlags: input.conditionFlags,
  });

  const idempotencyKey = id();
  const title = (input.title ?? "Repair consent").slice(0, 30);
  const body = (input.body ?? "Please review and sign to authorise this repair.").slice(0, 250);
  const { ok, status, json } = await squareFetch(creds, "/v2/terminals/actions", {
    method: "POST",
    body: JSON.stringify({
      idempotency_key: idempotencyKey,
      action: {
        device_id: deviceId,
        type: "SIGNATURE",
        signature_options: { title, body },
      },
    }),
  });

  if (!ok) {
    // Capability / beta / auth failures → keep consent pending and hand staff the QR token.
    await audit(db, actor.id, "consent.terminal_fallback", "consent_request", created.consent.id, {
      httpStatus: status,
      error: json,
    });
    const link = await buildConsentSigningLink(created.signingToken);
    return {
      mode: "qr_fallback",
      consentId: created.consent.id,
      signingToken: created.signingToken,
      signingUrl: link.signingUrl,
      qrDataUrl: link.qrDataUrl,
      publicConfigured: link.publicConfigured,
      localOnly: link.localOnly,
      reason:
        "Terminal signing is unavailable. Ask the customer to scan this QR code to review and sign their repair consent.",
    };
  }

  const action = (json.action ?? json) as { id?: string; status?: string };
  const actionId = str(action.id);
  if (!actionId) {
    const link = await buildConsentSigningLink(created.signingToken);
    return {
      mode: "qr_fallback",
      consentId: created.consent.id,
      signingToken: created.signingToken,
      signingUrl: link.signingUrl,
      qrDataUrl: link.qrDataUrl,
      publicConfigured: link.publicConfigured,
      localOnly: link.localOnly,
      reason: "Terminal did not return an action id. Use the QR signing link.",
    };
  }

  await db.query(
    `UPDATE consent_requests SET square_device_id = $2, square_action_id = $3, updated_at = $4 WHERE id = $1`,
    [created.consent.id, deviceId, actionId, nowIso()],
  );
  await audit(db, actor.id, "consent.terminal_signature", "consent_request", created.consent.id, {
    actionId,
    deviceId,
  });

  return {
    mode: "square_terminal",
    consentId: created.consent.id,
    actionId,
    status: str(action.status || "PENDING"),
    deviceId,
  };
}

/** Poll Terminal action; on COMPLETED with signature, mark consent signed. */
export async function syncTerminalConsentAction(db: Db, actor: Actor, consentId: string) {
  assertCan(actor, "jobs.edit");
  const row = await one(db, `SELECT * FROM consent_requests WHERE id = $1`, [consentId]);
  if (!row) throw new HttpError(404, "Consent request not found.");
  if (str(row.status) !== "pending") return { consentId, status: str(row.status) };
  const actionId = row.square_action_id == null ? "" : str(row.square_action_id);
  if (!actionId) throw new HttpError(400, "This consent was not sent to a Terminal.");

  const creds = await getSquareCredentials(db);
  const { ok, json } = await squareFetch(creds, `/v2/terminals/actions/${encodeURIComponent(actionId)}`);
  if (!ok) throw new HttpError(502, "Could not read Terminal action status.");
  const action = (json.action ?? json) as {
    status?: string;
    signature_options?: { signature?: Array<{ image_type?: string; data?: string }> };
  };
  const status = str(action.status).toUpperCase();
  if (status !== "COMPLETED") return { consentId, status: status || "PENDING" };

  const sig = action.signature_options?.signature?.[0];
  const data = sig?.data ? str(sig.data) : "";
  if (!data) {
    throw new HttpError(409, "Terminal completed without a signature image.");
  }
  const mime = str(sig?.image_type || "image/png").includes("jpeg") ? "image/jpeg" : "image/png";
  const image = data.startsWith("data:") ? data : `data:${mime};base64,${data}`;
  const finalized = await finalizeConsentSignature(db, consentId, {
    signerName: str(row.signer_name || "Terminal customer"),
    signatureImage: image,
    method: "square_terminal",
    actorId: actor.id,
    // Terminal shows a short body only — acknowledgements are captured on QR when required.
    requireAcknowledgements: false,
  });
  await audit(db, actor.id, "consent.terminal_signed", "consent_request", consentId, {
    actionId,
    integrityHash: finalized.integrityHash,
  });
  return { consentId, status: "signed" };
}
