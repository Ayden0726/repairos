import type { Db } from "./db.js";
import { HttpError, audit, can, permits, putSetting, setting, type Actor } from "./util.js";

export type TrainingModeSettings = {
  enabled: boolean;
  bannerText: string;
  allowLivePayments: boolean;
  allowLiveSms: boolean;
  allowLiveEmail: boolean;
};

export const DEFAULT_TRAINING: TrainingModeSettings = {
  enabled: false,
  bannerText: "TRAINING MODE — demonstration data only. Live payments and customer messages are disabled.",
  allowLivePayments: false,
  allowLiveSms: false,
  allowLiveEmail: false,
};

export async function getTrainingMode(db: Db): Promise<TrainingModeSettings> {
  return setting(db, "training_mode", DEFAULT_TRAINING);
}

export async function saveTrainingMode(db: Db, actor: Actor, patch: Partial<TrainingModeSettings>) {
  if (!permits(actor, "users.manage") && actor.role !== "owner") {
    throw new HttpError(403, "Only owners/admins can change training mode.");
  }
  const current = await getTrainingMode(db);
  const next: TrainingModeSettings = {
    ...current,
    ...patch,
    // Hard safety: never allow live money/comms while training is on unless explicitly forced later.
    allowLivePayments: patch.enabled === true ? false : (patch.allowLivePayments ?? current.allowLivePayments),
    allowLiveSms: patch.enabled === true ? false : (patch.allowLiveSms ?? current.allowLiveSms),
    allowLiveEmail: patch.enabled === true ? false : (patch.allowLiveEmail ?? current.allowLiveEmail),
  };
  if (next.enabled) {
    next.allowLivePayments = false;
    next.allowLiveSms = false;
    next.allowLiveEmail = false;
  }
  await putSetting(db, "training_mode", next);
  await audit(db, actor.id, "settings.training_mode", "settings", "training_mode", { enabled: next.enabled });
  return next;
}

export async function assertNotTrainingBlocked(
  db: Db,
  action: "payment" | "sms" | "email",
) {
  const mode = await getTrainingMode(db);
  if (!mode.enabled) return;
  if (action === "payment" && !mode.allowLivePayments) {
    throw new HttpError(409, "Training mode is on — live payments are disabled.");
  }
  if (action === "sms" && !mode.allowLiveSms) {
    throw new HttpError(409, "Training mode is on — live SMS is disabled.");
  }
  if (action === "email" && !mode.allowLiveEmail) {
    throw new HttpError(409, "Training mode is on — live email is disabled.");
  }
}
