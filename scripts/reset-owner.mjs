#!/usr/bin/env node
/**
 * Emergency owner reset for a local PGlite data folder.
 * Usage (from repo root, with the API stopped):
 *   node scripts/reset-owner.mjs
 *   node scripts/reset-owner.mjs ./data/pglite
 *
 * Sets the owner password to WorkshopOS-Reset-2026 and prints the email.
 * Does not delete jobs or stock.
 */
import { randomBytes, scrypt } from "node:crypto";
import { promisify } from "node:util";
import path from "node:path";

const scryptAsync = promisify(scrypt);
const dataDir = path.resolve(process.argv[2] ?? "./data/pglite");
const newPassword = "WorkshopOS-Reset-2026";

async function hashPassword(password) {
  const salt = randomBytes(16).toString("hex");
  const key = /** @type {Buffer} */ (await scryptAsync(password, salt, 32));
  return `scrypt$${salt}$${key.toString("hex")}`;
}

const { PGlite } = await import("@electric-sql/pglite");
const db = new PGlite(dataDir);
await db.waitReady;
const owners = await db.query(`SELECT id, email, name FROM users WHERE role = 'owner' AND active = 1 LIMIT 1`);
if (!owners.rows.length) {
  console.error("No active owner found in", dataDir);
  console.error("Start the server once, then open the Windows app to run the setup wizard.");
  process.exit(1);
}
const owner = owners.rows[0];
const passwordHash = await hashPassword(newPassword);
await db.query(`UPDATE users SET password_hash = $1 WHERE id = $2`, [passwordHash, owner.id]);
await db.query(`UPDATE sessions SET revoked_at = $1 WHERE user_id = $2 AND revoked_at IS NULL`, [
  new Date().toISOString(),
  owner.id,
]);
console.log("Owner password reset.");
console.log(`  Email:    ${owner.email}`);
console.log(`  Password: ${newPassword}`);
console.log(`  Data:     ${dataDir}`);
console.log("Sign in with email mode in the Windows app, then set a PIN in Settings.");
await db.close();
