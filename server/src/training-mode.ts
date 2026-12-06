import type { Db } from "./db.js";
import { HttpError, audit, permits, setting, type Actor } from "./util.js";
import {
  DEFAULT_TRAINING,
  applyTrainingModeSwitch,
  currentTrainingEmployeeId,
  getProductionDb,
  isolationForDb,
  isEmployeeInTraining,
  isTrainingDbActive,
  type TrainingModeSettings,
} from "./training-isolation.js";

export { DEFAULT_TRAINING, type TrainingModeSettings };

export async function getTrainingMode(db: Db, actor?: Actor): Promise<TrainingModeSettings & { isolatedDb?: boolean }> {
  const isolation = isolationForDb(db);
  // Prefer production setting so the toggle remains authoritative even while the
  // active business DB is the isolated training database.
  let stored: TrainingModeSettings;
  try {
    const production = getProductionDb(isolation);
    stored = await setting(production, "training_mode", DEFAULT_TRAINING);
  } catch {
    stored = await setting(db, "training_mode", DEFAULT_TRAINING);
  }
  const employeeId = actor?.id ?? currentTrainingEmployeeId();
  const enabled = employeeId ? isEmployeeInTraining(employeeId, isolation) : false;
  return {
    ...stored,
    enabled,
    isolatedDb: employeeId ? isTrainingDbActive(employeeId, isolation) : false,
  };
}

export async function saveTrainingMode(db: Db, actor: Actor, patch: Partial<TrainingModeSettings>) {
  if (!permits(actor, "users.manage") && actor.role !== "owner") {
    throw new HttpError(403, "Only owners/admins can change training mode.");
  }
  const isolation = isolationForDb(db);
  const current = await getTrainingMode(db, actor);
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
    production = getProductionDb(isolation);
  } catch {
    production = db;
  }
  await applyTrainingModeSwitch(production, next, actor);
  await audit(production, actor.id, "settings.training_mode", "settings", "training_mode", {
    enabled: isEmployeeInTraining(actor.id, isolation),
    isolatedDb: isTrainingDbActive(actor.id, isolation),
    employeeId: actor.id,
  });
  return {
    ...next,
    enabled: isEmployeeInTraining(actor.id, isolation),
    isolatedDb: isTrainingDbActive(actor.id, isolation),
  };
}

export async function assertNotTrainingBlocked(db: Db, action: "payment" | "sms" | "email") {
  const isolation = isolationForDb(db);
  const employeeId = currentTrainingEmployeeId();
  const inTraining =
    isTrainingDbActive(employeeId, isolation) ||
    (employeeId != null && isEmployeeInTraining(employeeId, isolation));
  if (!inTraining) return;
  const mode = await getTrainingMode(db);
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
