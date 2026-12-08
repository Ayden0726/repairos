import { readFileSync } from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

export type AppVersion = {
  product: string;
  majorLine: string;
  version: string;
  codename: string;
  released: string;
  apiCompatibility: string;
};

/** Fail-closed fallback must never advertise a legacy v2 line in production builds. */
const fallback: AppVersion = {
  product: "Workshop OS",
  majorLine: "v3",
  version: "3.1.2",
  codename: "Stability & Completion",
  released: "2026-12-08",
  apiCompatibility: "3.1",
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
      if (!raw.version || !String(raw.version).trim()) {
        throw new Error(`VERSION.json at ${file} is missing version`);
      }
      return {
        product: raw.product ?? fallback.product,
        majorLine: raw.majorLine ?? fallback.majorLine,
        version: String(raw.version).trim(),
        codename: raw.codename ?? fallback.codename,
        released: raw.released ?? fallback.released,
        apiCompatibility: raw.apiCompatibility ?? fallback.apiCompatibility,
      };
    } catch {
      /* try next */
    }
  }
  if (process.env.NODE_ENV === "production" || process.env.WORKSHOPOS_REQUIRE_VERSION === "1") {
    throw new Error(
      "VERSION.json not found. Refusing to start with an unknown Workshop OS version. Mount VERSION.json or set WORKSHOPOS_REQUIRE_VERSION=0 for emergency recovery.",
    );
  }
  return fallback;
}

export const APP_VERSION = loadVersion();

export const BUILD_COMMIT =
  process.env.WORKSHOPOS_GIT_SHA?.trim() ||
  process.env.GIT_COMMIT?.trim() ||
  process.env.SOURCE_COMMIT?.trim() ||
  "";

export const BUILD_DATE_UTC =
  process.env.WORKSHOPOS_BUILD_DATE?.trim() ||
  process.env.BUILD_DATE?.trim() ||
  "";

export function versionLabel(v: AppVersion = APP_VERSION): string {
  return `${v.version} — ${v.codename}`;
}

export function versionPayload() {
  return {
    product: APP_VERSION.product,
    service: "workshop-os",
    majorLine: APP_VERSION.majorLine,
    version: APP_VERSION.version,
    codename: APP_VERSION.codename,
    versionLabel: versionLabel(),
    apiCompatibility: APP_VERSION.apiCompatibility,
    released: APP_VERSION.released,
    buildCommit: BUILD_COMMIT || null,
    buildDateUtc: BUILD_DATE_UTC || null,
  };
}
