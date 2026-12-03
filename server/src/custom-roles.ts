/**
 * Custom role templates — base staff role plus grant/deny overrides.
 */
import {
  PERMISSIONS,
  ROLE_SUMMARY,
  assertPermissionOverridesAllowed,
  effectivePermissions,
  parsePermissionOverrides,
  permissionsForRole,
  type Permission,
  type PermissionOverrides,
  type Role,
} from "@workshop/domain";
import type { Db, Row } from "./db.js";
import { HttpError, assertCan, audit, id, many, nowIso, one, str, type Actor } from "./util.js";
import { STAFF_ROLES } from "./employees-v3.js";

export type CustomRoleRecord = {
  id: string;
  name: string;
  summary: string;
  baseRole: StaffRole;
  grants: Permission[];
  denies: Permission[];
  financialLimits: Record<string, unknown>;
  createdAt: string;
  updatedAt: string;
};

type StaffRole = (typeof STAFF_ROLES)[number];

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

function asStaffRole(value: string): StaffRole {
  if ((STAFF_ROLES as readonly string[]).includes(value)) return value as StaffRole;
  throw new HttpError(400, "Pick a base staff role.");
}

function publicCustomRole(row: Row): CustomRoleRecord {
  const baseRole = asStaffRole(str(row.base_role));
  const overrides = {
    grant: parsePermissionOverrides({ grant: parseJsonArray(row.grants_json) }).grant,
    deny: parsePermissionOverrides({ deny: parseJsonArray(row.denies_json) }).deny,
  };
  return {
    id: str(row.id),
    name: str(row.name),
    summary: str(row.summary),
    baseRole,
    grants: overrides.grant,
    denies: overrides.deny,
    financialLimits: parseJsonObject(row.financial_limits_json),
    createdAt: str(row.created_at),
    updatedAt: str(row.updated_at),
  };
}

export async function ensureCustomRolesSchema(db: Db): Promise<void> {
  await db.exec(`
    CREATE TABLE IF NOT EXISTS custom_roles (
      id TEXT PRIMARY KEY,
      name TEXT NOT NULL,
      summary TEXT NOT NULL DEFAULT '',
      base_role TEXT NOT NULL,
      grants_json TEXT NOT NULL DEFAULT '[]',
      denies_json TEXT NOT NULL DEFAULT '[]',
      financial_limits_json TEXT NOT NULL DEFAULT '{}',
      created_at TEXT NOT NULL,
      updated_at TEXT NOT NULL
    )
  `);
  await db.exec(`CREATE UNIQUE INDEX IF NOT EXISTS custom_roles_name_unique ON custom_roles(lower(name))`);
}

export async function listCustomRoles(db: Db, actor: Actor) {
  assertCan(actor, "users.manage");
  const rows = await many(db, `SELECT * FROM custom_roles ORDER BY lower(name)`);
  const customRoles = rows.map((row) => {
    const record = publicCustomRole(row);
    return {
      ...record,
      permissions: effectivePermissions(record.baseRole, { grant: record.grants, deny: record.denies }),
    };
  });
  return { customRoles };
}

function validateCustomRoleInput(
  actor: Actor,
  input: { name: string; summary?: string; baseRole: StaffRole; grants?: Permission[]; denies?: Permission[] },
) {
  const name = str(input.name).trim();
  if (name.length < 2) throw new HttpError(400, "Enter a role name.");
  const summary = str(input.summary).trim();
  const overrides: PermissionOverrides = {
    grant: parsePermissionOverrides({ grant: input.grants ?? [] }).grant,
    deny: parsePermissionOverrides({ deny: input.denies ?? [] }).deny,
  };
  try {
    assertPermissionOverridesAllowed(actor.role, input.baseRole, overrides);
  } catch (error) {
    throw new HttpError(403, error instanceof Error ? error.message : "Those permissions cannot be assigned.");
  }
  return { name, summary, overrides };
}

async function assertNameAvailable(db: Db, name: string, exceptId?: string): Promise<void> {
  const row = exceptId
    ? await one(db, `SELECT id FROM custom_roles WHERE lower(name) = lower($1) AND id <> $2`, [name, exceptId])
    : await one(db, `SELECT id FROM custom_roles WHERE lower(name) = lower($1)`, [name]);
  if (row) throw new HttpError(409, "A custom role with that name already exists.");
}

export async function createCustomRole(
  db: Db,
  actor: Actor,
  input: {
    name: string;
    summary?: string;
    baseRole: StaffRole;
    grants?: Permission[];
    denies?: Permission[];
    financialLimits?: Record<string, unknown>;
  },
) {
  assertCan(actor, "users.manage");
  const baseRole = asStaffRole(input.baseRole);
  const { name, summary, overrides } = validateCustomRoleInput(actor, { ...input, baseRole });
  await assertNameAvailable(db, name);
  const roleId = id();
  const at = nowIso();
  const financialLimits = input.financialLimits ?? {};
  await db.query(
    `INSERT INTO custom_roles(id, name, summary, base_role, grants_json, denies_json, financial_limits_json, created_at, updated_at)
     VALUES ($1,$2,$3,$4,$5,$6,$7,$8,$9)`,
    [
      roleId,
      name,
      summary || ROLE_SUMMARY[baseRole],
      baseRole,
      JSON.stringify(overrides.grant),
      JSON.stringify(overrides.deny),
      JSON.stringify(financialLimits),
      at,
      at,
    ],
  );
  await audit(db, actor.id, "custom_role.create", "custom_role", roleId, { baseRole, name });
  const row = await one(db, `SELECT * FROM custom_roles WHERE id = $1`, [roleId]);
  const record = publicCustomRole(row!);
  return {
    ...record,
    permissions: effectivePermissions(record.baseRole, { grant: record.grants, deny: record.denies }),
  };
}

