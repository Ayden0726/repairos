import { formatAud } from "@workshop/domain";
import bwipjs from "bwip-js";
import PDFDocument from "pdfkit";

function mm(value: number) {
  return (value * 72) / 25.4;
}

function bufferOf(doc: PDFKit.PDFDocument): Promise<Buffer> {
  return new Promise((resolve, reject) => {
    const chunks: Buffer[] = [];
    doc.on("data", (chunk: Buffer) => chunks.push(chunk));
    doc.on("end", () => resolve(Buffer.concat(chunks)));
    doc.on("error", reject);
    doc.end();
  });
}

export async function documentPdf(input: {
  shopName: string;
  title: string;
  subtitle: string;
  meta: string[];
  lines: { description: string; qty: number; amountCents: number; quality?: string }[];
  totals: { label: string; cents: number }[];
  notice?: string;
  terms?: string;
  /** Extended quote branding (light paper — never dark UI theme). */
  shop?: {
    phone?: string;
    email?: string;
    address?: string;
    abn?: string;
    website?: string;
  };
  accentColor?: string;
  footerText?: string;
  warrantyText?: string;
  options?: { label: string; description: string; totalCents: number; recommended?: boolean; selected?: boolean }[];
  customer?: { name?: string; phone?: string; email?: string };
  device?: { brand?: string; model?: string; fault?: string };
  revision?: number;
  issueDate?: string;
  expiryDate?: string;
  estimatedMinutes?: number;
  acceptance?: boolean;
}) {
  const doc = new PDFDocument({ size: "A4", margin: 48 });
  const accent = input.accentColor || "#E87A2E";

  doc.fillColor("#111").fontSize(18).text(input.shopName, { continued: false });
  if (input.shop) {
    doc.fontSize(9).fillColor("#444");
    const bits = [input.shop.address, input.shop.phone, input.shop.email, input.shop.abn ? `ABN ${input.shop.abn}` : "", input.shop.website]
      .filter(Boolean)
      .join(" · ");
    if (bits) doc.text(bits);
  }
  doc.moveDown(0.3);
  doc.fillColor(accent).fontSize(14).text(input.title);
  doc.fillColor("#111").fontSize(11).text(input.subtitle);
  doc.fontSize(9).fillColor("#444");
  for (const line of input.meta) doc.text(line);
  if (input.revision != null) doc.text(`Revision ${input.revision}`);
  if (input.issueDate) doc.text(`Issued ${input.issueDate}`);
  if (input.expiryDate) doc.text(`Valid until ${input.expiryDate}`);
  doc.moveDown(0.4);

  if (input.customer?.name || input.device?.model) {
    doc.fillColor("#111").fontSize(10).text("Customer & device", { underline: true });
    doc.fontSize(9).fillColor("#333");
    if (input.customer?.name) doc.text(`${input.customer.name}${input.customer.phone ? ` · ${input.customer.phone}` : ""}${input.customer.email ? ` · ${input.customer.email}` : ""}`);
    if (input.device) {
      doc.text(`${[input.device.brand, input.device.model].filter(Boolean).join(" ")}`);
      if (input.device.fault) doc.text(`Fault: ${input.device.fault}`);
    }
    doc.moveDown(0.4);
  }

  doc.fillColor("#111").fontSize(10).text("Items", { underline: true });
  doc.moveDown(0.2).fillColor("#111");
  for (const line of input.lines) {
    const label = line.quality ? `${line.description} (${line.quality})` : line.description;
    doc.fontSize(10).text(`${label}  × ${line.qty}`, { continued: true });
    doc.text(formatAud(line.amountCents), { align: "right" });
  }

  if (input.options && input.options.length > 0) {
    doc.moveDown(0.5).fillColor("#111").fontSize(10).text("Repair options", { underline: true });
    doc.moveDown(0.2);
    for (const opt of input.options) {
      const mark = opt.selected ? "● " : "○ ";
      const rec = opt.recommended ? " · Recommended" : "";
      doc.fontSize(10).fillColor("#111").text(`${mark}${opt.label}${rec}`, { continued: true });
      doc.text(formatAud(opt.totalCents), { align: "right" });
      if (opt.description) doc.fontSize(8).fillColor("#555").text(opt.description);
    }
  }

  doc.moveDown(0.5).fillColor("#111");
  for (const total of input.totals) {
    const isMain = /total|balance/i.test(total.label);
    doc.fontSize(isMain ? 12 : 10).fillColor(isMain ? accent : "#111").text(`${total.label}  ${formatAud(total.cents)}`);
  }

  if (input.estimatedMinutes) {
    doc.moveDown(0.3).fontSize(9).fillColor("#444").text(`Estimated repair time: ~${input.estimatedMinutes} minutes`);
  }

  if (input.warrantyText) {
    doc.moveDown().fontSize(9).fillColor("#111").text("Warranty");
    doc.fontSize(8).fillColor("#333").text(input.warrantyText);
  }
  if (input.notice) {
    doc.moveDown().fontSize(9).fillColor("#111").text("Repair notice");
    doc.fontSize(9).fillColor("#333").text(input.notice);
  }
  if (input.terms) {
    doc.moveDown().fontSize(9).fillColor("#111").text("Repair terms");
    doc.fontSize(8).fillColor("#333").text(input.terms);
  }
  if (input.footerText) {
    doc.moveDown().fontSize(8).fillColor("#666").text(input.footerText);
  }

  if (input.acceptance) {
    doc.moveDown(1).fillColor("#111").fontSize(10).text("Customer acceptance");
    doc.fontSize(9).fillColor("#333").text("I accept the selected repair option, pricing, and terms on this quote.");
    doc.moveDown(0.8);
    doc.text("Name: ______________________________     Date: ____ / ____ / ________");
    doc.moveDown(0.8);
    doc.text("Signature: ________________________________________________");
  }

  return bufferOf(doc);
}

