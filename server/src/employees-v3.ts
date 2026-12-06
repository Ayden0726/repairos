/**
 * Workshop OS 3.0 — personal employee accounts foundation.
 */
import { randomBytes } from "node:crypto";
import {
  parsePermissionOverrides,
  resolveEffectivePermissions,
  type Permission,
  type Role,
} from "@workshop/domain";
import type { Db, Row } from "./db.js";
import {
  HttpError,
  assertCan,
  audit,
  hashPassword,
  hashPin,
  id,
  many,
  nowIso,
  num,
  one,
  str,
  verifyPassword,
  type Actor,
} from "./util.js";

/** Roles assignable when creating/inviting staff (never owner). */
export const STAFF_ROLES = [
  "admin",
  "manager",
  "counter",
  "technician",
  "inventory",
  "accounts",
  "trainee",
] as const;
export type StaffRole = (typeof STAFF_ROLES)[number];

const ACCOUNT_STATUSES = ["active", "disabled", "locked"] as const;
export type AccountStatus = (typeof ACCOUNT_STATUSES)[number];

export type CreateEmployeeInput = {
  firstName: string;
  lastName: string;
  displayName?: string;
  username?: string;
  email: string;
  phone?: string;
  role: Role;
  employeeNumber?: string;
  locationIds?: string[];
  permissionOverrides?: Record<string, unknown>;
  financialLimits?: Record<string, unknown>;
  pinEnabled?: boolean;
  photoPath?: string;
};

export type UpdateEmployeePatch = {
  firstName?: string;
  lastName?: string;
  displayName?: string | null;
  username?: string | null;
  email?: string;
  phone?: string | null;
  role?: Role;
  employeeNumber?: string | null;
  locationIds?: string[];
  permissionOverrides?: Record<string, unknown>;
  financialLimits?: Record<string, unknown>;
  pinEnabled?: boolean;
  photoPath?: string | null;
  accountStatus?: AccountStatus;
};

function generateTempPassword(): string {
  // 22 chars base64url from 16 random bytes — comfortably above 16.
  return randomBytes(16).toString("base64url");
}

function expiresInHours(hours: number): string {
  return new Date(Date.now() + hours * 60 * 60 * 1000).toISOString();
}

function displayNameOf(first: string, last: string, display?: string | null): string {
  const trimmed = str(display).trim();
  if (trimmed) return trimmed;
  return `${first} ${last}`.trim();
}

function parseJsonObject(raw: unknown, fallback: Record<string, unknown> = {}): Record<string, unknown> {
  if (raw == null || raw === "") return fallback;
  try {
    const parsed = typeof raw === "string" ? JSON.parse(raw) : raw;
    return parsed && typeof parsed === "object" && !Array.isArray(parsed) ? (parsed as Record<string, unknown>) : fallback;
  } catch {
    return fallback;
  }
}

function parseJsonArray(raw: unknown): string[] {
  if (raw == null || raw === "") return [];
  try {
    const parsed = typeof raw === "string" ? JSON.parse(raw) : raw;
    return Array.isArray(parsed) ? parsed.map((v) => str(v)) : [];
  } catch {
    return [];
  }
}

function publicEmployee(row: Row) {
  const firstName = str(row.first_name);
  const lastName = str(row.last_name);
  const displayName = str(row.display_name) || displayNameOf(firstName, lastName, str(row.name));
  return {
    id: str(row.id),
    firstName,
    lastName,
    displayName,
    name: str(row.name) || displayName,
    username: row.username == null ? null : str(row.username),
    email: str(row.email),
    phone: str(row.phone),
    photoPath: row.photo_path == null ? null : str(row.photo_path),
    employeeNumber: row.employee_number == null ? null : str(row.employee_number),
    role: str(row.role) as Role,
    active: num(row.active) === 1,
    accountStatus: (str(row.account_status) || "active") as AccountStatus,
    mustChangePassword: num(row.must_change_password) === 1,
    pinEnabled: num(row.pin_enabled ?? 1) === 1,
    hasPin: Boolean(row.pin_hash),
    locationIds: parseJsonArray(row.location_ids_json),
    permissionOverrides: parseJsonObject(row.permission_overrides_json),
    financialLimits: parseJsonObject(row.financial_limits_json),
    passwordChangedAt: row.password_changed_at == null ? null : str(row.password_changed_at),
    lastLoginAt: row.last_login_at == null ? null : str(row.last_login_at),
    createdAt: str(row.created_at),
  };
}

