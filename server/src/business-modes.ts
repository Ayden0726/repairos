import type { Db } from "./db.js";
import { HttpError, audit, can, permits, putSetting, setting, type Actor } from "./util.js";

export type OperatingMode = "home_workshop" | "small_shop" | "retail" | "multi_location";

export type BusinessModules = {
  mobileRepairs: boolean;
  tabletRepairs: boolean;
  laptopRepairs: boolean;
  desktopRepairs: boolean;
  consoleRepairs: boolean;
  retailAccessories: boolean;
  refurbishedDevices: boolean;
  buybackTradeIns: boolean;
  staffing: boolean;
  repairBays: boolean;
  complexScheduling: boolean;
  multiLocation: boolean;
};

export type BusinessModeSettings = {
  operatingMode: OperatingMode;
  modules: BusinessModules;
};

export const DEFAULT_BUSINESS_MODE: BusinessModeSettings = {
  operatingMode: "small_shop",
  modules: {
    mobileRepairs: true,
    tabletRepairs: true,
    laptopRepairs: true,
    desktopRepairs: true,
    consoleRepairs: true,
    retailAccessories: true,
    refurbishedDevices: true,
    buybackTradeIns: true,
    staffing: true,
    repairBays: true,
    complexScheduling: true,
    multiLocation: false,
  },
};

function modulesForMode(mode: OperatingMode): BusinessModules {
  const base = { ...DEFAULT_BUSINESS_MODE.modules };
  if (mode === "home_workshop") {
    return {
      ...base,
      staffing: false,
      repairBays: false,
      complexScheduling: false,
      multiLocation: false,
    };
  }
  if (mode === "small_shop") {
    return { ...base, multiLocation: false };
  }
  if (mode === "retail") {
    return { ...base, multiLocation: false };
  }
  return { ...base, multiLocation: true, staffing: true, repairBays: true, complexScheduling: true };
}

export async function getBusinessMode(db: Db): Promise<BusinessModeSettings> {
  return setting(db, "business_mode", DEFAULT_BUSINESS_MODE);
}

export async function saveBusinessMode(
  db: Db,
  actor: Actor,
  input: { operatingMode?: OperatingMode; modules?: Partial<BusinessModules> },
) {
  if (!permits(actor, "users.manage") && actor.role !== "owner") {
    throw new HttpError(403, "You do not have permission to change operating mode.");
  }
  const current = await getBusinessMode(db);
  const mode = input.operatingMode ?? current.operatingMode;
  const defaults = modulesForMode(mode);
  const modules = { ...defaults, ...(input.modules ?? {}), ...(input.operatingMode ? {} : {}) };
  // When mode changes, reset to mode defaults then apply optional overrides
  const next: BusinessModeSettings = {
    operatingMode: mode,
    modules: input.operatingMode
      ? { ...defaults, ...(input.modules ?? {}) }
      : { ...current.modules, ...(input.modules ?? {}) },
  };
  // Changing mode never deletes records — settings only.
  await putSetting(db, "business_mode", next);
  await audit(db, actor.id, "settings.business_mode", "settings", "business_mode", {
    operatingMode: next.operatingMode,
  });
  return next;
}
