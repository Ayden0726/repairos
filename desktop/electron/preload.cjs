const { contextBridge, ipcRenderer } = require("electron");

contextBridge.exposeInMainWorld("workshop", {
  storageKind: () => ipcRenderer.invoke("storage:kind"),
  settingsGet: () => ipcRenderer.invoke("settings:get"),
  settingsSet: (value) => ipcRenderer.invoke("settings:set", value),
  sessionGet: () => ipcRenderer.invoke("session:get"),
  sessionSet: (token) => ipcRenderer.invoke("session:set", token),
  sessionClear: () => ipcRenderer.invoke("session:clear"),
  printers: () => ipcRenderer.invoke("printers:list"),
  printPdf: (bytes, deviceName) => ipcRenderer.invoke("print:pdf", { bytes, deviceName }),
});