export async function ensureEmployeeV3Schema(db: Db): Promise<void> {
  for (const sql of [
    `ALTER TABLE users ADD COLUMN IF NOT EXISTS first_name TEXT NOT NULL DEFAULT ''`,
    `ALTER TABLE users ADD COLUMN IF NOT EXISTS last_name TEXT NOT NULL DEFAULT ''`,
    `ALTER TABLE users ADD COLUMN IF NOT EXISTS display_name TEXT NOT NULL DEFAULT ''`,
    `ALTER TABLE users ADD COLUMN IF NOT EXISTS username TEXT`,
    `ALTER TABLE users ADD COLUMN IF NOT EXISTS phone TEXT NOT NULL DEFAULT ''`,
    `ALTER TABLE users ADD COLUMN IF NOT EXISTS photo_path TEXT`,
    `ALTER TABLE users ADD COLUMN IF NOT EXISTS employee_number TEXT`,
    `ALTER TABLE users ADD COLUMN IF NOT EXISTS must_change_password INTEGER NOT NULL DEFAULT 0`,
    `ALTER TABLE users ADD COLUMN IF NOT EXISTS pin_enabled INTEGER NOT NULL DEFAULT 1`,
    `ALTER TABLE users ADD COLUMN IF NOT EXISTS temp_password_hash TEXT`,
    `ALTER TABLE users ADD COLUMN IF NOT EXISTS temp_password_expires_at TEXT`,
    `ALTER TABLE users ADD COLUMN IF NOT EXISTS password_changed_at TEXT`,
    `ALTER TABLE users ADD COLUMN IF NOT EXISTS last_login_at TEXT`,
    `ALTER TABLE users ADD COLUMN IF NOT EXISTS location_ids_json TEXT NOT NULL DEFAULT '[]'`,
    `ALTER TABLE users ADD COLUMN IF NOT EXISTS permission_overrides_json TEXT NOT NULL DEFAULT '{}'`,
    `ALTER TABLE users ADD COLUMN IF NOT EXISTS financial_limits_json TEXT NOT NULL DEFAULT '{}'`,
    `ALTER TABLE users ADD COLUMN IF NOT EXISTS account_status TEXT NOT NULL DEFAULT 'active'`,
  ]) {
    await db.exec(sql);
  }
  await db.exec(`CREATE UNIQUE INDEX IF NOT EXISTS users_username_unique ON users(username) WHERE username IS NOT NULL`);
  await db.exec(
    `CREATE UNIQUE INDEX IF NOT EXISTS users_employee_number_unique ON users(employee_number) WHERE employee_number IS NOT NULL`,
  );
  // Backfill names for pre-v3 rows so list/update stay usable.
  await db.exec(`
    UPDATE users
    SET
      display_name = CASE WHEN display_name = '' OR display_name IS NULL THEN name ELSE display_name END,
      first_name = CASE
        WHEN (first_name = '' OR first_name IS NULL) AND position(' ' in name) > 0 THEN split_part(name, ' ', 1)
        WHEN first_name = '' OR first_name IS NULL THEN name
        ELSE first_name
      END,
      last_name = CASE
        WHEN (last_name = '' OR last_name IS NULL) AND position(' ' in name) > 0 THEN substring(name from position(' ' in name) + 1)
        ELSE last_name
      END
    WHERE (first_name = '' OR first_name IS NULL OR display_name = '' OR display_name IS NULL)
  `);
}

