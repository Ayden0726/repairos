import { mkdir } from "node:fs/promises";
import path from "node:path";
import { createApp } from "./create-app.js";
import { openPgliteFile, openPostgres } from "./db.js";
import { discoveryPayload } from "./pairing.js";
import { startUdpDiscovery, stopUdpDiscovery } from "./udp-discovery.js";
import { versionLabel } from "./version.js";

const port = Number(process.env.PORT ?? 4781);
const host = process.env.HOST ?? "0.0.0.0";
const dataDir = path.resolve(process.env.DATA_DIR ?? "./data");
await mkdir(path.join(dataDir, "pglite"), { recursive: true });

const db = process.env.DATABASE_URL ? await openPostgres(process.env.DATABASE_URL) : await openPgliteFile(path.join(dataDir, "pglite"));
const app = await createApp(db, { dataDir });
await app.listen({ port, host });

const discovery = await discoveryPayload(db, `http://127.0.0.1:${port}`);
const discoveryPort = await startUdpDiscovery({
  apiPort: port,
  shopName: discovery.shopName,
  setupNeeded: discovery.setupNeeded,
  pairingCode: discovery.pairingCode,
});

console.log("");
console.log("============================================================");
console.log(`  Workshop OS API  ${versionLabel()}`);
console.log("============================================================");
console.log(`  Listening:     http://127.0.0.1:${port}`);
console.log(`  Health:        http://127.0.0.1:${port}/health`);
console.log(`  Pairing page:  http://127.0.0.1:${port}/connect`);
console.log(`  Pairing code:  ${discovery.pairingCode}`);
console.log(`  Shop name:     ${discovery.shopName}`);
console.log(`  Setup needed:  ${discovery.setupNeeded ? "yes (create owner in the Windows app)" : "no (sign in)"}`);
console.log(`  UDP discover:  port ${discoveryPort} (WOS-DISCOVER)`);
if (discovery.suggestedUrls.length > 1) {
  console.log("  LAN URLs:");
  for (const url of discovery.suggestedUrls.slice(0, 6)) {
    console.log(`    ${url}`);
  }
}
console.log("============================================================");
console.log("  Leave this window open. Windows clients: Use this PC,");
console.log(`  or enter pairing code ${discovery.pairingCode}`);
console.log("");

let shuttingDown = false;
async function shutdown(signal: string) {
  if (shuttingDown) return;
  shuttingDown = true;
  console.log(`\nShutting down (${signal})…`);
  try {
    await stopUdpDiscovery();
  } catch (err) {
    console.warn("UDP discovery stop failed:", err);
  }
  try {
    await app.close();
  } catch (err) {
    console.warn("HTTP server close failed:", err);
  }
  process.exit(0);
}

process.on("SIGINT", () => void shutdown("SIGINT"));
process.on("SIGTERM", () => void shutdown("SIGTERM"));
