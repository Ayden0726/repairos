import { app, BrowserWindow, Menu, ipcMain, safeStorage } from "electron";
import { mkdir, readFile, rm, writeFile } from "node:fs/promises";
import path from "node:path";
import { fileURLToPath, pathToFileURL } from "node:url";

const here = path.dirname(fileURLToPath(import.meta.url));
function windowIcon() {
  if (process.platform !== "win32") return undefined;
  if (app.isPackaged) return path.join(process.resourcesPath, "icon.ico");
  return path.join(here, "../build/icon.ico");
}

type PcSettings = { apiBase: string; a4Printer: string; labelPrinter: string };

const defaultSettings: PcSettings = { apiBase: "http://127.0.0.1:4781", a4Printer: "", labelPrinter: "" };

if (process.platform === "win32") {
  app.setAppUserModelId("au.com.techbenchnq.workshopos");
}

function settingsPath() {
  return path.join(app.getPath("userData"), "pc-settings.json");
}

function tokenPath() {
  return path.join(app.getPath("userData"), "session.bin");
}

async function readSettings(): Promise<PcSettings> {
  try {
    const parsed = JSON.parse(await readFile(settingsPath(), "utf8")) as Partial<PcSettings>;
    return {
      apiBase: typeof parsed.apiBase === "string" && parsed.apiBase.startsWith("http") ? parsed.apiBase : defaultSettings.apiBase,
      a4Printer: typeof parsed.a4Printer === "string" ? parsed.a4Printer : "",
      labelPrinter: typeof parsed.labelPrinter === "string" ? parsed.labelPrinter : "",
    };
  } catch {
    return defaultSettings;
  }
}

function createWindow() {
  const win = new BrowserWindow({
    width: 1440,
    height: 960,
    minWidth: 960,
    minHeight: 640,
    title: "Workshop OS",
    backgroundColor: "#F4F6F8",
    show: false,
    icon: windowIcon(),
    autoHideMenuBar: true,
    webPreferences: {
      preload: path.join(here, "preload.cjs"),
      contextIsolation: true,
      sandbox: true,
      nodeIntegration: false,
      webSecurity: true,
    },
  });
  win.once("ready-to-show", () => win.show());
  const devUrl = process.env.VITE_DEV_SERVER_URL;
  if (devUrl) void win.loadURL(devUrl);
  else void win.loadFile(path.join(here, "../dist/index.html"));
  return win;
}

async function printPdf(bytes: ArrayBuffer, deviceName: string) {
  if (!(bytes instanceof ArrayBuffer) || bytes.byteLength < 5 || bytes.byteLength > 20_000_000) {
    throw new Error("That file cannot be printed.");
  }
  const dir = path.join(app.getPath("temp"), "workshop-os");
  await mkdir(dir, { recursive: true });
  const file = path.join(dir, `print-${Date.now()}.pdf`);
  await writeFile(file, Buffer.from(bytes));
  const win = new BrowserWindow({
    show: false,
    webPreferences: { sandbox: true, contextIsolation: true, nodeIntegration: false },
  });
  try {
    await win.loadURL(pathToFileURL(file).href);
    await new Promise<void>((resolve, reject) => {
      const timer = setTimeout(() => reject(new Error("The printer did not respond.")), 60_000);
      win.webContents.print(
        { silent: Boolean(deviceName), deviceName: deviceName || undefined, printBackground: true },
        (success, failureReason) => {
          clearTimeout(timer);
          if (success) resolve();
          else reject(new Error(failureReason || "Print was cancelled."));
        },
      );
    });
  } finally {
    if (!win.isDestroyed()) win.close();
    await rm(file, { force: true });
  }
  return { ok: true };
}

app.whenReady().then(() => {
  if (process.platform === "win32") {
    Menu.setApplicationMenu(null);
  }
  ipcMain.handle("storage:kind", () => (safeStorage.isEncryptionAvailable() ? "windows" : "memory"));
  ipcMain.handle("settings:get", () => readSettings());
  ipcMain.handle("settings:set", async (_event, value: PcSettings) => {
    const next = await readSettings();
    if (typeof value.apiBase === "string" && value.apiBase.startsWith("http")) next.apiBase = value.apiBase.replace(/\/$/, "");
    if (typeof value.a4Printer === "string") next.a4Printer = value.a4Printer;
    if (typeof value.labelPrinter === "string") next.labelPrinter = value.labelPrinter;
    await mkdir(app.getPath("userData"), { recursive: true });
    await writeFile(settingsPath(), JSON.stringify(next));
    return next;
  });
  ipcMain.handle("session:get", async () => {
    if (!safeStorage.isEncryptionAvailable()) return { token: null, protected: false };
    try {
      const encrypted = await readFile(tokenPath());
      return { token: safeStorage.decryptString(encrypted), protected: true };
    } catch {
      return { token: null, protected: true };
    }
  });
  ipcMain.handle("session:set", async (_event, token: string) => {
    if (typeof token !== "string" || token.length < 20 || token.length > 500) throw new Error("Session was not stored.");
    if (!safeStorage.isEncryptionAvailable()) return { protected: false };
    await mkdir(app.getPath("userData"), { recursive: true });
    await writeFile(tokenPath(), safeStorage.encryptString(token));
    return { protected: true };
  });
  ipcMain.handle("session:clear", async () => {
    await rm(tokenPath(), { force: true });
    return { ok: true };
  });
  ipcMain.handle("printers:list", async (event) => {
    const printers = await event.sender.getPrintersAsync();
    return printers.map((printer) => ({ name: printer.name, isDefault: printer.isDefault }));
  });
  ipcMain.handle("print:pdf", async (_event, payload: { bytes?: ArrayBuffer; deviceName?: string }) => {
    return printPdf(payload?.bytes ?? new ArrayBuffer(0), typeof payload?.deviceName === "string" ? payload.deviceName : "");
  });
  createWindow();
  app.on("activate", () => {
    if (BrowserWindow.getAllWindows().length === 0) createWindow();
  });
});

app.on("window-all-closed", () => {
  if (process.platform !== "darwin") app.quit();
});
