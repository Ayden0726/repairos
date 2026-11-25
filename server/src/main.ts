import { mkdir } from "node:fs/promises";
import path from "node:path";
import { createApp } from "./create-app.js";
import { openPgliteFile, openPostgres } from "./db.js";

const port = Number(process.env.PORT ?? 4781);
const host = process.env.HOST ?? "0.0.0.0";
const dataDir = path.resolve(process.env.DATA_DIR ?? "./data");
await mkdir(path.join(dataDir, "pglite"), { recursive: true });

const db = process.env.DATABASE_URL ? await openPostgres(process.env.DATABASE_URL) : await openPgliteFile(path.join(dataDir, "pglite"));
const app = await createApp(db, { dataDir });
await app.listen({ port, host });
console.log(`Workshop OS API listening on ${host}:${port}`);
