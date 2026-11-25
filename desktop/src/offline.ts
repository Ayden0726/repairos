/** Paths that may be queued while the workshop server is unreachable. */
const QUEUEABLE = [
  /^\/api\/jobs\/[^/]+\/notes$/,
  /^\/api\/jobs\/[^/]+\/tray$/,
  /^\/api\/jobs\/[^/]+\/checks$/,
  /^\/api\/jobs\/[^/]+\/timer\/(start|pause|resume|stop)$/,
];

/** Mutations that must never be queued offline. */
const LIVE_ONLY = [
  /\/api\/auth\//,
  /\/api\/setup/,
  /\/payment/,
  /\/terminal/,
  /\/square/,
  /\/messages/,
  /\/backup/,
  /\/quote/,
  /\/pos/,
  /\/handover/,
  /\/fit/,
  /\/invoices?\//,
];

export type OutboxItem = {
  id: string;
  method: string;
  path: string;
  body: string | null;
  idempotencyKey: string | null;
  createdAt: string;
};

export type CacheEntry = { at: string; body: string };

export type SyncStatus = {
  pending: number;
  syncing: boolean;
  lastError: string | null;
  lastSyncedAt: string | null;
};

export function canQueueOffline(method: string, path: string) {
  const verb = method.toUpperCase();
  if (verb === "GET" || verb === "HEAD") return false;
  if (LIVE_ONLY.some((pattern) => pattern.test(path))) return false;
  return QUEUEABLE.some((pattern) => pattern.test(path));
}

export function cacheKey(method: string, path: string) {
  return `${method.toUpperCase()} ${path}`;
}

type BrowserStore = {
  cache: Record<string, CacheEntry>;
  outbox: OutboxItem[];
  lastSyncedAt: string | null;
};

const BROWSER_KEY = "workshop.offline";

function readBrowserStore(): BrowserStore {
  try {
    const raw = localStorage.getItem(BROWSER_KEY);
    if (!raw) return { cache: {}, outbox: [], lastSyncedAt: null };
    const parsed = JSON.parse(raw) as Partial<BrowserStore>;
    return {
      cache: parsed.cache && typeof parsed.cache === "object" ? parsed.cache : {},
      outbox: Array.isArray(parsed.outbox) ? parsed.outbox : [],
      lastSyncedAt: typeof parsed.lastSyncedAt === "string" ? parsed.lastSyncedAt : null,
    };
  } catch {
    return { cache: {}, outbox: [], lastSyncedAt: null };
  }
}

function writeBrowserStore(store: BrowserStore) {
  localStorage.setItem(BROWSER_KEY, JSON.stringify(store));
}

export async function offlineCacheGet(key: string): Promise<CacheEntry | null> {
  if (window.workshop?.offlineCacheGet) return window.workshop.offlineCacheGet(key);
  return readBrowserStore().cache[key] ?? null;
}

export async function offlineCacheSet(key: string, body: string) {
  if (window.workshop?.offlineCacheSet) {
    await window.workshop.offlineCacheSet(key, body);
    return;
  }
  const store = readBrowserStore();
  store.cache[key] = { at: new Date().toISOString(), body };
  writeBrowserStore(store);
}

export async function offlineOutboxList(): Promise<OutboxItem[]> {
  if (window.workshop?.offlineOutboxList) return window.workshop.offlineOutboxList();
  return readBrowserStore().outbox;
}

export async function offlineOutboxAdd(item: OutboxItem) {
  if (window.workshop?.offlineOutboxAdd) {
    await window.workshop.offlineOutboxAdd(item);
    return;
  }
  const store = readBrowserStore();
  store.outbox = [...store.outbox, item];
  writeBrowserStore(store);
}

export async function offlineOutboxRemove(id: string) {
  if (window.workshop?.offlineOutboxRemove) {
    await window.workshop.offlineOutboxRemove(id);
    return;
  }
  const store = readBrowserStore();
  store.outbox = store.outbox.filter((row) => row.id !== id);
  writeBrowserStore(store);
}

export async function offlineMetaGet(): Promise<{ lastSyncedAt: string | null }> {
  if (window.workshop?.offlineMetaGet) return window.workshop.offlineMetaGet();
  return { lastSyncedAt: readBrowserStore().lastSyncedAt };
}

export async function offlineMetaSet(lastSyncedAt: string | null) {
  if (window.workshop?.offlineMetaSet) {
    await window.workshop.offlineMetaSet(lastSyncedAt);
    return;
  }
  const store = readBrowserStore();
  store.lastSyncedAt = lastSyncedAt;
  writeBrowserStore(store);
}
