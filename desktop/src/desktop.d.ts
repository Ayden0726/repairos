export type PcSettings = { apiBase: string; a4Printer: string; labelPrinter: string };

export type OfflineOutboxItem = {
  id: string;
  method: string;
  path: string;
  body: string | null;
  idempotencyKey: string | null;
  createdAt: string;
};

export type OfflineCacheEntry = { at: string; body: string };

export type WorkshopBridge = {
  storageKind: () => Promise<"windows" | "memory">;
  settingsGet: () => Promise<PcSettings>;
  settingsSet: (value: Partial<PcSettings>) => Promise<PcSettings>;
  sessionGet: () => Promise<{ token: string | null; protected: boolean }>;
  sessionSet: (token: string) => Promise<{ protected: boolean }>;
  sessionClear: () => Promise<{ ok: boolean }>;
  printers: () => Promise<{ name: string; isDefault: boolean }[]>;
  printPdf: (bytes: ArrayBuffer, deviceName: string) => Promise<{ ok: boolean }>;
  offlineCacheGet: (key: string) => Promise<OfflineCacheEntry | null>;
  offlineCacheSet: (key: string, body: string) => Promise<void>;
  offlineOutboxList: () => Promise<OfflineOutboxItem[]>;
  offlineOutboxAdd: (item: OfflineOutboxItem) => Promise<void>;
  offlineOutboxRemove: (id: string) => Promise<void>;
  offlineMetaGet: () => Promise<{ lastSyncedAt: string | null }>;
  offlineMetaSet: (lastSyncedAt: string | null) => Promise<void>;
};

declare global {
  interface Window {
    workshop?: WorkshopBridge;
  }
}