export function assertNotMustChangePassword(user: { must_change_password?: unknown; mustChangePassword?: unknown }): void {
  const flag =
    typeof user.mustChangePassword === "boolean"
      ? user.mustChangePassword
      : num(user.must_change_password) === 1;
  if (flag) {
    throw new HttpError(403, "Complete password setup before continuing.", { requiresSetup: true });
  }
}

/** Build an Actor with effective permissions (role + employee grant/deny overrides). */
export function actorFromUserRow(row: Row): Actor {
  const role = str(row.role) as Role;
  const overrides = parsePermissionOverrides(parseJsonObject(row.permission_overrides_json));
  const permissions: Permission[] =
    role === "owner"
      ? resolveEffectivePermissions({ baseRole: "owner" })
      : resolveEffectivePermissions({ baseRole: role, employeeOverrides: overrides });
  return {
    id: str(row.id),
    name: str(row.name) || str(row.display_name),
    email: str(row.email),
    role,
    permissions,
  };
}

function tempPasswordStillValid(user: Row): boolean {
  const expiresRaw = user.temp_password_expires_at;
  if (expiresRaw == null || str(expiresRaw) === "") return false;
  const expiresAt = Date.parse(str(expiresRaw));
  return !Number.isNaN(expiresAt) && expiresAt > Date.now();
}

/**
 * Verify login password.
 * While must_change_password is set, only the temporary password (with expiration) is accepted —
 * never a permanent hash, and never an expired temp even if it was mirrored into password_hash historically.
 */
export async function verifyLoginPassword(user: Row, password: string): Promise<boolean> {
  const mustChange = num(user.must_change_password) === 1;
  if (mustChange) {
    if (!user.temp_password_hash || !tempPasswordStillValid(user)) return false;
    return verifyPassword(password, str(user.temp_password_hash));
  }
  if (!user.password_hash) return false;
  return verifyPassword(password, str(user.password_hash));
}

async function nextEmployeeNumber(db: Db): Promise<string> {
  const row = await one<{ n: number }>(
    db,
    `SELECT COUNT(*)::int AS n FROM users WHERE employee_number IS NOT NULL AND employee_number <> ''`,
  );
  let n = num(row?.n) + 1;
  for (let attempt = 0; attempt < 50; attempt++) {
    const candidate = `E${String(n).padStart(4, "0")}`;
    const clash = await one(db, `SELECT id FROM users WHERE employee_number = $1`, [candidate]);
    if (!clash) return candidate;
    n += 1;
  }
  return `E${randomBytes(4).toString("hex")}`;
}

function normalizeUsername(value: string | null | undefined): string | null {
  const u = str(value).trim().toLowerCase();
  if (!u) return null;
  if (!/^[a-z0-9._-]{3,32}$/.test(u)) {
    throw new HttpError(400, "Username must be 3–32 characters: letters, numbers, . _ -");
  }
  return u;
}

async function assertUsernameAvailable(db: Db, username: string | null, exceptId?: string): Promise<void> {
  if (!username) return;
  const row = exceptId
    ? await one(db, `SELECT id FROM users WHERE username = $1 AND id <> $2`, [username, exceptId])
    : await one(db, `SELECT id FROM users WHERE username = $1`, [username]);
  if (row) throw new HttpError(409, "That username is already taken.");
}

async function assertEmailAvailable(db: Db, email: string, exceptId?: string): Promise<void> {
  const row = exceptId
    ? await one(db, `SELECT id FROM users WHERE email = $1 AND id <> $2`, [email, exceptId])
    : await one(db, `SELECT id FROM users WHERE email = $1`, [email]);
  if (row) throw new HttpError(409, "That email is already in use.");
}

