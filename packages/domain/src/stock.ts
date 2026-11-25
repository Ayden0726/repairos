export type Reservation = {
  id: string;
  jobId: string;
  partId: string;
  qty: number;
  status: "reserved" | "fitted" | "released";
  idempotencyKey: string;
};

export type StockSnapshot = {
  onHand: number;
  reserved: number;
  reservations: Reservation[];
};

export function available(stock: Pick<StockSnapshot, "onHand" | "reserved">): number {
  return stock.onHand - stock.reserved;
}

export type ReserveResult =
  | { ok: true; stock: StockSnapshot; reservedNow: number; shortfall: number; replay: boolean }
  | { ok: false; error: "insufficient" };

/**
 * Reserve what is available. A retry with the same key does not reserve again.
 * Two jobs cannot both take the last unit: the second receives a shortfall.
 */
export function reserveStock(
  stock: StockSnapshot,
  input: { id: string; jobId: string; partId: string; qty: number; idempotencyKey: string },
): ReserveResult {
  if (!Number.isInteger(input.qty) || input.qty <= 0) throw new Error("qty must be a positive integer");
  const existing = stock.reservations.find((row) => row.idempotencyKey === input.idempotencyKey);
  if (existing) {
    return { ok: true, stock, reservedNow: existing.status === "reserved" ? existing.qty : 0, shortfall: 0, replay: true };
  }
  const already = stock.reservations
    .filter((row) => row.jobId === input.jobId && row.partId === input.partId && row.status === "reserved")
    .reduce((sum, row) => sum + row.qty, 0);
  const stillNeeded = Math.max(input.qty - already, 0);
  const take = Math.min(Math.max(available(stock), 0), stillNeeded);
  const shortfall = stillNeeded - take;
  if (take === 0 && stillNeeded > 0 && available(stock) <= 0 && input.qty > already) {
    return {
      ok: true,
      stock,
      reservedNow: 0,
      shortfall,
      replay: false,
    };
  }
  const reservations = [...stock.reservations];
  if (take > 0) {
    reservations.push({
      id: input.id,
      jobId: input.jobId,
      partId: input.partId,
      qty: take,
      status: "reserved",
      idempotencyKey: input.idempotencyKey,
    });
  }
  return {
    ok: true,
    stock: { ...stock, reserved: stock.reserved + take, reservations },
    reservedNow: take,
    shortfall,
    replay: false,
  };
}

export function releaseJobReservations(stock: StockSnapshot, jobId: string): StockSnapshot {
  let released = 0;
  const reservations = stock.reservations.map((row) => {
    if (row.jobId === jobId && row.status === "reserved") {
      released += row.qty;
      return { ...row, status: "released" as const };
    }
    return row;
  });
  return { ...stock, reserved: stock.reserved - released, reservations };
}

export function fitReserved(
  stock: StockSnapshot,
  input: { jobId: string; partId: string; qty: number },
): StockSnapshot {
  let remaining = input.qty;
  const reservations = stock.reservations.map((row) => {
    if (remaining <= 0) return row;
    if (row.jobId !== input.jobId || row.partId !== input.partId || row.status !== "reserved") return row;
    if (row.qty > remaining) {
      throw new Error("split fit is not supported; fit the reserved quantity");
    }
    remaining -= row.qty;
    return { ...row, status: "fitted" as const };
  });
  if (remaining !== 0) throw new Error("not enough reserved stock to fit");
  return {
    onHand: stock.onHand - input.qty,
    reserved: stock.reserved - input.qty,
    reservations,
  };
}

export type ReceiptAllocation = {
  onHandDelta: number;
  reservedDelta: number;
  allocatedToJob: number;
  availableAdded: number;
};

/** Received units go to the approved job while it still needs them. A cancelled job receives into available stock. */
export function allocateReceipt(input: {
  qty: number;
  jobStatus: "approved" | "cancelled" | "other";
  stillNeeded: number;
}): ReceiptAllocation {
  if (!Number.isInteger(input.qty) || input.qty <= 0) throw new Error("qty must be a positive integer");
  if (input.jobStatus !== "approved") {
    return { onHandDelta: input.qty, reservedDelta: 0, allocatedToJob: 0, availableAdded: input.qty };
  }
  const allocated = Math.min(input.qty, Math.max(input.stillNeeded, 0));
  const leftover = input.qty - allocated;
  return {
    onHandDelta: input.qty,
    reservedDelta: allocated,
    allocatedToJob: allocated,
    availableAdded: leftover,
  };
}
