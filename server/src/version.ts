import { readFileSync } from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

export type AppVersion = {
  product: string;
  majorLine: string;
  version: string;
  codename: string;
  released: string;
};

const fallback: AppVersion = {
  product: "Workshop OS",
  majorLine: "v2",
  version: "2.0.1",
  codename: "Fresh Bench",
  released: "2026-11-26",
};

function loadVersion(): AppVersion {
  const candidates = [
    path.resolve(process.cwd(), "VERSION.json"),
    path.resolve(path.dirname(fileURLToPath(import.meta.url)), "../../VERSION.json"),
    path.resolve(path.dirname(fileURLToPath(import.meta.url)), "../../../VERSION.json"),
  ];
  for (const file of candidates) {
    try {
      const raw = JSON.parse(readFileSync(file, "utf8")) as Partial<AppVersion>;
      return {
        product: raw.product ?? fallback.product,
        majorLine: raw.majorLine ?? fallback.majorLine,
        version: raw.version ?? fallback.version,
        codename: raw.codename ?? fallback.codename,
        released: raw.released ?? fallback.released,
      };
    } catch {
      /* try next */
    }
  }
  return fallback;
}

export const APP_VERSION = loadVersion();

export function versionLabel(v: AppVersion = APP_VERSION): string {
  return `${v.version} — ${v.codename}`;
}
