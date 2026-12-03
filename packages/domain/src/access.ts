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

/** Short counter-facing blurbs for the People settings screen. */
export const ROLE_SUMMARY: Record<Role, string> = {
  owner: "Full access: pricing, people, Square, backups, reports, terms, notices, refurb seller details.",
  admin: "Run the shop: people, pricing, Square, refunds, labour overrides, refurb seller details. No backups/reports ownership.",
  manager:
    "Floor lead: reports, refunds, expenses, tickets, till, stock, quotes. No pricing, people, Square, backups, or notices.",
  counter: "Tickets, quotes, payments, POS, stock, handover. No pricing, Square keys, or seller PII.",
  technician: "Tickets, quotes, inventory view, bench work. No till, people settings, or seller PII.",
  inventory: "Parts and stock: inventory view, stock adjusts, quotes. No till or ticket ownership.",
  accounts: "Money desk: reports, expenses, refunds. No floor tickets or stock.",
  trainee: "Restricted: tickets, quotes, and inventory view only.",
};
