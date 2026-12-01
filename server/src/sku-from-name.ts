/**
 * Build a compact SKU from part name / models / grade.
 * Example: "iPhone 15 Pro soft OLED screen" → IP15PSCRSO
 */

const PART_TYPES: { pattern: RegExp; code: string }[] = [
  { pattern: /\b(screen|display|lcd|oled|digitizer)\b/i, code: "SCR" },
  { pattern: /\b(battery|batt)\b/i, code: "BAT" },
  { pattern: /\b(charging\s*port|charge\s*port|usb[-\s]?c|lightning|dock)\b/i, code: "CHG" },
  { pattern: /\b(back\s*glass|rear\s*glass|housing\s*glass)\b/i, code: "BG" },
  { pattern: /\b(frame|chassis|midframe)\b/i, code: "FRM" },
  { pattern: /\b(camera|cam)\b/i, code: "CAM" },
  { pattern: /\b(speaker|earpiece|loud\s*speaker)\b/i, code: "SPK" },
  { pattern: /\b(mic|microphone)\b/i, code: "MIC" },
  { pattern: /\b(flex|cable)\b/i, code: "FLX" },
  { pattern: /\b(button|power\s*button|volume)\b/i, code: "BTN" },
  { pattern: /\b(sim\s*tray|tray)\b/i, code: "TRAY" },
  { pattern: /\b(adhesive|seal|gasket)\b/i, code: "ADH" },
  { pattern: /\b(glass\s*only|lens)\b/i, code: "GLS" },
  { pattern: /\b(motherboard|logic\s*board|board)\b/i, code: "MB" },
  { pattern: /\b(vibrator|taptic|haptic)\b/i, code: "VIB" },
];

const VARIANTS: { pattern: RegExp; code: string }[] = [
  { pattern: /\bsoft\s*oled\b|\bsoled\b/i, code: "SO" },
  { pattern: /\bhard\s*oled\b|\bholed\b/i, code: "HO" },
  { pattern: /\bincell\b/i, code: "INC" },
  { pattern: /\boled\b/i, code: "OLED" },
  { pattern: /\blcd\b/i, code: "LCD" },
  { pattern: /\btft\b/i, code: "TFT" },
  { pattern: /\boem\b/i, code: "OEM" },
  { pattern: /\baftermarket\b/i, code: "AM" },
  { pattern: /\brefurb(ished)?\b/i, code: "REF" },
  { pattern: /\boriginal\b/i, code: "ORG" },
  { pattern: /\bpremium\b/i, code: "PRM" },
  { pattern: /\bbudget|economy\b/i, code: "ECO" },
  { pattern: /\bgenuine\b/i, code: "GEN" },
];

function collapseModelToken(raw: string): string {
  let t = raw.toUpperCase().replace(/[^A-Z0-9]/g, "");
  // Common suffixes
  t = t
    .replace(/PROMAX/g, "PM")
    .replace(/PLUS/g, "P")
    .replace(/ULTRA/g, "U")
    .replace(/MAX/g, "M")
    .replace(/PRO/g, "P")
    .replace(/MINI/g, "MN")
    .replace(/FE\b/g, "FE")
    .replace(/AIR/g, "AIR");
  return t;
}

