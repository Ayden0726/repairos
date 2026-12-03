/**
 * Reorder suggestions from min stock, recent usage, reservations, and incoming POs.
 * Does not place supplier orders automatically.
 */
import type { Db } from "./db.js";
import { many, num, str } from "./util.js";

export async function reorderSuggestions(db: Db, opts?: { days?: number; limit?: number }) {
  const days = Math.max(7, Math.min(180, opts?.days ?? 30));
  const limit = Math.max(1, Math.min(200, opts?.limit ?? 50));
  const since = new Date(Date.now() - days * 86_400_000).toISOString();

  const parts = await many(
    db,
    `SELECT p.*, sl.code AS location_code
     FROM parts p
     LEFT JOIN storage_locations sl ON sl.id = p.location_id
     WHERE p.active = 1
     ORDER BY p.name`,
  );

  const usageRows = await many(
    db,
    `SELECT part_id, SUM(CASE WHEN qty < 0 THEN -qty ELSE 0 END)::int AS used
     FROM stock_movements
     WHERE at >= $1 AND kind IN ('fit','pos_sale','consume','repair')
     GROUP BY part_id`,
    [since],
  ).catch(() =>
    many(
      db,
      `SELECT part_id, SUM(CASE WHEN qty < 0 THEN -qty ELSE 0 END)::int AS used
       FROM stock_movements
       WHERE at >= $1
       GROUP BY part_id`,
      [since],
    ),
  );
  const usedByPart = new Map<string, number>();
  for (const row of usageRows) usedByPart.set(str(row.part_id), num(row.used));

  const incomingRows = await many(
    db,
    `SELECT part_id, SUM(qty_ordered - COALESCE(qty_received,0))::int AS incoming
     FROM supplier_order_lines
     WHERE qty_ordered > COALESCE(qty_received,0)
     GROUP BY part_id`,
  ).catch(() => [] as any[]);
  const incomingByPart = new Map<string, number>();
  for (const row of incomingRows) incomingByPart.set(str(row.part_id), Math.max(0, num(row.incoming)));

  const suggestions = [];
  for (const part of parts) {
    const onHand = num(part.on_hand);
    const reserved = num(part.reserved);
    const available = onHand - reserved;
    const reorderPoint = num(part.reorder_point);
    const used = usedByPart.get(str(part.id)) ?? 0;
    const incoming = incomingByPart.get(str(part.id)) ?? 0;
    const daily = used / days;
    const coverDays = daily > 0 ? available / daily : null;
    const suggestedQty = Math.max(
      0,
      reorderPoint > 0 ? reorderPoint - available - incoming : Math.ceil(daily * 14) - available - incoming,
    );
    const needs =
      (reorderPoint > 0 && available + incoming <= reorderPoint) ||
      (reorderPoint <= 0 && daily > 0 && available + incoming < daily * 7);
    if (!needs && suggestedQty <= 0) continue;
    suggestions.push({
      partId: str(part.id),
      sku: str(part.sku),
      name: str(part.name),
      locationCode: part.location_code == null ? null : str(part.location_code),
      available,
      reserved,
      onHand,
      reorderPoint,
      usedLastDays: used,
      days,
      incoming,
      suggestedOrderQty: Math.max(suggestedQty, 1),
      coverDays,
      reason:
        reorderPoint > 0 && available + incoming <= reorderPoint
          ? "At or below reorder point"
          : "Usage trend suggests low cover",
    });
  }

  suggestions.sort((a, b) => b.suggestedOrderQty - a.suggestedOrderQty || a.name.localeCompare(b.name));
  return {
    days,
    suggestions: suggestions.slice(0, limit),
    note: "Suggestions only — no supplier order is placed until an authorised employee creates one.",
  };
}
