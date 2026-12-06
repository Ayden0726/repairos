import { createHash, randomBytes, scrypt, timingSafeEqual } from "node:crypto";
import { promisify } from "node:util";
import type { Role } from "@workshop/domain";
import { can, type Permission } from "@workshop/domain";
import type { Db, Row } from "./db.js";

export { can };
export type { Permission };

/** Permission check that honours Actor.permissions when present (employee overrides). */
export function permits(
  actor: { role: Role; permissions?: readonly Permission[] },
  permission: Permission,
): boolean {
  if (actor.permissions) return actor.permissions.includes(permission);
  return can(actor.role, permission);
}

const scryptAsync = promisify(scrypt);

export class HttpError extends Error {
  constructor(
    public status: number,
    message: string,
    public details: Record<string, unknown> = {},
  ) {
    super(message);
  }
}

export type Actor = {
  id: string;
  name: string;
  email: string;
  role: Role;
  /** Effective permission set (role + custom templates + employee grant/deny). */
  permissions?: Permission[];
};

export function id(): string {
  return randomBytes(16).toString("hex");
}

export function nowIso(): string {
  return new Date().toISOString();
}

export function sha256(value: string): string {
  return createHash("sha256").update(value).digest("hex");
}

export function randomToken(): string {
  return randomBytes(32).toString("base64url");
}

const WEAK_PASSWORD_PATTERNS = [
  /^password/i,
  /^changeme/i,
  /^letmein/i,
  /^admin\d*$/i,
  /^workshop\d*$/i,
  /^123456789/,
  /^qwerty/i,
];

export function rejectInsecureOwnerPassword(password: string) {
  const trimmed = password.trim();
  if (trimmed.length < 10) throw new HttpError(400, "Use at least 10 characters for the owner password.");
  if (new Set(trimmed).size < 4) throw new HttpError(400, "Choose a password with more variety — not the same character repeated.");
  const lower = trimmed.toLowerCase();
  for (const pattern of WEAK_PASSWORD_PATTERNS) {
    if (pattern.test(lower)) {
      throw new HttpError(400, "That password is too common. Pick something unique to your shop.");
    }
  }
}

export async function hashPassword(password: string): Promise<string> {
  if (password.length < 10) throw new HttpError(400, "Use at least 10 characters.");
  if (password.length > 200) throw new HttpError(400, "That password is too long.");
  rejectInsecureOwnerPassword(password);
  const salt = randomBytes(16).toString("hex");
  const key = (await scryptAsync(password, salt, 32)) as Buffer;
  return `scrypt$${salt}$${key.toString("hex")}`;
}

export async function verifyPassword(password: string, stored: string): Promise<boolean> {
  const [scheme, salt, hex] = stored.split("$");
  if (scheme !== "scrypt" || !salt || !hex) return false;
  const key = (await scryptAsync(password, salt, 32)) as Buffer;
  const expected = Buffer.from(hex, "hex");
  if (key.length !== expected.length) return false;
  return timingSafeEqual(key, expected);
}

export function normalizePin(pin: string): string {
  return pin.replace(/\D/g, "");
}

export async function hashPin(pin: string): Promise<string> {
  const digits = normalizePin(pin);
  if (digits.length < 4 || digits.length > 6) throw new HttpError(400, "Use a 4–6 digit PIN.");
  if (/^(\d)\1+$/.test(digits)) throw new HttpError(400, "Choose a PIN that is not all the same digit.");
  if (digits === "1234" || digits === "0000" || digits === "1111" || digits === "2580") {
    throw new HttpError(400, "Choose a less obvious PIN.");
  }
  const salt = randomBytes(16).toString("hex");
  const key = (await scryptAsync(digits, salt, 32)) as Buffer;
  return `scrypt$${salt}$${key.toString("hex")}`;
}

export async function verifyPin(pin: string, stored: string | null | undefined): Promise<boolean> {
  if (!stored) return false;
  return verifyPassword(normalizePin(pin), stored);
}

export function brisbaneToday(date = new Date()): string {
  return new Intl.DateTimeFormat("en-CA", {
    timeZone: "Australia/Brisbane",
    year: "numeric",
    month: "2-digit",
    day: "2-digit",
  }).format(date);
}

export function brisbaneYear(date = new Date()): number {
  return Number(
    new Intl.DateTimeFormat("en-AU", { timeZone: "Australia/Brisbane", year: "numeric" }).format(date),
  );
}

export function formatDateOnly(isoDate: string | null | undefined): string {
  if (!isoDate) return "";
  const [year, month, day] = isoDate.slice(0, 10).split("-");
  if (!year || !month || !day) return isoDate;
  return `${day}/${month}/${year}`;
}