async function countActiveOwners(db: Db, exceptId?: string): Promise<number> {
  const row = exceptId
    ? await one<{ n: number }>(
        db,
        `SELECT COUNT(*)::int AS n FROM users
         WHERE role = 'owner' AND active = 1 AND COALESCE(account_status, 'active') = 'active' AND id <> $1`,
        [exceptId],
      )
    : await one<{ n: number }>(
        db,
        `SELECT COUNT(*)::int AS n FROM users
         WHERE role = 'owner' AND active = 1 AND COALESCE(account_status, 'active') = 'active'`,
      );
  return num(row?.n);
}

export async function createEmployee(db: Db, actor: Actor, input: CreateEmployeeInput) {
  assertCan(actor, "users.manage");

  const firstName = str(input.firstName).trim();
  const lastName = str(input.lastName).trim();
  if (!firstName || !lastName) throw new HttpError(400, "Enter first and last name.");

  const email = str(input.email).trim().toLowerCase();
  if (!email.includes("@")) throw new HttpError(400, "Enter a valid email.");
  await assertEmailAvailable(db, email);

  const username = normalizeUsername(input.username);
  await assertUsernameAvailable(db, username);

  const role = input.role;
  if (role === "owner") throw new HttpError(400, "Create an owner only during setup.");
  if (!(STAFF_ROLES as readonly string[]).includes(role)) {
    throw new HttpError(400, "That role cannot be assigned when inviting staff.");
  }

  const displayName = displayNameOf(firstName, lastName, input.displayName);
  const employeeNumber = str(input.employeeNumber).trim() || (await nextEmployeeNumber(db));
  const phone = str(input.phone).trim();
  const locationIds = input.locationIds ?? [];
  const { validateEmployeePermissionOverrides } = await import("./custom-roles.js");
  const permissionOverrides = validateEmployeePermissionOverrides(actor, role, input.permissionOverrides);
  const financialLimits = input.financialLimits ?? {};
  const pinEnabled = input.pinEnabled !== false ? 1 : 0;
  const photoPath = input.photoPath ? str(input.photoPath).trim() : null;

  const temporaryPassword = generateTempPassword();
  const tempHash = await hashPassword(temporaryPassword);
  // Keep password_hash unusable until setup completes so expired temps cannot authenticate via primary hash.
  const unusablePasswordHash = await hashPassword(randomBytes(32).toString("hex"));
  const userId = id();
  const created = nowIso();
  const expires = expiresInHours(24);

  await db.query(
    `INSERT INTO users(
      id, name, email, password_hash, pin_hash, role, active, created_at,
      first_name, last_name, display_name, username, phone, photo_path,
      employee_number, must_change_password, pin_enabled,
      temp_password_hash, temp_password_expires_at,
      location_ids_json, permission_overrides_json, financial_limits_json,
      account_status
    ) VALUES (
      $1,$2,$3,$4,NULL,$5,1,$6,
      $7,$8,$9,$10,$11,$12,
      $13,1,$14,
      $15,$16,
      $17,$18,$19,
      'active'
    )`,
    [
      userId,
      displayName,
      email,
      unusablePasswordHash,
      role,
      created,
      firstName,
      lastName,
      displayName,
      username,
      phone,
      photoPath,
      employeeNumber,
      pinEnabled,
      tempHash,
      expires,
      JSON.stringify(locationIds),
      JSON.stringify(permissionOverrides),
      JSON.stringify(financialLimits),
    ],
  );

  await audit(db, actor.id, "employee.create", "user", userId, {
    role,
    username,
    employeeNumber,
    mustChangePassword: true,
  });

  return { id: userId, username, temporaryPassword };
}

