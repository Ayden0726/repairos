/** Prescribed by Competition and Consumer Regulations 2010 (Cth) reg 91(2). Do not edit. */
export const REFURBISHED_GOODS_NOTICE =
  "Goods presented for repair may be replaced by refurbished goods of the same type rather than being repaired. Refurbished parts may be used to repair the goods.";

/** Reg 91(1)(a) requires a statement that repair may result in loss of the data. The sentence is fixed in the app. */
export const DATA_LOSS_NOTICE = "Repair of the goods may result in loss of the data.";

export const DRAFT_REPAIR_TERMS = `Repair approval. We will tell you about any diagnostic fee before you agree to it. We will ask you to approve the work and price before carrying out the repair. If the scope or price changes, we will ask you to approve the change.

Data and backups. Repairing your device may result in loss of data stored on it. Please back up your data before handing in your device if you can.

Collection. We will contact you when your device is ready to collect. Please contact us if you need more time or want to discuss collection. If your device is still uncollected six months after the required ready-for-collection notice, we may take further steps in accordance with Queensland law, including sale by public auction if the statutory requirements are met.

Consumer rights. These terms do not exclude, restrict or modify your rights and remedies under the Australian Consumer Law.`;

export const DIAGNOSTIC_POLICY_TEXT =
  "If you pay a diagnostic fee and later approve the repair on the same job, the amount actually paid and not refunded is applied to the repair total, up to the balance due. It is not charged again as extra income. If you decline the repair, the diagnostic fee stays payable on its own.";

export type JobStatus =
  | "checked_in"
  | "diagnosing"
  | "awaiting_approval"
  | "awaiting_parts"
  | "in_repair"
  | "testing"
  | "ready_for_pickup"
  | "collected"
  | "cancelled";

export const JOB_STATUS_LABEL: Record<JobStatus, string> = {
  checked_in: "Checked in",
  diagnosing: "Diagnosing",
  awaiting_approval: "Awaiting approval",
  awaiting_parts: "Awaiting parts",
  in_repair: "In repair",
  testing: "Testing",
  ready_for_pickup: "Ready for pickup",
  collected: "Collected",
  cancelled: "Cancelled",
};

export function suggestedNextAction(status: JobStatus): string {
  switch (status) {
    case "checked_in":
      return "Give the customer the terms and start diagnosis";
    case "diagnosing":
      return "Issue a quote";
    case "awaiting_approval":
      return "Wait for the customer to approve the quote";
    case "awaiting_parts":
      return "Order or receive the part";
    case "in_repair":
      return "Finish the repair and start testing";
    case "testing":
      return "Complete the post-repair checks";
    case "ready_for_pickup":
      return "Take the balance and hand the device over";
    case "collected":
      return "No further action";
    case "cancelled":
      return "No further action";
  }
}

export type JobPriority = "normal" | "urgent" | "same_day";

export const JOB_PRIORITY_LABEL: Record<JobPriority, string> = {
  normal: "Normal",
  urgent: "Urgent",
  same_day: "Same day",
};

/** Bench workflow stages for the ticket UI. */
export type TicketStage = "intake" | "quote" | "repair" | "ready" | "done";

export function ticketStage(status: JobStatus): TicketStage {
  switch (status) {
    case "checked_in":
      return "intake";
    case "diagnosing":
    case "awaiting_approval":
      return "quote";
    case "awaiting_parts":
    case "in_repair":
    case "testing":
      return "repair";
    case "ready_for_pickup":
      return "ready";
    case "collected":
    case "cancelled":
      return "done";
  }
}

export const TICKET_STAGE_LABEL: Record<TicketStage, string> = {
  intake: "Intake",
  quote: "Quote",
  repair: "Repair",
  ready: "Ready",
  done: "Done",
};

/** Manual status moves available from the ticket (ready/collected use dedicated routes). */
export const JOB_STATUS_TRANSITIONS: Record<JobStatus, JobStatus[]> = {
  checked_in: ["diagnosing", "cancelled"],
  diagnosing: ["awaiting_approval", "cancelled"],
  awaiting_approval: ["diagnosing", "cancelled"],
  awaiting_parts: ["in_repair", "cancelled"],
  in_repair: ["testing", "awaiting_parts", "cancelled"],
  testing: ["in_repair", "cancelled"],
  ready_for_pickup: ["cancelled"],
  collected: [],
  cancelled: [],
};

export function allowedManualStatuses(status: JobStatus): JobStatus[] {
  return JOB_STATUS_TRANSITIONS[status] ?? [];
}
