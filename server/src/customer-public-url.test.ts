import { afterEach, describe, expect, it } from "vitest";
import {
  assertValidSignatureImage,
} from "./consent.js";
import { buildConsentSigningLink, resolveCustomerPublicBase } from "./customer-public-url.js";
import QRCode from "qrcode";

const ORIGINAL = { ...process.env };

afterEach(() => {
  for (const key of Object.keys(process.env)) {
    if (!(key in ORIGINAL)) delete process.env[key];
  }
  Object.assign(process.env, ORIGINAL);
});

describe("customer public URL", () => {
  it("prefers CUSTOMER_PUBLIC_URL over LAN fallback", () => {
    process.env.CUSTOMER_PUBLIC_URL = "https://consent.techbenchnq.example";
    delete process.env.CUSTOMER_BASE_URL;
    const base = resolveCustomerPublicBase({ requestHost: "10.0.0.5:4781", requestProto: "http" });
    expect(base.baseUrl).toBe("https://consent.techbenchnq.example");
    expect(base.publicConfigured).toBe(true);
    expect(base.localOnly).toBe(false);
  });

  it("falls back to request host when public URL is unset", () => {
    delete process.env.CUSTOMER_PUBLIC_URL;
    delete process.env.CUSTOMER_BASE_URL;
    const base = resolveCustomerPublicBase({ requestHost: "192.168.1.20:4781", requestProto: "http" });
    expect(base.baseUrl).toBe("http://192.168.1.20:4781");
    expect(base.publicConfigured).toBe(false);
    expect(base.localOnly).toBe(true);
  });

  it("builds a signing URL and QR payload", async () => {
    process.env.CUSTOMER_PUBLIC_URL = "https://consent.example";
    const link = await buildConsentSigningLink("tok_test_abc");
    expect(link.signingUrl).toBe("https://consent.example/consent/tok_test_abc");
    expect(link.qrDataUrl.startsWith("data:image/png;base64,")).toBe(true);
    expect(link.smsAllowed).toBe(true);
  });
});

describe("signature image validation", () => {
  it("rejects non-image payloads", () => {
    expect(() => assertValidSignatureImage("not-a-signature")).toThrow(/valid signature/i);
    expect(() => assertValidSignatureImage("data:image/png;base64,@@@")).toThrow();
  });

  it("accepts a real PNG data URL", async () => {
    const dataUrl = await QRCode.toDataURL("workshop-os-signature-fixture", { width: 160, margin: 1 });
    expect(assertValidSignatureImage(dataUrl)).toContain("data:image/png;base64,");
  });
});
