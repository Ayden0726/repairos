import os from "node:os";
import path from "node:path";
import { afterEach, describe, expect, it } from "vitest";
import { openMemory } from "../src/db.js";
import { HttpError } from "../src/util.js";
import {
  applyTrainingModeSwitch,
  bindTrainingEmployee,
  enterTrainingRequestContext,
  getActiveBusinessDb,
  getProductionDb,
  installTrainingIsolation,
  isolationForDb,
  isEmployeeInTraining,
  isTrainingDbActive,
  runWithTrainingRequestContext,
  trainingUnavailableOnPostgresMessage,
} from "../src/training-isolation.js";

const originalDatabaseUrl = process.env.DATABASE_URL;
const originalTrainingUrl = process.env.TRAINING_DATABASE_URL;

afterEach(() => {
  if (originalDatabaseUrl === undefined) delete process.env.DATABASE_URL;
  else process.env.DATABASE_URL = originalDatabaseUrl;
  if (originalTrainingUrl === undefined) delete process.env.TRAINING_DATABASE_URL;
  else process.env.TRAINING_DATABASE_URL = originalTrainingUrl;
  enterTrainingRequestContext(null);
});

describe("training isolation", () => {
  it("requires TRAINING_DATABASE_URL on Postgres instead of a shared memory sandbox", async () => {
    process.env.DATABASE_URL = "postgres://example/workshop";
    delete process.env.TRAINING_DATABASE_URL;

    const production = await openMemory();
    const proxy = await installTrainingIsolation(production, path.join(os.tmpdir(), `wos-train-${Date.now()}`));
    expect(isolationForDb(proxy)).toBeTruthy();

    const actor = { id: "emp-owner", name: "Owner", email: "o@example.com", role: "owner" as const };
    await expect(
      applyTrainingModeSwitch(
        production,
        {
          enabled: true,
          bannerText: "TRAINING",
          allowLivePayments: false,
          allowLiveSms: false,
          allowLiveEmail: false,
        },
        actor,
      ),
    ).rejects.toMatchObject({
      status: 503,
      message: trainingUnavailableOnPostgresMessage(),
    });
    expect(isEmployeeInTraining(actor.id, isolationForDb(production))).toBe(false);
  });

  it("routes only the training employee to the training DB", async () => {
    delete process.env.DATABASE_URL;
    delete process.env.TRAINING_DATABASE_URL;

    const production = await openMemory();
    const dataDir = path.join(os.tmpdir(), `wos-train-iso-${Date.now()}`);
    const proxy = await installTrainingIsolation(production, dataDir);
    const isolation = isolationForDb(proxy);

    const owner = { id: "emp-owner", name: "Owner", email: "o@example.com", role: "owner" as const };
    const tech = { id: "emp-tech", name: "Tech", email: "t@example.com", role: "technician" as const };

    await applyTrainingModeSwitch(
      production,
      {
        enabled: true,
        bannerText: "TRAINING",
        allowLivePayments: false,
        allowLiveSms: false,
        allowLiveEmail: false,
      },
      owner,
    );

    expect(isEmployeeInTraining(owner.id, isolation)).toBe(true);
    expect(isEmployeeInTraining(tech.id, isolation)).toBe(false);

    await new Promise<void>((resolve, reject) => {
      runWithTrainingRequestContext(isolation, () => {
        try {
          bindTrainingEmployee(owner.id);
          expect(isTrainingDbActive(owner.id, isolation)).toBe(true);
          expect(getActiveBusinessDb(isolation)).not.toBe(getProductionDb(isolation));

          bindTrainingEmployee(tech.id);
          expect(isTrainingDbActive(tech.id, isolation)).toBe(false);
          expect(getActiveBusinessDb(isolation)).toBe(getProductionDb(isolation));
          resolve();
        } catch (error) {
          reject(error);
        }
      });
    });
  });

  it("surfaces HttpError details for API clients", () => {
    const err = new HttpError(503, trainingUnavailableOnPostgresMessage(), { code: "training_db_required" });
    expect(err.status).toBe(503);
    expect(err.details.code).toBe("training_db_required");
  });
});