export async function updateCustomRole(
  db: Db,
  actor: Actor,
  roleId: string,
  patch: {
    name?: string;
    summary?: string;
    baseRole?: StaffRole;
    grants?: Permission[];
    denies?: Permission[];
    financialLimits?: Record<string, unknown>;
  },
) {
  assertCan(actor, "users.manage");
  const existing = await one(db, `SELECT * FROM custom_roles WHERE id = $1`, [roleId]);
  if (!existing) throw new HttpError(404, "Custom role not found.");

  const baseRole = patch.baseRole !== undefined ? asStaffRole(patch.baseRole) : asStaffRole(str(existing.base_role));
  const grants =
    patch.grants !== undefined
      ? parsePermissionOverrides({ grant: patch.grants }).grant
      : parsePermissionOverrides({ grant: parseJsonArray(existing.grants_json) }).grant;
  const denies =
    patch.denies !== undefined
      ? parsePermissionOverrides({ deny: patch.denies }).deny
      : parsePermissionOverrides({ deny: parseJsonArray(existing.denies_json) }).deny;

  const name = patch.name !== undefined ? str(patch.name).trim() : str(existing.name);
  const summary = patch.summary !== undefined ? str(patch.summary).trim() : str(existing.summary);
  const { name: validatedName, summary: validatedSummary, overrides } = validateCustomRoleInput(actor, {
    name,
    summary,
    baseRole,
    grants,
    denies,
  });
  await assertNameAvailable(db, validatedName, roleId);

  const financialLimits =
    patch.financialLimits !== undefined
      ? patch.financialLimits
      : parseJsonObject(existing.financial_limits_json);

  const at = nowIso();
  await db.query(
    `UPDATE custom_roles SET
      name = $2, summary = $3, base_role = $4,
      grants_json = $5, denies_json = $6, financial_limits_json = $7, updated_at = $8
     WHERE id = $1`,
  [
      roleId,
      validatedName,
      validatedSummary || ROLE_SUMMARY[baseRole],
      baseRole,
      JSON.stringify(overrides.grant),
      JSON.stringify(overrides.deny),
      JSON.stringify(financialLimits),
      at,
    ],
  );
  await audit(db, actor.id, "custom_role.update", "custom_role", roleId, { baseRole, name: validatedName });
  const row = await one(db, `SELECT * FROM custom_roles WHERE id = $1`, [roleId]);
  const record = publicCustomRole(row!);
  return {
    ...record,
    permissions: effectivePermissions(record.baseRole, { grant: record.grants, deny: record.denies }),
  };
}

export async function duplicateCustomRole(db: Db, actor: Actor, roleId: string) {
  assertCan(actor, "users.manage");
  const existing = await one(db, `SELECT * FROM custom_roles WHERE id = $1`, [roleId]);
  if (!existing) throw new HttpError(404, "Custom role not found.");
  const baseName = str(existing.name);
  let candidate = `Copy of ${baseName}`;
  for (let attempt = 0; attempt < 25; attempt++) {
    const clash = await one(db, `SELECT id FROM custom_roles WHERE lower(name) = lower($1)`, [candidate]);
    if (!clash) break;
    candidate = `Copy of ${baseName} (${attempt + 2})`;
  }
  return createCustomRole(db, actor, {
    name: candidate,
    summary: str(existing.summary),
    baseRole: asStaffRole(str(existing.base_role)),
    grants: parsePermissionOverrides({ grant: parseJsonArray(existing.grants_json) }).grant,
    denies: parsePermissionOverrides({ deny: parseJsonArray(existing.denies_json) }).deny,
    financialLimits: parseJsonObject(existing.financial_limits_json),
  });
}

export async function deleteCustomRole(db: Db, actor: Actor, roleId: string) {
  assertCan(actor, "users.manage");
  const existing = await one(db, `SELECT id, name FROM custom_roles WHERE id = $1`, [roleId]);
  if (!existing) throw new HttpError(404, "Custom role not found.");
  await db.query(`DELETE FROM custom_roles WHERE id = $1`, [roleId]);
  await audit(db, actor.id, "custom_role.delete", "custom_role", roleId, { name: str(existing.name) });
  return { ok: true };
}

/** Validate employee-level permission override writes. */
export function validateEmployeePermissionOverrides(
  actor: Actor,
  targetRole: Role,
  raw: Record<string, unknown> | undefined,
  opts?: { targetIsOwner?: boolean },
): Record<string, unknown> {
  if (opts?.targetIsOwner) {
    throw new HttpError(409, "The owner account permissions cannot be overridden.");
  }
  if (targetRole === "owner") {
    throw new HttpError(409, "The owner role cannot be customised.");
  }
  const overrides = parsePermissionOverrides(raw);
  try {
    assertPermissionOverridesAllowed(actor.role, targetRole, overrides);
  } catch (error) {
    throw new HttpError(403, error instanceof Error ? error.message : "Those permission overrides are not allowed.");
  }
  return { grant: overrides.grant, deny: overrides.deny };
}

export function allPermissionCatalogue(): Permission[] {
  return Object.keys(PERMISSIONS) as Permission[];
}

export function builtinRoleCatalogue() {
  return (Object.keys(ROLE_SUMMARY) as Role[]).map((role) => ({
    role,
    summary: ROLE_SUMMARY[role],
    permissions: permissionsForRole(role),
    builtin: true as const,
    editable: false as const,
  }));
}