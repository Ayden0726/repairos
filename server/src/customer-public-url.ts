/**
 * Resolve the customer-facing HTTPS base used for consent / status links.
 * Keep this separate from the internal LAN API bind address.
 */
import QRCode from "qrcode";

export type CustomerPublicBase = {
  baseUrl: string;
  /** True when CUSTOMER_PUBLIC_URL or CUSTOMER_BASE_URL is set. */
  publicConfigured: boolean;
  /** True when the URL is not HTTPS (or insecure links are explicitly allowed). */
  localOnly: boolean;
};

export function resolveCustomerPublicBase(opts?: {
  requestProto?: string;
  requestHost?: string;
}): CustomerPublicBase {
  const explicit = (
    process.env.CUSTOMER_PUBLIC_URL ||
    process.env.CUSTOMER_BASE_URL ||
    ""
  )
    .trim()
    .replace(/\/$/, "");
  if (explicit) {
    const httpsOk =
      explicit.startsWith("https://") || process.env.ALLOW_INSECURE_CUSTOMER_LINKS === "1";
    return {
      baseUrl: explicit,
      publicConfigured: true,
      localOnly: !httpsOk && !explicit.startsWith("https://"),
    };
  }
  const port = process.env.PORT ?? "4781";
  const host = (opts?.requestHost || `127.0.0.1:${port}`).replace(/\/$/, "");
  const proto = (opts?.requestProto || "http").replace(/:$/, "");
  return {
    baseUrl: `${proto}://${host}`,
    publicConfigured: false,
    localOnly: true,
  };
}

export type ConsentSigningLink = CustomerPublicBase & {
  signingUrl: string;
  qrDataUrl: string;
  smsAllowed: boolean;
};

export async function buildConsentSigningLink(
  token: string,
  opts?: { requestProto?: string; requestHost?: string },
): Promise<ConsentSigningLink> {
  const base = resolveCustomerPublicBase(opts);
  const signingUrl = `${base.baseUrl}/consent/${encodeURIComponent(token)}`;
  const qrDataUrl = await QRCode.toDataURL(signingUrl, { margin: 1, width: 280 });
  return {
    ...base,
    signingUrl,
    qrDataUrl,
    smsAllowed: signingUrl.startsWith("https://"),
  };
}
