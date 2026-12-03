import { beforeAll, describe, expect, it } from "vitest";
import { createApp } from "../src/create-app.js";
import { openMemory, type Db } from "../src/db.js";
import { id, nowIso } from "../src/util.js";

describe("customer duplicate detection and merge safeguards", () => {
  let db: Db;
  let app: Awaited<ReturnType<typeof createApp>>;
  let token: string;

  beforeAll(async () => {
    db = await openMemory();
    app = await createApp(db, { dataDir: "/tmp/wos-dup-test" });
    await app.ready();
    await app.inject({
      method: "POST",
      url: "/api/setup",
      headers: { "content-type": "application/json" },
      payload: JSON.stringify({
        name: "Owner",
        email: "owner@techbench.nq",
        password: "password1234",
      }),
    });
    const login = await app.inject({
      method: "POST",
      url: "/api/auth/login",
      headers: { "content-type": "application/json" },
      payload: JSON.stringify({ email: "owner@techbench.nq", password: "password1234" }),
    });
    token = JSON.parse(login.body).token;
  });

  async function api(method: string, url: string, body?: unknown) {
    const res = await app.inject({
      method,
      url,
      headers: {
        authorization: `Bearer ${token}`,
        ...(body ? { "content-type": "application/json" } : {}),
      },
      payload: body ? JSON.stringify(body) : undefined,
    });
    return { status: res.statusCode, json: res.body ? JSON.parse(res.body) : null, body: res.body };
  }

  it("finds duplicates by normalised phone and email", async () => {
    const a = id();
    const b = id();
    const c = id();
    const at = nowIso();
    await db.query(
      `INSERT INTO customers(id, name, phone, email, notes, created_at) VALUES ($1,$2,$3,$4,$5,$6)`,
      [a, "Ada One", "0400 111 222", "ada@example.com", "", at],
    );
    await db.query(
      `INSERT INTO customers(id, name, phone, email, notes, created_at) VALUES ($1,$2,$3,$4,$5,$6)`,
      [b, "Ada Two", "+61 400 111 222", "other@example.com", "", at],
    );
    await db.query(
      `INSERT INTO customers(id, name, phone, email, notes, created_at) VALUES ($1,$2,$3,$4,$5,$6)`,
      [c, "Bea", "0499 000 111", "ADA@example.com", "", at],
    );

    const found = await api("GET", "/api/customers/duplicates");
    expect(found.status).toBe(200);
    expect(found.json.count).toBeGreaterThanOrEqual(2);
    const phoneGroup = found.json.groups.find((g: { reason: string }) => g.reason === "phone");
    const emailGroup = found.json.groups.find((g: { reason: string }) => g.reason === "email");
    expect(phoneGroup.customers.map((x: { id: string }) => x.id).sort()).toEqual([a, b].sort());
    expect(emailGroup.customers.map((x: { id: string }) => x.id).sort()).toEqual([a, c].sort());
  });

  it("rejects merge of unrelated customers and merges matching ones", async () => {
    const keep = id();
    const unrelated = id();
    const twin = id();
    const at = nowIso();
    await db.query(
      `INSERT INTO customers(id, name, phone, email, notes, created_at) VALUES ($1,$2,$3,$4,$5,$6)`,
      [keep, "Keep Person", "0411222333", "keep@example.com", "", at],
    );
    await db.query(
      `INSERT INTO customers(id, name, phone, email, notes, created_at) VALUES ($1,$2,$3,$4,$5,$6)`,
      [unrelated, "Someone Else", "0499888777", "else@example.com", "", at],
    );
    await db.query(
      `INSERT INTO customers(id, name, phone, email, notes, created_at) VALUES ($1,$2,$3,$4,$5,$6)`,
      [twin, "Keep Person", "0411 222 333", "", "old notes", at],
    );

    const bad = await api("POST", "/api/customers/merge", { keepId: keep, mergeId: unrelated });
    expect(bad.status).toBe(409);

    const ok = await api("POST", "/api/customers/merge", { keepId: keep, mergeId: twin });
    expect(ok.status).toBe(200);
    expect(ok.json.id).toBe(keep);

    const gone = await db.query(`SELECT id FROM customers WHERE id = $1`, [twin]);
    expect(gone.rows.length).toBe(0);
  });
});
