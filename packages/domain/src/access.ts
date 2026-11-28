export type Role = "owner" | "admin" | "counter" | "technician";

export const PERMISSIONS = {
  "reports.view": ["owner"],
  "terms.publish": ["owner"],
  "pricing.manage": ["owner", "admin"],
  "users.manage": ["owner", "admin"],
  "refunds.manage": ["owner", "admin"],
  "square.manage": ["owner", "admin"],
  "manualSell.authorise": ["owner", "admin"],
  "labour.authorise": ["owner", "admin"],
  "checklist.exception": ["owner", "admin"],
  "timer.correct": ["owner", "admin"],
  "backup.manage": ["owner"],
  "expenses.manage": ["owner", "admin"],
  "jobs.edit": ["owner", "admin", "counter", "technician"],
  "payments.take": ["owner", "admin", "counter"],
  "pos.sell": ["owner", "admin", "counter"],
  "stock.adjust": ["owner", "admin", "counter"],
  "handover.record": ["owner", "admin", "counter"],
  "inventory.view": ["owner", "admin", "counter", "technician"],
  "quotes.edit": ["owner", "admin", "counter", "technician"],
} as const;

export type Permission = keyof typeof PERMISSIONS;

export function can(role: Role, permission: Permission): boolean {
  return (PERMISSIONS[permission] as readonly Role[]).includes(role);
}

export function permissionsForRole(role: Role): Permission[] {
  return (Object.keys(PERMISSIONS) as Permission[]).filter((permission) => can(role, permission));
}

/** Short counter-facing blurbs for the People settings screen. */
export const ROLE_SUMMARY: Record<Role, string> = {
  owner: "Full access: pricing, people, Square, backups, reports, terms.",
  admin: "Run the shop: people, pricing, Square, refunds, labour overrides. No backups/reports ownership.",
  counter: "Tickets, quotes, payments, POS, stock, handover. No pricing or Square keys.",
  technician: "Tickets, quotes, inventory view, bench work. No till or people settings.",
};
