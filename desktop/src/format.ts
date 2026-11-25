import { formatAud } from "@workshop/domain";

export { formatAud };

export function formatDate(value?: string | null) {
  if (!value) return "—";
  const day = value.slice(0, 10);
  if (/^\d{4}-\d{2}-\d{2}$/.test(day)) {
    const [year, month, date] = day.split("-");
    return `${date}/${month}/${year}`;
  }
  return new Intl.DateTimeFormat("en-AU", { timeZone: "Australia/Brisbane", day: "2-digit", month: "2-digit", year: "numeric" }).format(new Date(value));
}

export function formatWhen(value?: string | null) {
  if (!value) return "—";
  return new Intl.DateTimeFormat("en-AU", {
    timeZone: "Australia/Brisbane",
    day: "2-digit",
    month: "2-digit",
    year: "numeric",
    hour: "numeric",
    minute: "2-digit",
  }).format(new Date(value));
}

export function dollarsToCents(value: string): number {
  const trimmed = value.trim().replace(/^A\$/i, "");
  if (!/^\d+(\.\d{1,2})?$/.test(trimmed)) throw new Error("Enter dollars and cents, such as 30.00.");
  const [dollars, cents = ""] = trimmed.split(".");
  return Number(dollars) * 100 + Number(cents.padEnd(2, "0"));
}

export function brisbaneToday() {
  return new Intl.DateTimeFormat("en-CA", { timeZone: "Australia/Brisbane", year: "numeric", month: "2-digit", day: "2-digit" }).format(new Date());
}
