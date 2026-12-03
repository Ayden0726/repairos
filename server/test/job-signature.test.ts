import os from "node:os";
import path from "node:path";
import { afterAll, beforeAll, describe, expect, it } from "vitest";
import type { FastifyInstance } from "fastify";
import { createApp } from "../src/create-app.js";
import { openMemory } from "../src/db.js";
const PNG =
  "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==";

let app: FastifyInstance;
let token: string;

async function api(method: string, url: string, body?: unknown, auth = true) {
  const response = await app.inject({
    method: method as "GET",
    url,
    headers: {
      ...(body ? { "content-type": "application/json" } : {}),
      ...(auth && token ? { authorization: `Bearer ${token}` } : {}),
    },
    payload: body === undefined ? undefined : JSON.stringify(body),
  });
  return { status: response.statusCode, json: response.body ? JSON.parse(response.body) : null };
}

beforeAll(async () => {
  const db = await openMemory();
  app = await createApp(db, { dataDir: path.join(os.tmpdir(), `wos-job-sig-${Date.now()}`) });
  await app.ready();
  const setup = await api(
    "POST",
    "/api/setup",
    { name: "Owner", email: "owner@techbench.nq", password: "BenchSecure!2026" },
    false,
  );
  token = setup.json.token;
  await api("PUT", "/api/terms/draft", { body: "Counter signature test terms." });
  await api("POST", "/api/terms/publish", { legalReviewConfirmed: true });
});

afterAll(async () => {
  await app.close();
});

describe("job counter signature", () => {
  it("persists PNG via saveSignature with terms_version_id", async () => {
    const job = await api("POST", "/api/jobs", {
      customer: { name: "Sign Test", phone: "0411222333" },
      deviceType: "phone",
      brand: "Apple",
      model: "iPhone",
      fault: "Test",
      intakeMode: "assessment",
    });
    expect(job.status).toBe(200);
    await api("POST", `/api/jobs/${job.json.id}/terms`, { method: "in_person" });
    const saved = await api("POST", `/api/jobs/${job.json.id}/signatures`, {
      document: "intake",
      signerName: "Sign Test",
      imageBase64: PNG,
    });
    expect(saved.status).toBe(200);
    expect(saved.json.signatureId).toBeTruthy();
    const bundle = await api("GET", `/api/jobs/${job.json.id}`);
    const sig = bundle.json.signatures.find((s: { document: string }) => s.document === "intake");
    expect(sig?.signer_name).toBe("Sign Test");
    expect(sig?.terms_version_id).toBeTruthy();
  });
});