function extractDeviceCode(text: string): string {
  const lower = text.toLowerCase();

  // iPhone 15 Pro Max / iPhone 13 / iPad Pro 12.9
  const iphone = lower.match(/\biphone\s*(\d{1,2})\s*(pro\s*max|pro|plus|mini|max)?/i);
  if (iphone) {
    const num = iphone[1]!;
    const suffix = collapseModelToken(iphone[2] ?? "");
    return `IP${num}${suffix}`;
  }

  const ipad = lower.match(/\bipad\s*(pro|air|mini)?\s*([\d.]+)?/i);
  if (ipad) {
    const kind = collapseModelToken(ipad[1] ?? "");
    const ver = (ipad[2] ?? "").replace(/\./g, "");
    return `IPAD${kind}${ver}`;
  }

  const galaxy = lower.match(/\b(?:samsung\s*)?(?:galaxy\s*)?([aszn]?)\s?(\d{1,2})\s*(fe|ultra|plus|\+|pro)?/i);
  if (galaxy && (/\bgalaxy\b|\bsamsung\b|\bs\d{2}\b|\ba\d{2}\b/i.test(lower))) {
    const series = (galaxy[1] || "S").toUpperCase();
    const num = galaxy[2]!;
    const suffix = collapseModelToken((galaxy[3] ?? "").replace("+", "PLUS"));
    return `SG${series}${num}${suffix}`;
  }

  const pixel = lower.match(/\bpixel\s*(\d{1,2})\s*(pro\s*xl|pro|a|xl)?/i);
  if (pixel) {
    const num = pixel[1]!;
    const suffix = collapseModelToken(pixel[2] ?? "");
    return `PX${num}${suffix}`;
  }

  // Generic: take first chunk that looks like a model (letters+digits)
  const generic = text.match(/\b([A-Za-z]{1,6}\s*\d{1,3}[A-Za-z]*)\b/);
  if (generic) return collapseModelToken(generic[1]!).slice(0, 10);

  // Fallback: first consonants/letters of first two words
  const words = text
    .replace(/[^A-Za-z0-9\s]/g, " ")
    .split(/\s+/)
    .filter(Boolean)
    .slice(0, 2);
  return words.map((w) => w.slice(0, 3).toUpperCase()).join("").slice(0, 8) || "PART";
}

function extractPartCode(text: string): string {
  for (const row of PART_TYPES) {
    if (row.pattern.test(text)) return row.code;
  }
  // First meaningful word that isn't a brand/model noise word
  const noise = /^(iphone|ipad|samsung|galaxy|pixel|apple|soft|hard|oled|lcd|pro|max|plus|mini|for|the|a|an)$/i;
  const word = text
    .split(/[^A-Za-z0-9]+/)
    .map((w) => w.trim())
    .find((w) => w.length >= 3 && !noise.test(w) && !/^\d+$/.test(w));
  return word ? word.slice(0, 4).toUpperCase() : "PRT";
}

function extractVariantCode(text: string, partCode: string): string {
  for (const row of VARIANTS) {
    if (row.pattern.test(text)) {
      // Avoid duplicating LCD/OLED in both part and variant when part is already SCR
      if (partCode === "SCR" && (row.code === "OLED" || row.code === "LCD")) return row.code === "OLED" ? "OLED" : "LCD";
      return row.code;
    }
  }
  return "";
}

/** Core SKU stem without uniqueness suffix. Always uppercase A-Z0-9. */
export function skuStemFromName(input: { name: string; models?: string; grade?: string }): string {
  const text = [input.name, input.models ?? "", input.grade ?? ""].filter(Boolean).join(" ").trim();
  if (!text) return "PART";

  const device = extractDeviceCode(text);
  const part = extractPartCode(text);
  const variant = extractVariantCode(text, part);

  let stem = `${device}${part}${variant}`.toUpperCase().replace(/[^A-Z0-9]/g, "");
  if (stem.length < 4) stem = `P${stem}`;
  // Cap length for labels / barcodes
  if (stem.length > 18) stem = stem.slice(0, 18);
  return stem;
}

/** Allocate a unique SKU: stem, stem2, stem3… */
export async function allocateSkuFromName(
  exists: (sku: string) => Promise<boolean>,
  input: { name: string; models?: string; grade?: string },
): Promise<string> {
  const stem = skuStemFromName(input);
  for (let n = 0; n < 50; n++) {
    const candidate = n === 0 ? stem : `${stem}${n + 1}`;
    if (!(await exists(candidate))) return candidate;
  }
  // Last resort
  for (let attempt = 0; attempt < 12; attempt++) {
    const fallback = `${stem}${Math.random().toString(36).slice(2, 5).toUpperCase()}`;
    if (!(await exists(fallback))) return fallback;
  }
  throw new Error("Could not allocate a unique SKU.");
}
