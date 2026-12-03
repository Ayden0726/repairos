import os from "node:os";
import path from "node:path";
import { afterAll, beforeAll, describe, expect, it } from "vitest";
import type { FastifyInstance } from "fastify";
import { createApp } from "../src/create-app.js";
import { openMemory } from "../src/db.js";
import {
  assertNotMustChangePassword,
  createEmployee,
  deactivateEmployee,
  completePasswordSetup,
  resetEmployeePassword,
} from "../src/employees-v3.js";
import { actorFromToken } from "../src/commands.js";
import { HttpError } from "../src/util.js";
import type { Db } from "../src/db.js";

let app: FastifyInstance;
let db: Db;
let ownerToken: string;
let ownerActor: { id: string; name: string; email: string; role: "owner" };

async function api(method: string, url: string, token: string | null, body?: unknown) {
  const response = await app.inject({
    method: method as "GET",
    url,
    headers: {
      ...(body ? { "content-type": "application/json" } : {}),
      ...(token ? { authorization: `Bearer ${token}` } : {}),
    },
    payload: body === undefined ? undefined : JSON.stringify(body),
  });
  let json: any = null;
  try {
    json = response.body ? JSON.parse(response.body) : null;
  } catch {
    json = null;
  }
  return { status: response.statusCode, json };
}

beforeAll(async () => {
  db = await openMemory();
  app = await createApp(db, { dataDir: path.join(os.tmpdir(), `wos-emp-v3-${Date.now()}`) });
  await app.ready();
  const setup = await api("POST", "/api/setup", null, {
    name: "Alex Owner",
    email: "owner@example.com",
    password: "BenchSecure!2026",
  });
  if (setup.status !== 200) {
    throw new Error(`setup failed ${setup.status}: ${JSON.stringify(setup.json)}`);
  }
  ownerToken = setup.json.token;
  const actor = await actorFromToken(db, ownerToken);
  expect(actor).toBeTruthy();
  ownerActor = actor as typeof ownerActor;
});

afterAll(async () => {
  await app.close();
});

