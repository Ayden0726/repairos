import os from "node:os";
import path from "node:path";
import { afterAll, beforeAll, describe, expect, it } from "vitest";
import type { FastifyInstance } from "fastify";
import { createApp } from "../src/create-app.js";
import { openMemory } from "../src/db.js";
import type { Db } from "../src/db.js";
import { createEmployee } from "../src/employees-v3.js";
import { actorFromToken } from "../src/commands.js";

let app: FastifyInstance;
let db: Db;
let ownerToken: string;
let adminToken: string;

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
  app = await createApp(db, { dataDir: path.join(os.tmpdir(), `wos-roles-${Date.now()}`) });
  await app.ready();
  const setup = await api("POST", "/api/setup", null, {
    name: "Alex Owner",
    email: "owner@example.com",
    password: "BenchSecure!2026",
  });
  ownerToken = setup.json.token;
  const owner = await actorFromToken(db, ownerToken);
  const created = await createEmployee(db, owner!, {
    firstName: "Sam",
    lastName: "Admin",
    email: "admin@example.com",
    role: "admin",
  });
  const login = await api("POST", "/api/auth/login", null, {
    email: "admin@example.com",
    password: created.temporaryPassword,
  });
  await api("POST", "/api/auth/complete-setup", login.json.token, {
    temporaryPassword: created.temporaryPassword,
    newPassword: "admin-pass-2026",
    confirmPassword: "admin-pass-2026",
  });
  const adminLogin = await api("POST", "/api/auth/login", null, {
    email: "admin@example.com",
    password: "admin-pass-2026",
  });
  adminToken = adminLogin.json.token;
});

afterAll(async () => {
  await app.close();
});

describe("custom roles", () => {
  it("lists builtins and creates duplicate custom templates", async () => {
    const catalogue = await api("GET", "/api/roles", ownerToken);
    expect(catalogue.status).toBe(200);
    expect(catalogue.json.roles.some((r: { role: string }) => r.role === "owner")).toBe(true);
    expect(catalogue.json.roles.find((r: { role: string }) => r.role === "owner").editable).toBe(false);

    const created = await api("POST", "/api/roles/custom", ownerToken, {
      name: "Senior counter",
      summary: "Counter plus reports",
      baseRole: "counter",
      grants: ["reports.view"],
    });
    expect(created.status).toBe(200);
    expect(created.json.permissions).toContain("reports.view");

    const dupe = await api("POST", `/api/roles/custom/${created.json.id}/duplicate`, ownerToken, {});
    expect(dupe.status).toBe(200);
    expect(dupe.json.name).toContain("Copy of");

    const deniedOwnerPerm = await api("POST", "/api/roles/custom", adminToken, {
      name: "Bad admin role",
      baseRole: "manager",
      grants: ["backup.manage"],
    });
    expect(deniedOwnerPerm.status).toBe(403);
  });

  it("blocks owner account permission overrides", async () => {
    const owner = await api("GET", "/api/employees/v3", ownerToken);
    const ownerRow = owner.json.employees.find((e: { role: string }) => e.role === "owner");
    const patch = await api("PATCH", `/api/employees/v3/${ownerRow.id}`, ownerToken, {
      permissionOverrides: { grant: ["reports.view"] },
    });
    expect(patch.status).toBe(409);
  });
});