export async function resetEmployeePassword(db: Db, actor: Actor, userId: string) {
  assertCan(actor, "users.manage");
  const user = await one(db, `SELECT id, active FROM users WHERE id = $1`, [userId]);
  if (!user) throw new HttpError(404, "Employee not found.");

  const temporaryPassword = generateTempPassword();
  const tempHash = await hashPassword(temporaryPassword);
  const unusablePasswordHash = await hashPassword(randomBytes(32).toString("hex"));
  const expires = expiresInHours(24);

  await db.query(
    `UPDATE users SET
      password_hash = $2,
      temp_password_hash = $3,
      temp_password_expires_at = $4,
      must_change_password = 1,
      pin_hash = NULL
     WHERE id = $1`,
    [userId, unusablePasswordHash, tempHash, expires],
  );
  await db.query(`UPDATE sessions SET revoked_at = $2 WHERE user_id = $1 AND revoked_at IS NULL`, [userId, nowIso()]);
  await audit(db, actor.id, "employee.reset_password", "user", userId, { mustChangePassword: true });

  const row = await one(db, `SELECT username FROM users WHERE id = $1`, [userId]);
  return {
    id: userId,
    username: row?.username == null ? null : str(row.username),
    temporaryPassword,
  };
}

export async function completePasswordSetup(
  db: Db,
  userId: string,
  currentTempOrPassword: string,
  newPassword: string,
  newPin?: string,
) {
  const user = await one(db, `SELECT * FROM users WHERE id = $1`, [userId]);
  if (!user || num(user.active) !== 1) throw new HttpError(401, "Sign in again.");
  if (str(user.account_status || "active") === "disabled" || str(user.account_status) === "locked") {
    throw new HttpError(401, "This account is not active.");
  }

  const mustChange = num(user.must_change_password) === 1;
  const current = str(currentTempOrPassword);
  if (current) {
    if (mustChange) {
      if (!user.temp_password_hash || !tempPasswordStillValid(user)) {
        throw new HttpError(401, "Temporary password expired. Ask an owner to reset it.");
      }
      const okTemp = await verifyPassword(current, str(user.temp_password_hash));
      if (!okTemp) throw new HttpError(401, "Current password is incorrect.");
    } else {
      const okPrimary = await verifyPassword(current, str(user.password_hash));
      if (!okPrimary) throw new HttpError(401, "Current password is incorrect.");
    }
  } else if (!mustChange) {
    // Session-only setup is allowed only while forced must_change_password is set
    // (caller already authenticated with the temporary password).
    throw new HttpError(401, "Current password is incorrect.");
  }

  if (str(newPassword).length < 10) throw new HttpError(400, "Use at least 10 characters.");
  if (current && newPassword === current) {
    throw new HttpError(400, "Choose a new password different from the temporary one.");
  }

  const passwordHash = await hashPassword(newPassword);
  const pinHash = newPin != null && str(newPin).trim() !== "" ? await hashPin(newPin) : undefined;
  const changed = nowIso();

  if (pinHash !== undefined) {
    await db.query(
      `UPDATE users SET
        password_hash = $2,
        temp_password_hash = NULL,
        temp_password_expires_at = NULL,
        must_change_password = 0,
        password_changed_at = $3,
        pin_hash = $4
       WHERE id = $1`,
      [userId, passwordHash, changed, pinHash],
    );
  } else {
    await db.query(
      `UPDATE users SET
        password_hash = $2,
        temp_password_hash = NULL,
        temp_password_expires_at = NULL,
        must_change_password = 0,
        password_changed_at = $3
       WHERE id = $1`,
      [userId, passwordHash, changed],
    );
  }

  await audit(db, userId, "employee.complete_setup", "user", userId, {
    pinSet: pinHash !== undefined,
  });

  return { ok: true, mustChangePassword: false, hasPin: pinHash !== undefined || Boolean(user.pin_hash) };
}

export async function listEmployeesV3(db: Db, actor: Actor) {
  assertCan(actor, "users.manage");
  const rows = await many(
    db,
    `SELECT id, name, email, role, active, created_at, pin_hash,
            first_name, last_name, display_name, username, phone, photo_path,
            employee_number, must_change_password, pin_enabled,
            password_changed_at, last_login_at,
            location_ids_json, permission_overrides_json, financial_limits_json,
            account_status
     FROM users
     ORDER BY
       CASE role
         WHEN 'owner' THEN 0 WHEN 'admin' THEN 1 WHEN 'manager' THEN 2
         WHEN 'counter' THEN 3 WHEN 'technician' THEN 4 WHEN 'inventory' THEN 5
         WHEN 'accounts' THEN 6 WHEN 'trainee' THEN 7 ELSE 8
       END,
       COALESCE(NULLIF(display_name, ''), name)`,
  );
  return { employees: rows.map(publicEmployee) };
}

