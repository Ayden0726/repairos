import {
  canQueueOffline,
  cacheKey,
  offlineCacheGet,
  offlineCacheSet,
  offlineMetaGet,
  offlineMetaSet,
  offlineOutboxAdd,
  offlineOutboxList,
  offlineOutboxRemove,
  type SyncStatus,
} from "@/offline";

export function defaultApiBase() {
  if (typeof window === "undefined") return "http://127.0.0.1:4781";
  if (window.workshop) return "http://127.0.0.1:4781";
  // Local Vite preview talks to the API on 4781. The published app and the
  // same-origin staff UI use the host that served this page.
  if (window.location.port === "4782") return "http://127.0.0.1:4781";
  return "";
}

export class ApiError extends Error {
  status: number;
  detail: Record<string, unknown>;
  constructor(status: number, message: string, detail: Record<string, unknown> = {}) {
    super(message);
    this.status = status;
    this.detail = detail;
  }
}

let token: string | null = null;
let base = defaultApiBase();
let syncing = false;
let lastSyncError: string | null = null;
const syncListeners = new Set<(status: SyncStatus) => void>();

export function apiBase() {
  return base;
}

export function setApiBase(next: string) {
  base = next.replace(/\/$/, "");
  if (!window.workshop) localStorage.setItem("workshop.apiBase", base);
}

export function currentToken() {
  return token;
}

export async function loadDesktopConfig() {
  if (window.workshop) {
    const settings = await window.workshop.settingsGet();
    base = settings.apiBase || defaultApiBase();
    const session = await window.workshop.sessionGet();
    token = session.token;
    return { protectedStorage: session.protected, browserPreview: false };
  }
  base = localStorage.getItem("workshop.apiBase") || defaultApiBase();
  token = sessionStorage.getItem("workshop.token");
  return { protectedStorage: false, browserPreview: true };
}

export async function storeToken(next: string | null) {
  token = next;
  if (window.workshop) {
    if (next) await window.workshop.sessionSet(next);
    else await window.workshop.sessionClear();
    return;
  }
  if (next) sessionStorage.setItem("workshop.token", next);
  else sessionStorage.removeItem("workshop.token");
}

function notifySync() {
  void getSyncStatus().then((status) => {
    for (const listener of syncListeners) listener(status);
  });
}

export function onSyncStatus(listener: (status: SyncStatus) => void) {
  syncListeners.add(listener);
  void getSyncStatus().then(listener);
  return () => {
    syncListeners.delete(listener);
  };
}

export async function getSyncStatus(): Promise<SyncStatus> {
  const outbox = await offlineOutboxList();
  const meta = await offlineMetaGet();
  return {
    pending: outbox.length,
    syncing,
    lastError: lastSyncError,
    lastSyncedAt: meta.lastSyncedAt,
  };
}

async function readCachedJson<T>(method: string, path: string): Promise<T | null> {
  const entry = await offlineCacheGet(cacheKey(method, path));
  if (!entry) return null;
  try {
    return JSON.parse(entry.body) as T;
  } catch {
    return null;
  }
}

export async function api<T>(path: string, init: RequestInit & { idempotency?: boolean } = {}): Promise<T> {
  const method = (init.method ?? "GET").toUpperCase();
  const headers = new Headers(init.headers);
  if (init.body && !headers.has("content-type")) headers.set("content-type", "application/json");
  if (token) headers.set("authorization", `Bearer ${token}`);
  let idempotencyKey: string | null = null;
  if (init.idempotency) {
    idempotencyKey = crypto.randomUUID();
    headers.set("idempotency-key", idempotencyKey);
  }

  let response: Response;
  try {
    response = await fetch(`${base}${path}`, { ...init, method, headers });
  } catch {
    if (method === "GET") {
      const cached = await readCachedJson<T>(method, path);
      if (cached !== null) return cached;
    }
    if (canQueueOffline(method, path)) {
      const item = {
        id: crypto.randomUUID(),
        method,
        path,
        body: typeof init.body === "string" ? init.body : init.body == null ? null : String(init.body),
        idempotencyKey,
        createdAt: new Date().toISOString(),
      };
      await offlineOutboxAdd(item);
      notifySync();
      return { queued: true, offline: true, id: item.id } as T;
    }
    throw new ApiError(0, "The workshop server did not respond. This action was not saved.");
  }

  if (response.status === 204) {
    if (method === "GET") await offlineCacheSet(cacheKey(method, path), "null");
    return undefined as T;
  }
  const text = await response.text();
  const json = text ? (JSON.parse(text) as { error?: string } & Record<string, unknown>) : {};
  if (!response.ok) {
    const { error, ...detail } = json;
    throw new ApiError(response.status, error || "The server rejected that.", detail);
  }
  if (method === "GET" && text) await offlineCacheSet(cacheKey(method, path), text);
  return json as T;
}

export async function flushOutbox(): Promise<{ sent: number; remaining: number }> {
  if (syncing) {
    const pending = (await offlineOutboxList()).length;
    return { sent: 0, remaining: pending };
  }
  syncing = true;
  lastSyncError = null;
  notifySync();
  let sent = 0;
  try {
    const items = await offlineOutboxList();
    for (const item of items) {
      const headers = new Headers({ "content-type": "application/json" });
      if (token) headers.set("authorization", `Bearer ${token}`);
      if (item.idempotencyKey) headers.set("idempotency-key", item.idempotencyKey);
      let response: Response;
      try {
        response = await fetch(`${base}${item.path}`, {
          method: item.method,
          headers,
          body: item.body ?? undefined,
        });
      } catch (caught) {
        lastSyncError = caught instanceof Error ? caught.message : "Sync stopped while the server was unreachable.";
        break;
      }
      if (!response.ok) {
        const text = await response.text();
        let message = "The server rejected a queued change.";
        try {
          message = (JSON.parse(text) as { error?: string }).error || message;
        } catch {
          /* keep default */
        }
        lastSyncError = message;
        break;
      }
      await offlineOutboxRemove(item.id);
      sent += 1;
    }
    if (!lastSyncError) {
      await offlineMetaSet(new Date().toISOString());
    }
  } finally {
    syncing = false;
    notifySync();
  }
  const remaining = (await offlineOutboxList()).length;
  return { sent, remaining };
}

export async function fetchPdf(path: string) {
  const headers = new Headers();
  if (token) headers.set("authorization", `Bearer ${token}`);
  const response = await fetch(`${base}${path}`, { headers });
  if (!response.ok) throw new ApiError(response.status, "The document could not be prepared.");
  return response.arrayBuffer();
}

export async function printDocument(path: string, kind: "a4" | "label") {
  const bytes = await fetchPdf(path);
  if (window.workshop) {
    const settings = await window.workshop.settingsGet();
    const printer = kind === "label" ? settings.labelPrinter : settings.a4Printer;
    await window.workshop.printPdf(bytes, printer);
    return;
  }
  const blob = new Blob([bytes], { type: "application/pdf" });
  const url = URL.createObjectURL(blob);
  window.open(url, "_blank", "noopener");
}

export async function ping() {
  try {
    const response = await fetch(`${base}/health`);
    return response.ok;
  } catch {
    return false;
  }
}
