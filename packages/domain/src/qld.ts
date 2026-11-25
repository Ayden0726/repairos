/** Calendar months in Australia/Brisbane civil dates (YYYY-MM-DD). */

export function addCalendarMonths(isoDate: string, months: number): string {
  const match = /^(\d{4})-(\d{2})-(\d{2})$/.exec(isoDate);
  if (!match) throw new Error("date must be YYYY-MM-DD");
  const year = Number(match[1]);
  const month = Number(match[2]);
  const day = Number(match[3]);
  const start = new Date(Date.UTC(year, month - 1 + months, 1));
  const last = new Date(Date.UTC(start.getUTCFullYear(), start.getUTCMonth() + 1, 0)).getUTCDate();
  const clamped = Math.min(day, last);
  const out = new Date(Date.UTC(start.getUTCFullYear(), start.getUTCMonth(), clamped));
  return out.toISOString().slice(0, 10);
}

/** Six-month review date is counted from the formal notice, not the ready date or a reminder. */
export function sixMonthReviewDate(formalNoticeDate: string): string {
  return addCalendarMonths(formalNoticeDate, 6);
}

export function reviewTaskDue(today: string, formalNoticeDate: string | null): boolean {
  if (!formalNoticeDate) return false;
  return today >= sixMonthReviewDate(formalNoticeDate);
}

export const QLD_STEPS = [
  "signage",
  "notice_and_service",
  "publication",
  "further_waiting_period",
  "auction",
  "surplus_proceeds",
] as const;

export type QldStep = (typeof QLD_STEPS)[number];

/** Reaching the review date never disposes of the device. It only opens an owner review. */
export function disposalAllowed(): { allowed: false; reason: string } {
  return {
    allowed: false,
    reason: "Workshop OS never erases, recycles, dismantles, sells, or transfers an uncollected device into stock.",
  };
}

export function voluntarySurrenderAllowed(): { allowed: false; reason: string } {
  return {
    allowed: false,
    reason: "Voluntary surrender for recycling or parts stays off until the wording and process have been legally reviewed.",
  };
}
