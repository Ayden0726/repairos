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
  lines: { description: string; qty: number; amountCents: number }[];
  totals: { label: string; cents: number }[];
  notice?: string;
  terms?: string;
}) {
  const doc = new PDFDocument({ size: "A4", margin: 48 });
  doc.fontSize(18).text(input.shopName, { continued: false });
  doc.fontSize(13).text(input.title);
  doc.fontSize(10).fillColor("#444").text(input.subtitle);
  doc.moveDown(0.4);
  for (const line of input.meta) doc.text(line);
  doc.moveDown(0.6).fillColor("#111");
  for (const line of input.lines) {
    doc.text(`${line.description}  × ${line.qty}`, { continued: true });
    doc.text(formatAud(line.amountCents), { align: "right" });
  }
  doc.moveDown(0.4);
  for (const total of input.totals) {
    doc.fontSize(11).text(`${total.label}  ${formatAud(total.cents)}`);
  }
  if (input.notice) {
    doc.moveDown().fontSize(9).text("Repair notice");
    doc.fontSize(10).text(input.notice);
  }
  if (input.terms) {
    doc.moveDown().fontSize(9).text("Repair terms");
    doc.fontSize(9).text(input.terms);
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