export async function labelPdf(input: { widthMm: number; heightMm: number; title: string; code: string; lines: string[] }) {
  const png = await bwipjs.toBuffer({ bcid: "code128", text: input.code, scale: 2, height: 8, includetext: false });
  const width = mm(input.widthMm);
  const height = mm(input.heightMm);
  const doc = new PDFDocument({ size: [width, height], margin: 0, autoFirstPage: true, compress: false });
  doc.fontSize(7).text(input.title, 4, 2, { width: width - 8, height: 9, lineBreak: false });
  doc.image(png, 4, 12, { fit: [width - 8, 28] });
  doc.fontSize(8).text(input.code, 4, 42, { width: width - 8, height: 10, lineBreak: false });
  doc.fontSize(6).text(input.lines.filter(Boolean).join(" · "), 4, 54, { width: width - 8, height: height - 58, lineBreak: false });
  const buf = await bufferOf(doc);
  if (buf.includes(Buffer.from("/Count 2"))) throw new Error("Label spilled onto a second page.");
  return buf;
}

export const LABEL_JOB = { widthMm: 62, heightMm: 29 };
export const LABEL_REFURB = { widthMm: 90, heightMm: 29 };
export const LABEL_TEST = { widthMm: 62, heightMm: 30 };

/** Signed customer consent / repair authorisation PDF. */
export async function consentPdf(input: {
  shopName: string;
  shop?: { phone?: string; email?: string; address?: string; abn?: string };
  documentReference: string;
  consentType: string;
  jobNumber: string;
  customerName: string;
  device: string;
  fault: string;
  repairScope?: string;
  pricingLabel?: string;
  pricingCents?: number;
  termsTitle: string;
  termsBody: string;
  termsVersion: number;
  warnings: { title: string; description: string }[];
  acknowledgements?: string[];
  signerName: string;
  signedAt: string;
  signingMethod: string;
  documentHash: string;
  signaturePngBase64?: string | null;
}) {
  const doc = new PDFDocument({ size: "A4", margin: 48 });
  const accent = "#F08460";

  doc.fillColor("#111").fontSize(18).text(input.shopName || "TechBench NQ");
  if (input.shop) {
    doc.fontSize(9).fillColor("#444");
    const bits = [input.shop.address, input.shop.phone, input.shop.email, input.shop.abn ? `ABN ${input.shop.abn}` : ""]
      .filter(Boolean)
      .join(" · ");
    if (bits) doc.text(bits);
  }
  doc.moveDown(0.4);
  doc.fillColor(accent).fontSize(14).text("Signed repair consent");
  doc.fillColor("#111").fontSize(10).text(`Document ${input.documentReference}`);
  doc.fontSize(9).fillColor("#444");
  doc.text(`Consent type: ${input.consentType}`);
  doc.text(`Repair ticket: ${input.jobNumber}`);
  doc.text(`Customer: ${input.customerName}`);
  doc.text(`Device: ${input.device}`);
  if (input.fault) doc.text(`Reported fault: ${input.fault}`);
  if (input.repairScope) doc.text(`Repair scope: ${input.repairScope}`);
  if (input.pricingLabel) {
    doc.text(
      input.pricingCents != null
        ? `${input.pricingLabel}: ${formatAud(input.pricingCents)}`
        : input.pricingLabel,
    );
  }
  doc.moveDown(0.5);

  if (input.warnings.length > 0) {
    doc.fillColor("#111").fontSize(11).text("Acknowledged warnings", { underline: true });
    doc.moveDown(0.2);
    for (const warning of input.warnings) {
      doc.fontSize(10).fillColor("#111").text(`• ${warning.title}`);
      if (warning.description) doc.fontSize(8).fillColor("#444").text(warning.description);
    }
    doc.moveDown(0.4);
  }

  doc.fillColor("#111").fontSize(11).text(input.termsTitle || "Repair terms", { underline: true });
  doc.fontSize(8).fillColor("#333").text(input.termsBody || "", { align: "left" });
  doc.moveDown(0.3).fontSize(8).fillColor("#666").text(`Terms version ${input.termsVersion}`);

  doc.moveDown(0.6);
  doc.fillColor("#111").fontSize(11).text("Customer acknowledgement", { underline: true });
  doc.fontSize(9).fillColor("#333");
  doc.text(`Signed by: ${input.signerName}`);
  doc.text(`Date/time (Australia/Brisbane record): ${input.signedAt}`);
  doc.text(`Signing method: ${input.signingMethod}`);
  doc.text(`Integrity hash (SHA-256): ${input.documentHash}`);
  if (input.acknowledgements && input.acknowledgements.length > 0) {
    doc.text(`Acknowledgements: ${input.acknowledgements.join(", ")}`);
  }

  if (input.signaturePngBase64) {
    try {
      const raw = input.signaturePngBase64.includes(",")
        ? input.signaturePngBase64.split(",")[1]
        : input.signaturePngBase64;
      const buf = Buffer.from(raw || "", "base64");
      if (buf.length > 32 && buf.length < 2_500_000) {
        doc.moveDown(0.5).fontSize(10).fillColor("#111").text("Signature");
        doc.image(buf, { fit: [280, 100] });
      }
    } catch {
      doc.moveDown(0.3).fontSize(9).fillColor("#666").text("(Signature image could not be embedded.)");
    }
  }

  doc.moveDown(1).fontSize(8).fillColor("#666").text(
    "This document is a record of the customer’s consent for the stated repair scope. It does not waive Australian Consumer Law rights.",
  );

  return bufferOf(doc);
}
