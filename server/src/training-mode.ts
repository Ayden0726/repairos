import type { Db } from "./db.js";
import { HttpError, audit, permits, setting, type Actor } from "./util.js";
import {
  DEFAULT_TRAINING,
  applyTrainingModeSwitch,
  getProductionDb,
  isTrainingDbActive,
  type TrainingModeSettings,
} from "./training-isolation.js";

export { DEFAULT_TRAINING, type TrainingModeSettings };

export async function getTrainingMode(db: Db): Promise<TrainingModeSettings> {
  // Prefer production setting so the toggle remains authoritative even while the
  // active business DB is the isolated training database.
  try {
    const production = getProductionDb();
    return setting(production, "training_mode", DEFAULT_TRAINING);
  } catch {
    return setting(db, "training_mode", DEFAULT_TRAINING);
  }
}

export async function saveTrainingMode(db: Db, actor: Actor, patch: Partial<TrainingModeSettings>) {
  if (!permits(actor, "users.manage") && actor.role !== "owner") {
    throw new HttpError(403, "Only owners/admins can change training mode.");
  }
  const current = await getTrainingMode(db);
  const next: TrainingModeSettings = {
    ...current,
    ...patch,
    // Hard safety: never allow live money/comms while training is on.
    allowLivePayments: patch.enabled === true ? false : (patch.allowLivePayments ?? current.allowLivePayments),
    allowLiveSms: patch.enabled === true ? false : (patch.allowLiveSms ?? current.allowLiveSms),
    allowLiveEmail: patch.enabled === true ? false : (patch.allowLiveEmail ?? current.allowLiveEmail),
  };
  if (next.enabled) {
    next.allowLivePayments = false;
    next.allowLiveSms = false;
    next.allowLiveEmail = false;
  }
  let production = db;
  try {
    production = getProductionDb();
  } catch {
    production = db;
  }
  await applyTrainingModeSwitch(production, next);
  await audit(production, actor.id, "settings.training_mode", "settings", "training_mode", {
    enabled: next.enabled,
    isolatedDb: isTrainingDbActive(),
  });
  return { ...next, isolatedDb: isTrainingDbActive() };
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