export async function updateEmployeeV3(db: Db, actor: Actor, userId: string, patch: UpdateEmployeePatch) {
  assertCan(actor, "users.manage");
  const existing = await one(db, `SELECT * FROM users WHERE id = $1`, [userId]);
  if (!existing) throw new HttpError(404, "Employee not found.");

  const targetIsOwner = str(existing.role) === "owner";
  if (patch.permissionOverrides !== undefined) {
    const { validateEmployeePermissionOverrides } = await import("./custom-roles.js");
    const previewRole = patch.role !== undefined ? (patch.role as Role) : (str(existing.role) as Role);
    validateEmployeePermissionOverrides(actor, previewRole, patch.permissionOverrides, { targetIsOwner });
  }

  const firstName = patch.firstName !== undefined ? str(patch.firstName).trim() : str(existing.first_name);
  const lastName = patch.lastName !== undefined ? str(patch.lastName).trim() : str(existing.last_name);
  if (!firstName || !lastName) throw new HttpError(400, "Enter first and last name.");

  const displayName =
    patch.displayName !== undefined
      ? displayNameOf(firstName, lastName, patch.displayName)
      : str(existing.display_name) || displayNameOf(firstName, lastName, str(existing.name));

  const email =
    patch.email !== undefined ? str(patch.email).trim().toLowerCase() : str(existing.email);
  if (!email.includes("@")) throw new HttpError(400, "Enter a valid email.");
  await assertEmailAvailable(db, email, userId);

  const username =
    patch.username !== undefined ? normalizeUsername(patch.username) : existing.username == null ? null : str(existing.username);
  await assertUsernameAvailable(db, username, userId);

  let role = str(existing.role) as Role;
  if (patch.role !== undefined) {
    if (patch.role === "owner" && role !== "owner") throw new HttpError(400, "The owner role cannot be assigned here.");
    if (role === "owner" && patch.role !== "owner") throw new HttpError(409, "The owner role cannot be changed here.");
    if (patch.role !== "owner" && !(STAFF_ROLES as readonly string[]).includes(patch.role)) {
      throw new HttpError(400, "That role cannot be assigned when inviting staff.");
    }
    role = patch.role;
  }

  const phone = patch.phone !== undefined ? str(patch.phone).trim() : str(existing.phone);
  const employeeNumber =
    patch.employeeNumber !== undefined
      ? str(patch.employeeNumber).trim() || null
      : existing.employee_number == null
        ? null
        : str(existing.employee_number);
  if (employeeNumber) {
    const clash = await one(db, `SELECT id FROM users WHERE employee_number = $1 AND id <> $2`, [employeeNumber, userId]);
    if (clash) throw new HttpError(409, "That employee number is already in use.");
  }

  const locationIds = patch.locationIds ?? parseJsonArray(existing.location_ids_json);
  const { validateEmployeePermissionOverrides } = await import("./custom-roles.js");
  const permissionOverrides =
    patch.permissionOverrides !== undefined
      ? validateEmployeePermissionOverrides(actor, role, patch.permissionOverrides, { targetIsOwner })
      : parseJsonObject(existing.permission_overrides_json);
  const financialLimits = patch.financialLimits ?? parseJsonObject(existing.financial_limits_json);
  const pinEnabled =
    patch.pinEnabled !== undefined ? (patch.pinEnabled ? 1 : 0) : num(existing.pin_enabled ?? 1) === 1 ? 1 : 0;
  const photoPath =
    patch.photoPath !== undefined
      ? patch.photoPath
        ? str(patch.photoPath).trim()
        : null
      : existing.photo_path == null
        ? null
        : str(existing.photo_path);

  let accountStatus = (str(existing.account_status) || "active") as AccountStatus;
  if (patch.accountStatus !== undefined) {
    if (!ACCOUNT_STATUSES.includes(patch.accountStatus)) throw new HttpError(400, "Invalid account status.");
    accountStatus = patch.accountStatus;
  }

  await db.query(
    `UPDATE users SET
      name = $2, email = $3, role = $4,
      first_name = $5, last_name = $6, display_name = $7, username = $8, phone = $9, photo_path = $10,
      employee_number = $11, pin_enabled = $12,
      location_ids_json = $13, permission_overrides_json = $14, financial_limits_json = $15,
      account_status = $16
     WHERE id = $1`,
    [
      userId,
      displayName,
      email,
      role,
      firstName,
      lastName,
      displayName,
      username,
      phone,
      photoPath,
      employeeNumber,
      pinEnabled,
      JSON.stringify(locationIds),
      JSON.stringify(permissionOverrides),
      JSON.stringify(financialLimits),
      accountStatus,
    ],
  );

  await audit(db, actor.id, "employee.update", "user", userId, {
    role,
    username,
    accountStatus,
  });

  const row = await one(db, `SELECT * FROM users WHERE id = $1`, [userId]);
  return publicEmployee(row!);
}

