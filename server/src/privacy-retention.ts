/**
 * Configurable retention policies — never auto-delete required financial/warranty/audit records.
 */
import type { Db } from "./db.js";
import { HttpError, audit, can, permits, putSetting, setting, type Actor } from "./util.js";

export type RetentionPolicy = {
  customerInactiveYears: number;
  devicePhotosDaysAfterHandover: number;
  removeDevicePasscodesDaysAfterHandover: number;
  softDeleteCustomers: boolean;
  note: string;
};

export const DEFAULT_RETENTION: RetentionPolicy = {
  customerInactiveYears: 7,
  devicePhotosDaysAfterHandover: 365,
  removeDevicePasscodesDaysAfterHandover: 14,
  softDeleteCustomers: true,
  note: "Financial, warranty, and audit records are retained regardless of these timers. Australian legal review recommended.",
};

export async function getRetentionPolicy(db: Db): Promise<RetentionPolicy> {
  return setting(db, "retention_policy", DEFAULT_RETENTION);
}

export async function saveRetentionPolicy(db: Db, actor: Actor, patch: Partial<RetentionPolicy>) {
  if (actor.role !== "owner" && !permits(actor, "users.manage")) {
    throw new HttpError(403, "Only owners can edit retention policy.");
  }
  const next = { ...(await getRetentionPolicy(db)), ...patch };
  next.customerInactiveYears = Math.max(1, Math.min(30, Math.floor(next.customerInactiveYears)));
  next.devicePhotosDaysAfterHandover = Math.max(30, Math.min(3650, Math.floor(next.devicePhotosDaysAfterHandover)));
  next.removeDevicePasscodesDaysAfterHandover = Math.max(
    1,
    Math.min(180, Math.floor(next.removeDevicePasscodesDaysAfterHandover)),
  );
  await putSetting(db, "retention_policy", next);
  await audit(db, actor.id, "settings.retention", "settings", "retention_policy", {
    customerInactiveYears: next.customerInactiveYears,
  });
  return next;
}
