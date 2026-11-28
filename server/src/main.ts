import { mkdir } from "node:fs/promises";
import path from "node:path";
import { createApp } from "./create-app.js";
import { openPgliteFile, openPostgres } from "./db.js";
import { discoveryPayload } from "./pairing.js";
import { versionLabel } from "./version.js";

const port = Number(process.env.PORT ?? 4781);
const host = process.env.HOST ?? "0.0.0.0";
const dataDir = path.resolve(process.env.DATA_DIR ?? "./data");
await mkdir(path.join(dataDir, "pglite"), { recursive: true });

const db = process.env.DATABASE_URL ? await openPostgres(process.env.DATABASE_URL) : await openPgliteFile(path.join(dataDir, "pglite"));
const app = await createApp(db, { dataDir });
await app.listen({ port, host });

const discovery = await discoveryPayload(db, `http://127.0.0.1:${port}`);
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