export async function deactivateEmployee(db: Db, actor: Actor, userId: string) {
  assertCan(actor, "users.manage");
  if (userId === actor.id) throw new HttpError(400, "You cannot deactivate your own account.");

  const user = await one(db, `SELECT * FROM users WHERE id = $1`, [userId]);
  if (!user) throw new HttpError(404, "Employee not found.");

  if (str(user.role) === "owner") {
    const remaining = await countActiveOwners(db, userId);
    if (remaining < 1) {
      throw new HttpError(409, "Cannot deactivate the last active owner.");
    }
  }

  await db.query(`UPDATE users SET active = 0, account_status = 'disabled' WHERE id = $1`, [userId]);
  await db.query(`UPDATE sessions SET revoked_at = $2 WHERE user_id = $1 AND revoked_at IS NULL`, [userId, nowIso()]);
  await audit(db, actor.id, "employee.deactivate", "user", userId, {});
  return { ok: true };
}

export async function reactivateEmployee(db: Db, actor: Actor, userId: string) {
  assertCan(actor, "users.manage");
  const user = await one(db, `SELECT id FROM users WHERE id = $1`, [userId]);
  if (!user) throw new HttpError(404, "Employee not found.");

  await db.query(`UPDATE users SET active = 1, account_status = 'active' WHERE id = $1`, [userId]);
  await audit(db, actor.id, "employee.reactivate", "user", userId, {});
  return { ok: true };
}

export async function resetEmployeePin(db: Db, actor: Actor, userId: string) {
  assertCan(actor, "users.manage");
  const user = await one(db, `SELECT id FROM users WHERE id = $1`, [userId]);
  if (!user) throw new HttpError(404, "Employee not found.");
  await db.query(`UPDATE users SET pin_hash = NULL WHERE id = $1`, [userId]);
  await audit(db, actor.id, "employee.reset_pin", "user", userId, {});
  return { ok: true, hasPin: false };
}

/** Find an active user by email or username (case-insensitive). */
export async function findUserByLogin(db: Db, identifier: string): Promise<Row | null> {
  const key = str(identifier).trim().toLowerCase();
  if (!key) return null;
  return one(
    db,
    `SELECT * FROM users
     WHERE lower(email) = $1
        OR (username IS NOT NULL AND lower(username) = $1)`,
    [key],
  );
}

export async function touchLastLogin(db: Db, userId: string): Promise<void> {
  await db.query(`UPDATE users SET last_login_at = $2 WHERE id = $1`, [userId, nowIso()]);
}