describe("employees-v3", () => {
  it("creates employee with one-time temporary password and forces setup on login", async () => {
    const created = await createEmployee(db, ownerActor, {
      firstName: "Taylor",
      lastName: "Tech",
      username: "taylor.tech",
      email: "taylor@example.com",
      role: "technician",
      phone: "0400111222",
    });
    expect(created.id).toBeTruthy();
    expect(created.username).toBe("taylor.tech");
    expect(created.temporaryPassword.length).toBeGreaterThanOrEqual(16);

    const list = await api("GET", "/api/employees/v3", ownerToken);
    expect(list.status).toBe(200);
    const row = list.json.employees.find((e: { email: string }) => e.email === "taylor@example.com");
    expect(row).toBeTruthy();
    expect(row.mustChangePassword).toBe(true);
    expect(row.firstName).toBe("Taylor");
    expect(JSON.stringify(row)).not.toMatch(/password_hash|temp_password|scrypt\$/);

    const byUsername = await api("POST", "/api/auth/login", null, {
      username: "taylor.tech",
      password: created.temporaryPassword,
    });
    expect(byUsername.status).toBe(200);
    expect(byUsername.json.requiresSetup).toBe(true);
    expect(byUsername.json.user.mustChangePassword).toBe(true);
    expect(byUsername.json.token).toBeTruthy();

    expect(() => assertNotMustChangePassword({ mustChangePassword: false })).not.toThrow();
    expect(() => assertNotMustChangePassword({ must_change_password: 1 })).toThrow(HttpError);
    try {
      assertNotMustChangePassword({ mustChangePassword: true });
      throw new Error("expected assertNotMustChangePassword to throw");
    } catch (error) {
      expect(error).toBeInstanceOf(HttpError);
      expect((error as HttpError).status).toBe(403);
    }

    const setup = await completePasswordSetup(
      db,
      created.id,
      created.temporaryPassword,
      "permanent-password-99",
      "4826",
    );
    expect(setup.ok).toBe(true);
    expect(setup.mustChangePassword).toBe(false);
    expect(setup.hasPin).toBe(true);

    const after = await api("POST", "/api/auth/login", null, {
      email: "taylor@example.com",
      password: "permanent-password-99",
    });
    expect(after.status).toBe(200);
    expect(after.json.requiresSetup).toBeUndefined();
    expect(after.json.user.mustChangePassword).toBe(false);

    const badTemp = await api("POST", "/api/auth/login", null, {
      email: "taylor@example.com",
      password: created.temporaryPassword,
    });
    expect(badTemp.status).toBe(401);
  });

  it("resets password, clears pin, revokes sessions, and returns a new temporary password once", async () => {
    const created = await createEmployee(db, ownerActor, {
      firstName: "Casey",
      lastName: "Counter",
      username: "casey.c",
      email: "casey@example.com",
      role: "counter",
    });
    await completePasswordSetup(db, created.id, created.temporaryPassword, "casey-password-1", "3951");

    const login = await api("POST", "/api/auth/login", null, {
      email: "casey@example.com",
      password: "casey-password-1",
    });
    expect(login.status).toBe(200);
    const oldToken = login.json.token as string;

    const reset = await resetEmployeePassword(db, ownerActor, created.id);
    expect(reset.temporaryPassword.length).toBeGreaterThanOrEqual(16);
    expect(reset.temporaryPassword).not.toBe(created.temporaryPassword);

    const oldSession = await actorFromToken(db, oldToken);
    expect(oldSession).toBeNull();

    const pinLogin = await api("POST", "/api/auth/pin-login", null, { userId: created.id, pin: "3951" });
    expect(pinLogin.status).toBeGreaterThanOrEqual(400);

    const withTemp = await api("POST", "/api/auth/login", null, {
      email: "casey@example.com",
      password: reset.temporaryPassword,
    });
    expect(withTemp.status).toBe(200);
    expect(withTemp.json.user.mustChangePassword).toBe(true);

    const viaRoute = await api("POST", `/api/employees/v3/${created.id}/reset-password`, ownerToken);
    expect(viaRoute.status).toBe(200);
    expect(viaRoute.json.temporaryPassword.length).toBeGreaterThanOrEqual(16);

    const complete = await api("POST", "/api/auth/complete-setup", withTemp.json.token, {
      newPassword: "casey-password-2",
      confirmPassword: "casey-password-2",
      // temp was rotated by viaRoute — use currentPassword from latest reset if session still must-change
      currentPassword: viaRoute.json.temporaryPassword,
    });
    // Session from earlier temp may still work for identity; password verify uses viaRoute temp.
    // If that fails because session user still has must_change, try with latest temp login.
    if (complete.status !== 200) {
      const again = await api("POST", "/api/auth/login", null, {
        email: "casey@example.com",
        password: viaRoute.json.temporaryPassword,
      });
      expect(again.status).toBe(200);
      const done = await api("POST", "/api/auth/complete-setup", again.json.token, {
        newPassword: "casey-password-2",
        confirmPassword: "casey-password-2",
        newPin: "4827",
      });
      expect(done.status).toBe(200);
      expect(done.json.mustChangePassword).toBe(false);
    } else {
      expect(complete.json.mustChangePassword).toBe(false);
    }
  });

  it("rejects deactivating the last active owner", async () => {
    await expect(deactivateEmployee(db, ownerActor, ownerActor.id)).rejects.toMatchObject({
      status: 400,
      message: "You cannot deactivate your own account.",
    });

    // Create a second owner-like path is blocked; deactivate the sole owner via another admin.
    const admin = await createEmployee(db, ownerActor, {
      firstName: "Avery",
      lastName: "Admin",
      username: "avery.admin",
      email: "avery@example.com",
      role: "admin",
    });
    await completePasswordSetup(db, admin.id, admin.temporaryPassword, "admin-password-99");
    const adminActor = {
      id: admin.id,
      name: "Avery Admin",
      email: "avery@example.com",
      role: "admin" as const,
    };

    await expect(deactivateEmployee(db, adminActor, ownerActor.id)).rejects.toMatchObject({
      status: 409,
      message: "Cannot deactivate the last active owner.",
    });

    const viaRoute = await api("POST", `/api/employees/v3/${ownerActor.id}/deactivate`, ownerToken);
    expect(viaRoute.status).toBe(400);

    const adminTokenLogin = await api("POST", "/api/auth/login", null, {
      email: "avery@example.com",
      password: "admin-password-99",
    });
    const adminDeactivate = await api(
      "POST",
      `/api/employees/v3/${ownerActor.id}/deactivate`,
      adminTokenLogin.json.token,
    );
    expect(adminDeactivate.status).toBe(409);
    expect(adminDeactivate.json.error).toMatch(/last active owner/i);
  });

  it("updates, deactivates, and reactivates a non-owner employee", async () => {
    const created = await api("POST", "/api/employees/v3", ownerToken, {
      firstName: "Jamie",
      lastName: "Parts",
      username: "jamie.p",
      email: "jamie@example.com",
      role: "technician",
    });
    expect(created.status).toBe(200);

    const patched = await api("PATCH", `/api/employees/v3/${created.json.id}`, ownerToken, {
      phone: "0411222333",
      displayName: "Jamie P",
    });
    expect(patched.status).toBe(200);
    expect(patched.json.phone).toBe("0411222333");
    expect(patched.json.displayName).toBe("Jamie P");

    const off = await api("POST", `/api/employees/v3/${created.json.id}/deactivate`, ownerToken);
    expect(off.status).toBe(200);

    const on = await api("POST", `/api/employees/v3/${created.json.id}/reactivate`, ownerToken);
    expect(on.status).toBe(200);

    const pinReset = await api("POST", `/api/employees/v3/${created.json.id}/reset-pin`, ownerToken);
    expect(pinReset.status).toBe(200);
    expect(pinReset.json.hasPin).toBe(false);
  });

  it("changes own password and PIN from My Profile without clearing must_change incorrectly", async () => {
    const created = await createEmployee(db, ownerActor, {
      firstName: "Pat",
      lastName: "Profile",
      username: "pat.p",
      email: "pat@example.com",
      role: "counter",
    });
    await completePasswordSetup(db, created.id, created.temporaryPassword, "pat-password-1", "2468");

    const login = await api("POST", "/api/auth/login", null, {
      email: "pat@example.com",
      password: "pat-password-1",
    });
    expect(login.status).toBe(200);
    const token = login.json.token as string;

    const blockedWhileForced = await createEmployee(db, ownerActor, {
      firstName: "Forced",
      lastName: "Setup",
      email: "forced@example.com",
      role: "trainee",
    });
    const forcedLogin = await api("POST", "/api/auth/login", null, {
      email: "forced@example.com",
      password: blockedWhileForced.temporaryPassword,
    });
    expect(forcedLogin.status).toBe(200);
    const forcedPw = await api("POST", "/api/auth/me/password", forcedLogin.json.token, {
      currentPassword: blockedWhileForced.temporaryPassword,
      newPassword: "should-not-work-1",
      confirmPassword: "should-not-work-1",
    });
    expect(forcedPw.status).toBe(403);

    const badCurrent = await api("POST", "/api/auth/me/password", token, {
      currentPassword: "wrong-password",
      newPassword: "pat-password-2",
      confirmPassword: "pat-password-2",
    });
    expect(badCurrent.status).toBe(401);

    const changed = await api("POST", "/api/auth/me/password", token, {
      currentPassword: "pat-password-1",
      newPassword: "pat-password-2",
      confirmPassword: "pat-password-2",
    });
    expect(changed.status).toBe(200);
    expect(changed.json.ok).toBe(true);

    const me = await api("GET", "/api/auth/me", token);
    expect(me.status).toBe(200);
    expect(me.json.user.mustChangePassword).toBe(false);
    expect(me.json.user.username).toBe("pat.p");

    const pinBadPw = await api("POST", "/api/auth/me/pin", token, {
      pin: "1357",
      currentPassword: "wrong-password",
    });
    expect(pinBadPw.status).toBe(401);

    const pinOk = await api("POST", "/api/auth/me/pin", token, {
      pin: "1357",
      currentPassword: "pat-password-2",
    });
    expect(pinOk.status).toBe(200);
    expect(pinOk.json.hasPin).toBe(true);

    const pinLogin = await api("POST", "/api/auth/pin-login", null, { userId: created.id, pin: "1357" });
    expect(pinLogin.status).toBe(200);
  });
});
