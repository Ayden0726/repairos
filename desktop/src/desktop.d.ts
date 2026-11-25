export type PcSettings = { apiBase: string; a4Printer: string; labelPrinter: string };

export type WorkshopBridge = {
  storageKind: () => Promise<"windows" | "memory">;
  settingsGet: () => Promise<PcSettings>;
  settingsSet: (value: Partial<PcSettings>) => Promise<PcSettings>;
  sessionGet: () => Promise<{ token: string | null; protected: boolean }>;
  sessionSet: (token: string) => Promise<{ protected: boolean }>;
  sessionClear: () => Promise<{ ok: boolean }>;
  printers: () => Promise<{ name: string; isDefault: boolean }[]>;
  printPdf: (bytes: ArrayBuffer, deviceName: string) => Promise<{ ok: boolean }>;
};

declare global {
  interface Window {
    workshop?: WorkshopBridge;
  }
}
