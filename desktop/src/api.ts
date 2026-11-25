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
  constructor(status: number, message: string) {
    super(message);
    this.status = status;
  }
}

let token: string | null = null;
let base = defaultApiBase();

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

export async function api<T>(path: string, init: RequestInit & { idempotency?: boolean } = {}): Promise<T> {
  const headers = new Headers(init.headers);
  if (init.body && !headers.has("content-type")) headers.set("content-type", "application/json");
  if (token) headers.set("authorization", `Bearer ${token}`);
  if (init.idempotency) headers.set("idempotency-key", crypto.randomUUID());
  let response: Response;
  try {
    response = await fetch(`${base}${path}`, { ...init, headers });
  } catch {
    throw new ApiError(0, "The workshop server did not respond. This action was not saved.");
  }
  if (response.status === 204) return undefined as T;
  const text = await response.text();
  const json = text ? (JSON.parse(text) as { error?: string }) : {};
  if (!response.ok) throw new ApiError(response.status, json.error || "The server rejected that.");
  return json as T;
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
