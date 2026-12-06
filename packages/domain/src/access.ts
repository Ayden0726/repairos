export type Role =
  | "owner"
  | "admin"
  | "manager"
  | "counter"
  | "technician"
  | "inventory"
  | "accounts"
  | "trainee";

export const PERMISSIONS = {
  "reports.view": ["owner", "manager", "accounts"],
  "terms.publish": ["owner"],
  "pricing.manage": ["owner", "admin"],
  "users.manage": ["owner", "admin"],
  "refunds.manage": ["owner", "admin", "manager", "accounts"],
  "square.manage": ["owner", "admin"],
  "manualSell.authorise": ["owner", "admin"],
  "labour.authorise": ["owner", "admin"],
  "checklist.exception": ["owner", "admin"],
  "timer.correct": ["owner", "admin"],
  "backup.manage": ["owner"],
  "expenses.manage": ["owner", "admin", "manager", "accounts"],
  "jobs.edit": ["owner", "admin", "manager", "counter", "technician", "trainee"],
  "payments.take": ["owner", "admin", "manager", "counter"],
  "pos.sell": ["owner", "admin", "manager", "counter"],
  "stock.adjust": ["owner", "admin", "manager", "counter", "inventory"],
  "handover.record": ["owner", "admin", "manager", "counter"],
  "inventory.view": ["owner", "admin", "manager", "counter", "technician", "inventory", "trainee"],
  /** Wholesale cost, markup, and margin fields on inventory / parts APIs. */
  "inventory.costs": ["owner", "admin", "manager", "accounts"],
  "quotes.edit": ["owner", "admin", "manager", "counter", "technician", "inventory", "trainee"],
  /** Seller / acquisition PII on refurbished stock — owner & admin only. */
  "refurb.seller.view": ["owner", "admin"],
  /** Regulated notice templates and ACL/warranty copy. */
  "notices.manage": ["owner"],
} as const;

export type Permission = keyof typeof PERMISSIONS;

export function can(role: Role, permission: Permission): boolean {
  return (PERMISSIONS[permission] as readonly Role[]).includes(role);
}

export function permissionsForRole(role: Role): Permission[] {
  return (Object.keys(PERMISSIONS) as Permission[]).filter((permission) => can(role, permission));
}

export type PermissionOverrides = { grant: Permission[]; deny: Permission[] };

const ALL_PERMISSIONS = Object.keys(PERMISSIONS) as Permission[];

function uniquePermissions(values: Permission[]): Permission[] {
  const seen = new Set<Permission>();
  const out: Permission[] = [];
  for (const value of values) {
    if (!ALL_PERMISSIONS.includes(value) || seen.has(value)) continue;
    seen.add(value);
    out.push(value);
  }
  return out;
}

/** Parse employee-level override payload stored as `{ grant?, deny? }`. */
export function parsePermissionOverrides(raw: unknown): PermissionOverrides {
  if (!raw || typeof raw !== "object" || Array.isArray(raw)) return { grant: [], deny: [] };
  const grant = uniquePermissions(
    Array.isArray((raw as { grant?: unknown }).grant)
      ? ((raw as { grant: unknown[] }).grant.map((p) => String(p)) as Permission[])
      : [],
  );
  const deny = uniquePermissions(
    Array.isArray((raw as { deny?: unknown }).deny)
      ? ((raw as { deny: unknown[] }).deny.map((p) => String(p)) as Permission[])
      : [],
  );
  return { grant, deny };
}

/** Permissions the actor may delegate when editing roles or employee overrides. */
export function delegatablePermissions(actorRole: Role): Permission[] {
  if (actorRole === "owner") return ALL_PERMISSIONS;
  return permissionsForRole(actorRole);
}

