/**
 * Workshop OS 3.0 — Ctrl+K global search across customers, jobs, quotes, parts.
 */
import { can } from "@workshop/domain";
import type { Db } from "./db.js";
import { permits, many, str, type Actor } from "./util.js";

const LIMIT = 8;

export type GlobalSearchHit = {
  id: string;
  kind: "customer" | "job" | "quote" | "part";
  title: string;
  subtitle: string;
  href: string;
};

export type GlobalSearchResult = {
  q: string;
  customers: GlobalSearchHit[];
  jobs: GlobalSearchHit[];
  quotes: GlobalSearchHit[];
  parts: GlobalSearchHit[];
};

function like(q: string) {
  return `%${q.trim()}%`;
}

export async function globalSearch(db: Db, actor: Actor, qRaw: string): Promise<GlobalSearchResult> {
  const q = str(qRaw).trim();
  const empty: GlobalSearchResult = { q, customers: [], jobs: [], quotes: [], parts: [] };
  if (q.length < 1) return empty;

  const pattern = like(q);
  const customers: GlobalSearchHit[] = [];
  const jobs: GlobalSearchHit[] = [];
  const quotes: GlobalSearchHit[] = [];
  const parts: GlobalSearchHit[] = [];

  // Customers — any signed-in staff (counter lookup / refunds / history).
  const customerRows = await many(
    db,
    `SELECT id, name, phone, email FROM customers
     WHERE name ILIKE $1 OR phone ILIKE $1 OR email ILIKE $1
     ORDER BY name LIMIT ${LIMIT}`,
    [pattern],
  );
  for (const row of customerRows) {
    const id = str(row.id);
    const phone = str(row.phone);
    const email = str(row.email);
    customers.push({
      id,
      kind: "customer",
      title: str(row.name),
      subtitle: [phone, email].filter(Boolean).join(" · ") || "Customer",
      href: `customer:${id}`,
    });
  }

  if (permits(actor, "jobs.edit")) {
    const jobRows = await many(
      db,
      `SELECT j.id, j.number, j.brand, j.model, j.imei, j.serial_number, j.status, c.name AS customer_name
       FROM jobs j
       JOIN customers c ON c.id = j.customer_id
       WHERE j.number ILIKE $1
          OR j.imei ILIKE $1
          OR j.serial_number ILIKE $1
          OR j.model ILIKE $1
          OR j.brand ILIKE $1
       ORDER BY j.updated_at DESC
       LIMIT ${LIMIT}`,
      [pattern],
    );
    for (const row of jobRows) {
      const id = str(row.id);
      const device = `${str(row.brand)} ${str(row.model)}`.trim();
      jobs.push({
        id,
        kind: "job",
        title: str(row.number),
        subtitle: [device, str(row.customer_name), str(row.status)].filter(Boolean).join(" · "),
        href: `job:${id}`,
      });
    }
  }

  if (permits(actor, "quotes.edit")) {
    // Quotes surface via their jobs — match job number / device / customer.
    const quoteRows = await many(
      db,
      `SELECT q.id, q.status, q.version, q.total_cents, j.id AS job_id, j.number AS job_number,
              j.brand, j.model, c.name AS customer_name
       FROM quotes q
       JOIN jobs j ON j.id = q.job_id
       JOIN customers c ON c.id = j.customer_id
       WHERE j.number ILIKE $1
          OR j.imei ILIKE $1
          OR j.serial_number ILIKE $1
          OR j.model ILIKE $1
          OR j.brand ILIKE $1
          OR c.name ILIKE $1
          OR CAST(q.id AS TEXT) ILIKE $1
       ORDER BY COALESCE(q.issued_at, q.created_at) DESC
       LIMIT ${LIMIT}`,
      [pattern],
    );
    for (const row of quoteRows) {
      const id = str(row.id);
      const jobId = str(row.job_id);
      const device = `${str(row.brand)} ${str(row.model)}`.trim();
      const total =
        row.total_cents == null ? "" : `$${(Number(row.total_cents) / 100).toFixed(2)}`;
      quotes.push({
        id,
        kind: "quote",
        title: `Quote v${str(row.version)} · ${str(row.job_number)}`,
        subtitle: [str(row.status), device, str(row.customer_name), total].filter(Boolean).join(" · "),
        href: `job:${jobId}`,
      });
    }
  }

  if (permits(actor, "inventory.view")) {
    const partRows = await many(
      db,
      `SELECT id, sku, barcode, name, bin, on_hand, reserved
       FROM parts
       WHERE active = 1 AND (name ILIKE $1 OR sku ILIKE $1 OR barcode ILIKE $1)
       ORDER BY name
       LIMIT ${LIMIT}`,
      [pattern],
    );
    for (const row of partRows) {
      const id = str(row.id);
      const onHand = Number(row.on_hand ?? 0);
      const reserved = Number(row.reserved ?? 0);
      const bin = str(row.bin);
      parts.push({
        id,
        kind: "part",
        title: str(row.name),
        subtitle: [str(row.sku), bin ? `Bin ${bin}` : "", `Avail ${Math.max(0, onHand - reserved)}`]
          .filter(Boolean)
          .join(" · "),
        href: `part:${id}`,
      });
    }
  }

  return { q, customers, jobs, quotes, parts };
}
