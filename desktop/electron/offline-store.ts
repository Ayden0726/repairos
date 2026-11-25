import { mkdir, readFile, writeFile } from "node:fs/promises";
import path from "node:path";
import { app } from "electron";

export type OutboxItem = {
  id: string;
  method: string;
  path: string;
  body: string | null;
  idempotencyKey: string | null;
  createdAt: string;
};

export type CacheEntry = { at: string; body: string };

type Store = {
  cache: Record<string, CacheEntry>;
  outbox: OutboxItem[];
  lastSyncedAt: string | null;
};

function storePath() {
  return path.join(app.getPath("userData"), "offline-store.json");
}

async function readStore(): Promise<Store> {
  try {
    const parsed = JSON.parse(await readFile(storePath(), "utf8")) as Partial<Store>;
    return {
      cache: parsed.cache && typeof parsed.cache === "object" ? parsed.cache : {},
      outbox: Array.isArray(parsed.outbox) ? parsed.outbox : [],
      lastSyncedAt: typeof parsed.lastSyncedAt === "string" ? parsed.lastSyncedAt : null,
    };
  } catch {
    return { cache: {}, outbox: [], lastSyncedAt: null };
  }
}

async function writeStore(store: Store) {
  await mkdir(app.getPath("userData"), { recursive: true });
  await writeFile(storePath(), JSON.stringify(store));
}

export async function cacheGet(key: string) {
  const store = await readStore();
  return store.cache[key] ?? null;
}

export async function cacheSet(key: string, body: string) {
  const store = await readStore();
  store.cache[key] = { at: new Date().toISOString(), body };
  await writeStore(store);
}

export async function outboxList() {
  return (await readStore()).outbox;
}

export async function outboxAdd(item: OutboxItem) {
  const store = await readStore();
  store.outbox = [...store.outbox, item];
  await writeStore(store);
}

export async function outboxRemove(id: string) {
  const store = await readStore();
  store.outbox = store.outbox.filter((row) => row.id !== id);
  await writeStore(store);
}

export async function metaGet() {
  const store = await readStore();
  return { lastSyncedAt: store.lastSyncedAt };
}

export async function metaSet(lastSyncedAt: string | null) {
  const store = await readStore();
  store.lastSyncedAt = lastSyncedAt;
  await writeStore(store);
}