/** Effective permissions after applying explicit grant/deny on top of a base role. */
export function effectivePermissions(baseRole: Role, overrides?: PermissionOverrides): Permission[] {
  const base = new Set(permissionsForRole(baseRole));
  for (const permission of overrides?.grant ?? []) base.add(permission);
  for (const permission of overrides?.deny ?? []) base.delete(permission);
  return ALL_PERMISSIONS.filter((permission) => base.has(permission));
}

/**
 * Resolve effective permissions for an employee.
 * Order: base role → additional built-in roles → custom role templates → employee overrides.
 * Explicit denials always win over grants at the same and earlier layers.
 */
export function resolveEffectivePermissions(input: {
  baseRole: Role;
  additionalRoles?: Role[];
  customRoleOverrides?: PermissionOverrides[];
  employeeOverrides?: PermissionOverrides;
}): Permission[] {
  const set = new Set(permissionsForRole(input.baseRole));
  for (const role of input.additionalRoles ?? []) {
    for (const permission of permissionsForRole(role)) set.add(permission);
  }
  for (const overrides of input.customRoleOverrides ?? []) {
    for (const permission of overrides.grant ?? []) set.add(permission);
    for (const permission of overrides.deny ?? []) set.delete(permission);
  }
  const employee = input.employeeOverrides;
  for (const permission of employee?.grant ?? []) set.add(permission);
  for (const permission of employee?.deny ?? []) set.delete(permission);
  return ALL_PERMISSIONS.filter((permission) => set.has(permission));
}

/** True when the role (+ optional overrides) includes the permission. */
export function hasPermission(
  role: Role,
  permission: Permission,
  overrides?: PermissionOverrides,
): boolean {
  return effectivePermissions(role, overrides).includes(permission);
}

/**
 * Ensure an editor cannot grant permissions outside their authority or strip owner essentials.
 * Managers and other roles without users.manage never reach this — callers enforce that first.
 */
export function assertPermissionOverridesAllowed(
  actorRole: Role,
  targetBaseRole: Role,
  overrides: PermissionOverrides,
  opts?: { targetIsOwner?: boolean },
): void {
  if (opts?.targetIsOwner) {
    throw new Error("The owner account cannot use permission overrides.");
  }
  if (targetBaseRole === "owner") {
    throw new Error("The owner role cannot be customised.");
  }
  const allowed = new Set(delegatablePermissions(actorRole));
  for (const permission of overrides.grant) {
    if (!allowed.has(permission)) {
      throw new Error(`You cannot grant ${permission}.`);
    }
    if (can(targetBaseRole, permission)) {
      throw new Error(`${permission} is already included in ${targetBaseRole}.`);
    }
  }
  for (const permission of overrides.deny) {
    if (!can(targetBaseRole, permission)) {
      throw new Error(`${permission} is not part of ${targetBaseRole}.`);
    }
  }
  const overlap = overrides.grant.filter((p) => overrides.deny.includes(p));
  if (overlap.length > 0) {
    throw new Error("A permission cannot be both granted and denied.");
  }
}

/** Short counter-facing blurbs for the People settings screen. */
export const ROLE_SUMMARY: Record<Role, string> = {
  owner: "Full access: pricing, people, Square, backups, reports, inventory costs, terms, notices, refurb seller details.",
  admin: "Run the shop: people, pricing, Square, refunds, labour overrides, inventory costs, refurb seller details. No backups/reports ownership.",
  manager:
    "Floor lead: reports, refunds, expenses, tickets, till, stock, inventory costs, quotes. No pricing, people, Square, backups, or notices.",
  counter: "Tickets, quotes, payments, POS, stock, handover. No pricing, wholesale costs, Square keys, or seller PII.",
  technician: "Tickets, quotes, inventory view, bench work. No till, wholesale costs, people settings, or seller PII.",
  inventory: "Parts and stock: inventory view, stock adjusts, quotes. No till, wholesale costs, or ticket ownership.",
  accounts: "Money desk: reports, expenses, refunds, inventory costs. No floor tickets or stock.",
  trainee: "Restricted: tickets, quotes, and inventory view only.",
};