export function formatWhen(iso: string | null | undefined): string {
  if (!iso) return "";
  return new Intl.DateTimeFormat("en-AU", {
    timeZone: "Australia/Brisbane",
    day: "2-digit",
    month: "2-digit",
    year: "numeric",
    hour: "numeric",
    minute: "2-digit",
  }).format(new Date(iso));
}

export async function one<T = Row>(db: Db, text: string, params: unknown[] = []): Promise<T | null> {
  const rows = await db.query<T>(text, params);
  return rows[0] ?? null;
}

export async function many<T = Row>(db: Db, text: string, params: unknown[] = []): Promise<T[]> {
  return db.query<T>(text, params);
}

export async function audit(
  db: Db,
  actorId: string | null,
  action: string,
  entity: string,
  entityId: string | null,
  detail: unknown = {},
): Promise<void> {
  await db.query(`INSERT INTO audit_log(id, at, actor_id, action, entity, entity_id, detail) VALUES ($1,$2,$3,$4,$5,$6,$7)`, [
    id(),
    nowIso(),
    actorId,
    action,
    entity,
    entityId,
    JSON.stringify(detail),
  ]);
}

export function assertCan(actor: Actor, permission: Permission): void {
  if (!permits(actor, permission)) throw new HttpError(403, "You do not have permission to do that.");
}

export async function nextJobNumber(db: Db): Promise<string> {
  const rows = await db.query<{ value: number }>(
    `UPDATE sequences SET value = value + 1 WHERE name = 'job' RETURNING value`,
  );
  const value = Number(rows[0]?.value ?? 0);
  return `TB-${brisbaneYear()}-${String(value).padStart(6, "0")}`;
}

export function num(value: unknown): number {
  return typeof value === "number" ? value : Number(value ?? 0);
}

export function str(value: unknown): string {
  return value == null ? "" : String(value);
}

export type ListPagination = { limit: number; offset: number };

/** Parse limit/offset query params for list endpoints (defaults when omitted). */
export function parseListPagination(
  query: { limit?: string; offset?: string },
  opts?: { defaultLimit?: number; maxLimit?: number },
): ListPagination {
  const defaultLimit = opts?.defaultLimit ?? 100;
  const maxLimit = opts?.maxLimit ?? 500;
  const rawLimit = num(query.limit);
  const rawOffset = num(query.offset);
  const limit = rawLimit > 0 ? Math.min(Math.floor(rawLimit), maxLimit) : defaultLimit;
  const offset = rawOffset > 0 ? Math.min(Math.floor(rawOffset), 1_000_000) : 0;
  return { limit, offset };
}

export async function setting<T>(db: Db, key: string, fallback: T): Promise<T> {
  const row = await one<{ value: string }>(db, `SELECT value FROM settings WHERE key = $1`, [key]);
  if (!row) return fallback;
  return JSON.parse(row.value) as T;
}

export async function putSetting(db: Db, key: string, value: unknown): Promise<void> {
  await db.query(
    `INSERT INTO settings(key, value) VALUES ($1, $2)
     ON CONFLICT (key) DO UPDATE SET value = EXCLUDED.value`,
    [key, JSON.stringify(value)],
  );
}

export type ShopSettings = { name: string; phone: string; email: string; address: string; abn: string };
export type DiscountStackingRules = {
  allowPercentWithFixed: boolean;
  allowPercentWithPromo: boolean;
  allowFixedWithPromo: boolean;
  maxDiscountLines: number;
};

export type PricingSettings = {
  shopMarkupBps: number;
  defaultMarkupBps?: number;
  gstRegistered: boolean;
  gstRateBps: number;
  defaultLabourCents: number;
  discountStacking?: DiscountStackingRules;
};
export type DiagnosticSettings = { feeCents: number; policy: "apply_to_repair" | "keep_separate" };
export type NoticeSettings = { refurbishedPractice: boolean };
export type RetentionSettings = { photoDays: number; jobDays: number; financialDays: number };
export type SquareSettings = {
  accountVerifiedAt: string | null;
  terminalTestedAt: string | null;
  accessToken?: string;
  locationId?: string;
  environment?: "sandbox" | "production";
};

export const DEFAULT_SHOP: ShopSettings = {
  name: "Workshop",
  phone: "",
  email: "",
  address: "",
  abn: "",
};
export const DEFAULT_PRICING: PricingSettings = {
  shopMarkupBps: 1000,
  defaultMarkupBps: 1000,
  gstRegistered: true,
  gstRateBps: 1000,
  defaultLabourCents: 5000,
};
export const DEFAULT_DIAGNOSTIC: DiagnosticSettings = { feeCents: 3000, policy: "apply_to_repair" };
export const DEFAULT_NOTICES: NoticeSettings = { refurbishedPractice: true };
export const DEFAULT_RETENTION: RetentionSettings = { photoDays: 365, jobDays: 2555, financialDays: 2555 };
export const DEFAULT_SQUARE: SquareSettings = { accountVerifiedAt: null, terminalTestedAt: null };
