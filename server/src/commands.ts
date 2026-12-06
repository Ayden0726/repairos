import {
  DATA_LOSS_NOTICE,
  DIAGNOSTIC_POLICY_TEXT,
  DRAFT_REPAIR_TERMS,
  JOB_PRIORITY_LABEL,
  JOB_STATUS_LABEL,
  JOB_STATUS_TRANSITIONS,
  REFURBISHED_GOODS_NOTICE,
  TICKET_STAGE_LABEL,
  allocateReceipt,
  allowedManualStatuses,
  benchSeconds,
  can,
  disposalAllowed,
  orderQuoteLines,
  quoteTotals,
  reviewTaskDue,
  sixMonthReviewDate,
  suggestedNextAction,
  ticketStage,
  voluntarySurrenderAllowed,
  type JobPriority,
  type JobStatus,
  type QuoteLine,
} from "@workshop/domain";
import type { Db, Row } from "./db.js";
import { linesFor, pricePart, toLine, type PartRow } from "./readmodel.js";
import { permits, DEFAULT_DIAGNOSTIC,
  DEFAULT_NOTICES,
  DEFAULT_PRICING,
  DEFAULT_RETENTION,
  DEFAULT_SHOP,
  DEFAULT_SQUARE,
  HttpError,
  Actor,
  assertCan,
  audit,
  hashPassword,
  hashPin,
  id,
  many,
  nextJobNumber,
  nowIso,
  num,
  one,
  putSetting,
  randomToken,
  setting,
  sha256,
  str,
  verifyPassword,
  verifyPin,
  brisbaneToday, } from "./util.js";

const BRIEFS = {
  intake: "I have been given the repair terms and the repair notice. This does not approve a repair.",
  quote: "I approve the quoted work and price. I was shown the full quote before signing.",
  pickup: "I am collecting the device. I was shown the pickup details before signing.",
} as const;

export type DocKind = keyof typeof BRIEFS;

async function lockJob(db: Db, jobId: string) {
  const job = await one(db, `SELECT * FROM jobs WHERE id = $1 OR number = $1 FOR UPDATE`, [jobId]);
  if (!job) throw new HttpError(404, "Job not found.");
  return job;
}

async function lockPart(db: Db, partId: string) {
  const part = await one<PartRow>(db, `SELECT * FROM parts WHERE id = $1 FOR UPDATE`, [partId]);
  if (!part) throw new HttpError(404, "Part not found.");
  return part;
}

async function movement(
  db: Db,
  partId: string,
  onHandDelta: number,
  reservedDelta: number,
  kind: string,
  actorId: string | null,
  jobId: string | null,
  note: string,
) {
  const part = await lockPart(db, partId);
  const onHand = num(part.on_hand) + onHandDelta;
  const reserved = num(part.reserved) + reservedDelta;
  if (onHand < 0 || reserved < 0 || reserved > onHand) {
    throw new HttpError(409, "That stock change is not possible.");
  }
  await db.query(`UPDATE parts SET on_hand = $2, reserved = $3 WHERE id = $1`, [partId, onHand, reserved]);
  await db.query(
    `INSERT INTO stock_movements(id, part_id, at, actor_id, kind, qty, on_hand_after, reserved_after, job_id, note)
     VALUES ($1,$2,$3,$4,$5,$6,$7,$8,$9,$10)`,
    [id(), partId, nowIso(), actorId, kind, onHandDelta || reservedDelta, onHand, reserved, jobId, note],
  );
  return { onHand, reserved };
}

export async function withKey<T>(db: Db, key: string | undefined, fn: (tx: Db) => Promise<T>): Promise<T> {
  if (!key?.trim()) throw new HttpError(400, "Send an Idempotency-Key so a retry cannot run twice.");
  try {
    return await db.tx(async (tx) => {
      const existing = await one<{ response: string }>(tx, `SELECT response FROM idempotency WHERE key = $1`, [key]);
      if (existing) return JSON.parse(existing.response) as T;
      const result = await fn(tx);
      await tx.query(`INSERT INTO idempotency(key, response, created_at) VALUES ($1,$2,$3)`, [key, JSON.stringify(result), nowIso()]);
      return result;
    });
  } catch (error) {
    const message = error instanceof Error ? error.message : String(error);
    if (/duplicate key|unique/i.test(message)) {
      const existing = await one<{ response: string }>(db, `SELECT response FROM idempotency WHERE key = $1`, [key]);
      if (existing) return JSON.parse(existing.response) as T;
    }
    throw error;
  }
}

export async function seedCatalogue(db: Db) {
  await putSetting(db, "shop", DEFAULT_SHOP);
  await putSetting(db, "pricing", DEFAULT_PRICING);
  await putSetting(db, "diagnostic", DEFAULT_DIAGNOSTIC);
  await putSetting(db, "notices", DEFAULT_NOTICES);
  await putSetting(db, "retention", DEFAULT_RETENTION);
  await putSetting(db, "square", DEFAULT_SQUARE);
  await db.query(`INSERT INTO categories(id, name, markup_bps) VALUES ('cat-screens','Screens', NULL) ON CONFLICT (id) DO NOTHING`);
  // No sample parts — shops start with an empty inventory and add their own stock.
  const checks = JSON.stringify([
    { phase: "pre", label: "Incoming damage photographed" },
    { phase: "post", label: "Touch" },
    { phase: "post", label: "Brightness" },
    { phase: "post", label: "Proximity" },
    { phase: "post", label: "Face ID" },
  ]);
  await db.query(
    `INSERT INTO presets(id, device_model, repair_type, part_grade, labour_mode, labour_cents, estimated_minutes, checks_json)
     VALUES ('preset-ip13-soft-oled','iPhone 13','Screen replacement','Soft OLED','flat',5000,45,$1)
     ON CONFLICT (id) DO NOTHING`,
    [checks],
  );
  const existing = await one(db, `SELECT id FROM terms_versions WHERE status = 'draft'`);
  if (!existing) {
    await db.query(
      `INSERT INTO terms_versions(id, version, status, body, created_at) VALUES ($1, NULL, 'draft', $2, $3)`,
      [id(), DRAFT_REPAIR_TERMS, nowIso()],
    );
  }
}

/** Sample parts for automated acceptance tests only — not used on real shop setup. */
export async function seedSamplePartsForTests(db: Db) {
  await db.query(`INSERT INTO categories(id, name, markup_bps) VALUES ('cat-screens','Screens', NULL) ON CONFLICT (id) DO NOTHING`);
  await db.query(
    `INSERT INTO parts(id, sku, barcode, name, models, grade, supplier, category_id, cost_cents, bin, reorder_point, on_hand, gst_treatment)
     VALUES ('part-ip13-oled','IP13-SOFT-OLED','9310000000013','iPhone 13 soft OLED screen','iPhone 13','Soft OLED','Screen supplier','cat-screens',8000,'A-01',1,5,'inclusive')
     ON CONFLICT (id) DO NOTHING`,
  );
  await db.query(
    `INSERT INTO parts(id, sku, barcode, name, models, grade, supplier, category_id, cost_cents, bin, reorder_point, on_hand, gst_treatment)
     VALUES ('part-seal','SEAL','9310000000020','Display seal','iPhone 13','','Consumables',NULL,0,'A-02',5,20,'inclusive')
     ON CONFLICT (id) DO NOTHING`,
  );
  await db.query(
    `INSERT INTO parts(id, sku, barcode, name, models, grade, supplier, category_id, cost_cents, bin, reorder_point, on_hand, gst_treatment)
     VALUES ('part-adhesive','ADH','9310000000037','Screen adhesive','iPhone 13','','Consumables',NULL,0,'A-02',5,20,'inclusive')
     ON CONFLICT (id) DO NOTHING`,
  );
}

export async function resetLocalSetup(db: Db) {
  // Prefer eraseServer (pairing.ts) from routes; this keeps the old path working.
  const { eraseServer } = await import("./pairing.js");
  return eraseServer(db, { confirm: "ERASE" });
}

export async function setupOwner(
  db: Db,
  input: { name: string; email: string; password: string; pin?: string; shopName?: string; shopPhone?: string },
) {
  return db.tx(async (tx) => {
    const count = await one<{ n: number }>(tx, `SELECT COUNT(*)::int AS n FROM users`);
    if (num(count?.n) > 0) throw new HttpError(409, "An owner already exists. Sign in instead.");
    const user = {
      id: id(),
      name: input.name.trim(),
      email: input.email.trim().toLowerCase(),
      role: "owner" as const,
    };
    if (!user.name || !user.email.includes("@")) throw new HttpError(400, "Enter the owner's name and email.");
    const passwordHash = await hashPassword(input.password);
    const pinHash = input.pin ? await hashPin(input.pin) : null;
    await tx.query(
      `INSERT INTO users(id, name, email, password_hash, pin_hash, role, active, created_at) VALUES ($1,$2,$3,$4,$5,'owner',1,$6)`,
      [user.id, user.name, user.email, passwordHash, pinHash, nowIso()],
    );
    const shopName = (input.shopName ?? "").trim() || DEFAULT_SHOP.name;
    const shopPhone = (input.shopPhone ?? "").trim();
    await putSetting(tx, "shop", { ...DEFAULT_SHOP, name: shopName, phone: shopPhone, email: user.email });
    await seedCatalogue(tx);
    await audit(tx, user.id, "setup", "user", user.id, { shopName });
    const row = await one(tx, `SELECT * FROM users WHERE id = $1`, [user.id]);
    if (!row) throw new HttpError(500, "Owner account was created but could not be loaded.");
    // Issue a session immediately so the WinUI client can open the shop without a second login call.
    return issueSession(tx, row);
  });
}

export async function issueSession(db: Db, user: Row) {
  const token = randomToken();
  const created = nowIso();
  await db.query(`INSERT INTO sessions(id, user_id, token_hash, created_at, expires_at) VALUES ($1,$2,$3,$4,$5)`, [
    id(),
    str(user.id),
    sha256(token),
    created,
    new Date(Date.now() + 1000 * 60 * 60 * 14).toISOString(),
  ]);
  const mustChangePassword = num(user.must_change_password) === 1;
  const payload = {
    token,
    user: {
      id: str(user.id),
      name: str(user.name),
      email: str(user.email),
      role: str(user.role),
      hasPin: Boolean(user.pin_hash),
      mustChangePassword,
      username: user.username == null ? null : str(user.username),
    },
    ...(mustChangePassword ? { requiresSetup: true as const } : {}),
  };
  return payload;
}

/** Password login — accepts email or username. Alias: loginWithPassword. */
export async function login(db: Db, emailOrUsername: string, password: string) {
  const { findUserByLogin, touchLastLogin, verifyLoginPassword } = await import("./employees-v3.js");
  const user = await findUserByLogin(db, emailOrUsername);
  if (!user || num(user.active) !== 1) throw new HttpError(401, "Those details do not match an active account.");
  const status = str(user.account_status || "active");
  if (status === "disabled" || status === "locked") {
    throw new HttpError(401, "Those details do not match an active account.");
  }
  const ok = await verifyLoginPassword(user, password);
  if (!ok) throw new HttpError(401, "Those details do not match an active account.");
  await touchLastLogin(db, str(user.id));
  const { loginSessionOrMfaChallenge } = await import("./mfa-optional.js");
  return loginSessionOrMfaChallenge(db, user);
}

export const loginWithPassword = login;

export async function listStaffForLogin(db: Db) {
  const rows = await many(
    db,
    `SELECT id, name, role, pin_hash FROM users WHERE active = 1 ORDER BY
      CASE role WHEN 'owner' THEN 0 WHEN 'admin' THEN 1 WHEN 'counter' THEN 2 ELSE 3 END, name`,
  );
  return rows.map((row) => ({
    id: str(row.id),
    name: str(row.name),
    role: str(row.role),
    hasPin: Boolean(row.pin_hash),
  }));
}

export async function loginWithPin(db: Db, userId: string, pin: string) {
  const { assertNotMustChangePassword, touchLastLogin } = await import("./employees-v3.js");
  const user = await one(db, `SELECT * FROM users WHERE id = $1`, [userId]);
  if (!user || num(user.active) !== 1) throw new HttpError(401, "That PIN does not match.");
  const status = str(user.account_status || "active");
  if (status === "disabled" || status === "locked") throw new HttpError(401, "That PIN does not match.");
  assertNotMustChangePassword(user);
  if (num(user.pin_enabled ?? 1) !== 1) {
    throw new HttpError(403, "PIN login is disabled for this account. Sign in with username and password.");
  }
  if (!user.pin_hash) throw new HttpError(400, "That person has not set a PIN yet. Sign in with email instead.");
  const ok = await verifyPin(pin, str(user.pin_hash));
  if (!ok) throw new HttpError(401, "That PIN does not match.");
  await touchLastLogin(db, str(user.id));
  const { loginSessionOrMfaChallenge } = await import("./mfa-optional.js");
  return loginSessionOrMfaChallenge(db, user);
}

export async function setOwnPin(db: Db, actor: Actor, pin: string | null, currentPassword?: string) {
  const { assertNotMustChangePassword } = await import("./employees-v3.js");
  const gated = await one(db, `SELECT must_change_password, password_hash FROM users WHERE id = $1`, [actor.id]);
  if (!gated) throw new HttpError(401, "Sign in again.");
  assertNotMustChangePassword(gated);
  if (currentPassword != null && str(currentPassword).trim() !== "") {
    const ok = await verifyPassword(str(currentPassword), str(gated.password_hash));
    if (!ok) throw new HttpError(401, "Current password is incorrect.");
  }
  if (pin === null || pin === "") {
    await db.query(`UPDATE users SET pin_hash = NULL WHERE id = $1`, [actor.id]);
    await audit(db, actor.id, "pin.clear", "user", actor.id, {});
    return { hasPin: false };
  }
  const pinHash = await hashPin(pin);
  await db.query(`UPDATE users SET pin_hash = $2 WHERE id = $1`, [actor.id, pinHash]);
  await audit(db, actor.id, "pin.set", "user", actor.id, {});
  return { hasPin: true };
}

export async function changeOwnPassword(db: Db, actor: Actor, currentPassword: string, newPassword: string) {
  const user = await one(db, `SELECT * FROM users WHERE id = $1`, [actor.id]);
  if (!user || num(user.active) !== 1) throw new HttpError(401, "Sign in again.");
  if (num(user.must_change_password) === 1) {
    throw new HttpError(403, "Complete account setup before changing your password from My Profile.");
  }
  const ok = await verifyPassword(currentPassword, str(user.password_hash));
  if (!ok) throw new HttpError(401, "Current password is incorrect.");
  if (str(newPassword).length < 10) throw new HttpError(400, "Use at least 10 characters.");
  if (currentPassword === newPassword) throw new HttpError(400, "Choose a different password.");
  const passwordHash = await hashPassword(newPassword);
  await db.query(
    `UPDATE users SET password_hash = $2, password_changed_at = $3, temp_password_hash = NULL, temp_password_expires_at = NULL WHERE id = $1`,
    [actor.id, passwordHash, nowIso()],
  );
  await audit(db, actor.id, "employee.change_password", "user", actor.id, {});
  return { ok: true };
}

export async function logout(db: Db, token: string) {
  await db.query(`UPDATE sessions SET revoked_at = $2 WHERE token_hash = $1`, [sha256(token), nowIso()]);
}

export async function actorFromToken(db: Db, token: string | undefined): Promise<Actor | null> {
  if (!token) return null;
  const row = await one(
    db,
    `SELECT u.* FROM sessions s JOIN users u ON u.id = s.user_id
     WHERE s.token_hash = $1 AND s.revoked_at IS NULL AND s.expires_at > $2 AND u.active = 1`,
    [sha256(token), nowIso()],
  );
  if (!row) return null;
  const { actorFromUserRow } = await import("./employees-v3.js");
  return actorFromUserRow(row);
}

export async function createUser(
  db: Db,
  actor: Actor,
  input: { name: string; email: string; password: string; role: Actor["role"]; pin?: string },
) {
  assertCan(actor, "users.manage");
  if (input.role === "owner") throw new HttpError(400, "There is one owner account.");
  const userId = id();
  const passwordHash = await hashPassword(input.password);
  const pinHash = input.pin ? await hashPin(input.pin) : null;
  await db.query(
    `INSERT INTO users(id, name, email, password_hash, pin_hash, role, active, created_at) VALUES ($1,$2,$3,$4,$5,$6,1,$7)`,
    [userId, input.name.trim(), input.email.trim().toLowerCase(), passwordHash, pinHash, input.role, nowIso()],
  );
  await audit(db, actor.id, "user.create", "user", userId, { role: input.role, hasPin: Boolean(pinHash) });
  return { id: userId };
}

export async function setUserActive(db: Db, actor: Actor, userId: string, active: boolean) {
  assertCan(actor, "users.manage");
  if (userId === actor.id && !active) throw new HttpError(400, "You cannot deactivate your own account.");
  await db.query(`UPDATE users SET active = $2 WHERE id = $1 AND role <> 'owner'`, [userId, active ? 1 : 0]);
  await audit(db, actor.id, active ? "user.activate" : "user.deactivate", "user", userId, {});
}

export async function setUserRole(db: Db, actor: Actor, userId: string, role: Actor["role"]) {
  assertCan(actor, "users.manage");
  if (role === "owner") throw new HttpError(400, "There is one owner account.");
  const target = await one(db, `SELECT id, role FROM users WHERE id = $1`, [userId]);
  if (!target) throw new HttpError(404, "Person not found.");
  if (str(target.role) === "owner") throw new HttpError(409, "The owner role cannot be changed here.");
  if (userId === actor.id && actor.role !== "owner") {
    throw new HttpError(409, "Ask another owner or admin to change your role.");
  }
  await db.query(`UPDATE users SET role = $2 WHERE id = $1`, [userId, role]);
  await audit(db, actor.id, "user.role", "user", userId, { role });
  return { id: userId, role };
}

export async function resetPassword(db: Db, actor: Actor, userId: string, password: string) {
  assertCan(actor, "users.manage");
  const passwordHash = await hashPassword(password);
  await db.query(`UPDATE users SET password_hash = $2 WHERE id = $1`, [userId, passwordHash]);
  await db.query(`UPDATE sessions SET revoked_at = $2 WHERE user_id = $1 AND revoked_at IS NULL`, [userId, nowIso()]);
  await audit(db, actor.id, "user.reset", "user", userId, {});
}

export async function createCustomer(db: Db, input: { name: string; phone?: string; email?: string; notes?: string }) {
  const name = input.name.trim();
  if (!name) throw new HttpError(400, "Enter the customer name.");
  const customerId = id();
  await db.query(`INSERT INTO customers(id, name, phone, email, notes, created_at) VALUES ($1,$2,$3,$4,$5,$6)`, [
    customerId,
    name,
    (input.phone ?? "").trim(),
    (input.email ?? "").trim(),
    input.notes ?? "",
    nowIso(),
  ]);
  return customerId;
}

export async function searchCustomers(db: Db, q: string, limit = 50, offset = 0) {
  const like = `%${q.trim()}%`;
  return many(
    db,
    `SELECT * FROM customers WHERE name ILIKE $1 OR phone ILIKE $1 OR email ILIKE $1
     OR id IN (SELECT customer_id FROM jobs WHERE number ILIKE $1) ORDER BY name LIMIT $2 OFFSET $3`,
    [like, limit, offset],
  );
}

// Transition map lives in @workshop/domain so client + API stay aligned.
const TRANSITIONS = JOB_STATUS_TRANSITIONS;

export function buildJobWorkflow(job: { status: string; next_action?: string; priority?: string; terms_delivered_at?: string | null }) {
  const status = str(job.status) as JobStatus;
  const stage = ticketStage(status);
  const allowed = allowedManualStatuses(status);
  const nextActions: { id: string; label: string; kind: "status" | "guide" }[] = allowed
    .filter((s) => s !== "cancelled")
    .map((s) => ({ id: s, label: `Move to ${JOB_STATUS_LABEL[s]}`, kind: "status" as const }));
  if (status === "checked_in" && !job.terms_delivered_at) {
    nextActions.unshift({ id: "deliver_terms", label: "Give terms in person", kind: "guide" });
  }
  if (status === "testing") {
    nextActions.push({ id: "mark_ready", label: "Mark ready for pickup", kind: "guide" });
  }
  if (status === "ready_for_pickup") {
    nextActions.push({ id: "handover", label: "Handover to customer", kind: "guide" });
  }
  const priority = (str(job.priority || "normal") || "normal") as JobPriority;
  return {
    status,
    statusLabel: JOB_STATUS_LABEL[status] ?? status,
    stage,
    stageLabel: TICKET_STAGE_LABEL[stage],
    nextAction: str(job.next_action) || suggestedNextAction(status),
    allowedStatuses: allowed.map((s) => ({ status: s, label: JOB_STATUS_LABEL[s] })),
    nextActions,
    priority,
    priorityLabel: JOB_PRIORITY_LABEL[priority] ?? "Normal",
  };
}

type CreateJobInput = {
  customerId?: string;
  customer?: { name: string; phone?: string; email?: string };
  deviceType: string;
  brand: string;
  model: string;
  imei?: string;
  serialNumber?: string;
  fault: string;
  damage?: string;
  accessories?: string;
  intakeMode: "assessment" | "repair";
  promisedOn?: string;
  appointmentId?: string;
  estimateMinutes?: number;
  priority?: JobPriority;
  brief?: string;
  intakeChecks?: { label: string; result?: "pass" | "fail" | "na" | "unable" | null; reason?: string }[];
  leadSource?: string;
  shopId?: string;
  expressLane?: string;
  powersOn?: "yes" | "no" | "unable";
  unableToTestReason?: string;
  accessInstructions?: string;
  familyVisitId?: string;
  familyVisitLabel?: string;
};

async function createJobInTx(tx: Db, actor: Actor, input: CreateJobInput) {
  if (!["phone", "tablet", "laptop", "desktop"].includes(input.deviceType)) {
    throw new HttpError(400, "Choose a phone, tablet, laptop, or desktop.");
  }
  if (!input.brand.trim() || !input.model.trim() || !input.fault.trim()) {
    throw new HttpError(400, "Enter the brand, model, and reported fault.");
  }
  const priority: JobPriority = input.priority && JOB_PRIORITY_LABEL[input.priority] ? input.priority : "normal";
  const customerId = input.customerId ?? (await createCustomer(tx, input.customer ?? { name: "" }));
  const customer = await one(tx, `SELECT * FROM customers WHERE id = $1`, [customerId]);
  if (!customer) throw new HttpError(404, "Customer not found.");
  const jobId = id();
  const number = await nextJobNumber(tx);
  const at = nowIso();
  const faultText = input.brief?.trim() ? `${input.fault.trim()}\n${input.brief.trim()}` : input.fault.trim();
  await tx.query(
    `INSERT INTO jobs(id, number, customer_id, device_type, brand, model, imei, serial_number, fault, damage, accessories, intake_mode, status, promised_on, next_action, appointment_id, estimate_minutes, priority, brief, lead_source, shop_id, express_lane, created_at, updated_at)
     VALUES ($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,$12,'checked_in',$13,$14,$15,$16,$17,$18,$19,$20,$21,$22,$22)`,
    [
      jobId,
      number,
      customerId,
      input.deviceType,
      input.brand.trim(),
      input.model.trim(),
      (input.imei ?? "").trim(),
      (input.serialNumber ?? "").trim(),
      faultText,
      input.damage ?? "",
      input.accessories ?? "",
      input.intakeMode,
      input.promisedOn ?? null,
      suggestedNextAction("checked_in"),
      input.appointmentId ?? null,
      input.estimateMinutes ?? 0,
      priority,
      (input.brief ?? "").trim(),
      (input.leadSource ?? "").trim(),
      input.shopId?.trim() || null,
      (input.expressLane ?? "").trim(),
      at,
    ],
  );
  await tx.query(`INSERT INTO job_events(id, job_id, at, actor_id, from_status, to_status, note) VALUES ($1,$2,$3,$4,NULL,'checked_in',$5)`, [
    id(),
    jobId,
    at,
    actor.id,
    `${input.intakeMode === "assessment" ? "Assessment only" : "Accepted for repair once terms are given"} · ${JOB_PRIORITY_LABEL[priority]}`,
  ]);
  // TechBench NQ intake extras (columns added by ensureTechBenchNqSchema)
  try {
    const { sanitizeAccessInstructions } = await import("./techbench-nq.js");
    const access = sanitizeAccessInstructions(input.accessInstructions);
    if (input.powersOn === "unable" && !str(input.unableToTestReason || "").trim()) {
      throw new HttpError(400, "Say why intake testing could not be completed.");
    }
    await tx.query(
      `UPDATE jobs SET powers_on = $2, unable_to_test_reason = $3, access_instructions = $4 WHERE id = $1`,
      [jobId, input.powersOn ?? "", (input.unableToTestReason ?? "").trim(), access],
    );
  } catch (error) {
    if (error instanceof HttpError) throw error;
    /* columns may not exist on very old DBs mid-migrate */
  }

  if (input.intakeChecks?.length) {
    for (const check of input.intakeChecks) {
      const label = check.label.trim();
      if (!label) continue;
      const result =
        check.result === "pass" || check.result === "fail" || check.result === "na" || check.result === "unable"
          ? check.result
          : null;
      if ((result === "fail" || result === "unable") && !str(check.reason || "").trim()) {
        throw new HttpError(400, `Add a reason for “${label}” (${result}).`);
      }
      const checkId = id();
      await tx.query(
        `INSERT INTO checklist_items(id, job_id, phase, label, result, actor_id, at) VALUES ($1,$2,'pre',$3,$4,$5,$6)`,
        [checkId, jobId, label, result, result ? actor.id : null, result ? at : null],
      );
      if (check.reason?.trim()) {
        try {
          await tx.query(`UPDATE checklist_items SET result_reason = $2 WHERE id = $1`, [checkId, check.reason.trim()]);
        } catch {
          /* column may be missing briefly */
        }
      }
    }
    const failed = input.intakeChecks.filter((c) => c.result === "fail" || c.result === "unable").map((c) => c.label);
    if (failed.length) {
      await tx.query(`INSERT INTO job_notes(id, job_id, at, actor_id, body) VALUES ($1,$2,$3,$4,$5)`, [
        id(),
        jobId,
        at,
        actor.id,
        `Pre-repair tests not working: ${failed.join(", ")}`,
      ]);
    }
  }
  await audit(tx, actor.id, "job.create", "job", jobId, { number, priority, intakeChecks: input.intakeChecks?.length ?? 0 });
  return { id: jobId, number, priority, status: "checked_in" as const, nextAction: suggestedNextAction("checked_in"), customerId };
}

export async function createJob(db: Db, actor: Actor, input: CreateJobInput) {
  const created = await db.tx(async (tx) => createJobInTx(tx, actor, input));
  if (input.familyVisitId || input.familyVisitLabel) {
    try {
      const { createOrAttachFamilyVisit } = await import("./shop-floor-pack.js");
      await createOrAttachFamilyVisit(db, actor, {
        customerId: created.customerId,
        jobId: created.id,
        visitId: input.familyVisitId,
        label: input.familyVisitLabel,
      });
    } catch (error) {
      if (error instanceof HttpError) throw error;
    }
  }
  const { customerId: _customerId, ...rest } = created;
  return rest;
}

export async function changeStatus(db: Db, actor: Actor, jobId: string, status: JobStatus, note = "") {
  if (!JOB_STATUS_LABEL[status]) throw new HttpError(400, "Unknown status.");
  return db.tx(async (tx) => {
    const job = await lockJob(tx, jobId);
    const from = str(job.status) as JobStatus;
    if (status === "ready_for_pickup" || status === "collected") {
      throw new HttpError(409, "Use the post-repair checks and the handover to move this job forward.");
    }
    if (!TRANSITIONS[from]?.includes(status)) throw new HttpError(409, `${JOB_STATUS_LABEL[from]} cannot move to ${JOB_STATUS_LABEL[status]}.`);
    if (status === "in_repair" || status === "testing") {
      const { assertConsentAllowsRepairProgress } = await import("./consent.js");
      await assertConsentAllowsRepairProgress(tx, str(job.id), job.terms_delivered_at, {
        operation: "repair_progress",
      });
    }
    if (status === "cancelled") await releaseReservations(tx, str(job.id), actor.id);
    await tx.query(`UPDATE jobs SET status = $2, next_action = $3, updated_at = $4 WHERE id = $1`, [
      str(job.id),
      status,
      suggestedNextAction(status),
      nowIso(),
    ]);
    await tx.query(`INSERT INTO job_events(id, job_id, at, actor_id, from_status, to_status, note) VALUES ($1,$2,$3,$4,$5,$6,$7)`, [
      id(),
      str(job.id),
      nowIso(),
      actor.id,
      from,
      status,
      note,
    ]);
    return { status };
  });
}

async function releaseReservations(db: Db, jobId: string, actorId: string | null) {
  const rows = await many(db, `SELECT * FROM reservations WHERE job_id = $1 AND status = 'reserved' FOR UPDATE`, [jobId]);
  for (const row of rows) {
    await movement(db, str(row.part_id), 0, -num(row.qty), "release", actorId, jobId, "Reservation released");
    await db.query(`UPDATE reservations SET status = 'released' WHERE id = $1`, [str(row.id)]);
  }
}

export async function addNote(db: Db, actor: Actor, jobId: string, body: string) {
  const job = await one(db, `SELECT id FROM jobs WHERE id = $1 OR number = $1`, [jobId]);
  if (!job) throw new HttpError(404, "Job not found.");
  if (!body.trim()) throw new HttpError(400, "Write a note.");
  await db.query(`INSERT INTO job_notes(id, job_id, at, actor_id, body) VALUES ($1,$2,$3,$4,$5)`, [
    id(),
    str(job.id),
    nowIso(),
    actor.id,
    body.trim(),
  ]);
}

export async function moveTray(db: Db, actor: Actor, jobId: string, location: string) {
  return db.tx(async (tx) => {
    const job = await lockJob(tx, jobId);
    if (["collected", "cancelled"].includes(str(job.status))) throw new HttpError(409, "This job is closed.");
    const next = location.trim();
    if (!next) throw new HttpError(400, "Enter a tray, shelf, or bin.");
    await tx.query(`UPDATE jobs SET tray = $2, updated_at = $3 WHERE id = $1`, [str(job.id), next, nowIso()]);
    await tx.query(`INSERT INTO tray_moves(id, job_id, at, actor_id, from_location, to_location, note) VALUES ($1,$2,$3,$4,$5,$6,'')`, [
      id(),
      str(job.id),
      nowIso(),
      actor.id,
      job.tray ? str(job.tray) : null,
      next,
    ]);
    return { tray: next };
  });
}

export async function deliverTerms(db: Db, actor: Actor, jobId: string, method: "print" | "email" | "in_person") {
  if (!["print", "email", "in_person"].includes(method)) throw new HttpError(400, "Say how the terms were given.");
  return db.tx(async (tx) => {
    const job = await lockJob(tx, jobId);
    if (job.terms_snapshot) {
      await audit(tx, actor.id, "terms.deliver.again", "job", str(job.id), { method });
      return { alreadyRecorded: true, method: str(job.terms_delivery_method) };
    }
    const published = await one(tx, `SELECT * FROM terms_versions WHERE status = 'published' ORDER BY version DESC LIMIT 1`);
    if (!published) throw new HttpError(409, "Publish the repair terms before giving them to a customer.");
    const diagnostic = await setting(tx, "diagnostic", DEFAULT_DIAGNOSTIC);
    const notices = await setting(tx, "notices", DEFAULT_NOTICES);
    const snapshot = {
      termsVersionId: str(published.id),
      version: num(published.version),
      terms: str(published.body),
      dataLossNotice: DATA_LOSS_NOTICE,
      refurbishedNotice: notices.refurbishedPractice ? REFURBISHED_GOODS_NOTICE : null,
      diagnosticFeeCents: diagnostic.feeCents,
      diagnosticPolicy: diagnostic.policy,
      diagnosticPolicyText: DIAGNOSTIC_POLICY_TEXT,
      intakeMode: str(job.intake_mode),
      device: { type: str(job.device_type), brand: str(job.brand), model: str(job.model) },
      fault: str(job.fault),
      damage: str(job.damage ?? ""),
      accessories: str(job.accessories ?? ""),
      shownAt: nowIso(),
      method,
    };
    await tx.query(
      `UPDATE jobs SET terms_version_id = $2, terms_delivered_at = $3, terms_delivery_method = $4, diagnostic_cents = $5, diagnostic_disclosed = 1, terms_snapshot = $6, updated_at = $3 WHERE id = $1`,
      [str(job.id), str(published.id), snapshot.shownAt, method, diagnostic.feeCents, JSON.stringify(snapshot)],
    );
    await audit(tx, actor.id, "terms.deliver", "job", str(job.id), { method, version: snapshot.version });
    return { alreadyRecorded: false, snapshot };
  });
}

export async function saveDraftTerms(db: Db, actor: Actor, body: string) {
  assertCan(actor, "terms.publish");
  if (!body.trim()) throw new HttpError(400, "The terms cannot be empty.");
  if (body.includes(REFURBISHED_GOODS_NOTICE)) {
    throw new HttpError(400, "Keep the prescribed repair notice out of the editable terms. It is shown separately.");
  }
  const draft = await one(db, `SELECT * FROM terms_versions WHERE status = 'draft' ORDER BY created_at DESC LIMIT 1`);
  if (!draft) {
    await db.query(`INSERT INTO terms_versions(id, status, body, created_at) VALUES ($1,'draft',$2,$3)`, [id(), body, nowIso()]);
  } else {
    await db.query(`UPDATE terms_versions SET body = $2 WHERE id = $1`, [str(draft.id), body]);
  }
  await audit(db, actor.id, "terms.draft", "terms", null, {});
}

export async function publishTerms(db: Db, actor: Actor, legalReviewConfirmed: boolean) {
  assertCan(actor, "terms.publish");
  if (legalReviewConfirmed !== true) {
    throw new HttpError(409, "Confirm the Queensland legal review before publishing terms for customers.");
  }
  return db.tx(async (tx) => {
    const draft = await one(tx, `SELECT * FROM terms_versions WHERE status = 'draft' ORDER BY created_at DESC LIMIT 1`);
    if (!draft) throw new HttpError(409, "There is no draft to publish.");
    const max = await one<{ version: number }>(tx, `SELECT COALESCE(MAX(version), 0) AS version FROM terms_versions WHERE status = 'published'`);
    const version = num(max?.version) + 1;
    const publishedId = id();
    const at = nowIso();
    await tx.query(
      `INSERT INTO terms_versions(id, version, status, body, legal_review_confirmed_at, legal_review_by, published_at, created_at)
       VALUES ($1,$2,'published',$3,$4,$5,$4,$4)`,
      [publishedId, version, str(draft.body), at, actor.id],
    );
    await audit(tx, actor.id, "terms.publish", "terms", publishedId, { version });
    try {
      const { syncPublishedConsentTermsFromLegacy } = await import("./consent.js");
      await syncPublishedConsentTermsFromLegacy(tx, str(draft.body), `v${version}`);
    } catch {
      /* consent terms sync is best-effort so legacy publish still succeeds */
    }
    return { id: publishedId, version };
  });
}

export async function updatePricing(
  db: Db,
  actor: Actor,
  input: {
    shopMarkupBps: number;
    gstRegistered: boolean;
    gstRateBps: number;
    defaultLabourCents: number;
    defaultMarkupBps?: number;
    discountStacking?: import("./util.js").DiscountStackingRules;
  },
) {
  assertCan(actor, "pricing.manage");
  if (input.defaultLabourCents < 0) throw new HttpError(400, "Labour cannot be negative.");
  const current = await setting(db, "pricing", DEFAULT_PRICING);
  const saved = {
    ...current,
    ...input,
    defaultMarkupBps: input.defaultMarkupBps ?? input.shopMarkupBps,
    shopMarkupBps: input.shopMarkupBps,
    discountStacking: input.discountStacking ?? current.discountStacking,
  };
  await putSetting(db, "pricing", saved);
  await audit(db, actor.id, "pricing.update", "settings", "pricing", saved);
}

export async function updateDiagnostic(db: Db, actor: Actor, input: { feeCents: number; policy: "apply_to_repair" | "keep_separate" }) {
  assertCan(actor, "pricing.manage");
  await putSetting(db, "diagnostic", input);
  await audit(db, actor.id, "diagnostic.update", "settings", "diagnostic", input);
}

export async function setRefurbishedPractice(db: Db, actor: Actor, enabled: boolean) {
  assertCan(actor, "terms.publish");
  await putSetting(db, "notices", { refurbishedPractice: enabled });
  await audit(db, actor.id, "notices.refurbished", "settings", "notices", { enabled });
}

function labourAmount(preset: Record<string, unknown>, fallback: number) {
  if (str(preset.labour_mode) === "time") {
    const hourly = preset.hourly_cents == null ? fallback : num(preset.hourly_cents);
    return Math.round((hourly * num(preset.estimated_minutes)) / 60);
  }
  return num(preset.labour_cents);
}

async function ensureDraft(db: Db, jobId: string) {
  const draft = await one(db, `SELECT * FROM quotes WHERE job_id = $1 AND status = 'draft' ORDER BY version DESC LIMIT 1`, [jobId]);
  if (draft) return draft;
  const max = await one<{ version: number }>(db, `SELECT COALESCE(MAX(version), 0) AS version FROM quotes WHERE job_id = $1`, [jobId]);
  const quoteId = id();
  await db.query(`INSERT INTO quotes(id, job_id, version, status, created_at) VALUES ($1,$2,$3,'draft',$4)`, [
    quoteId,
    jobId,
    num(max?.version) + 1,
    nowIso(),
  ]);
  return { id: quoteId, job_id: jobId, version: num(max?.version) + 1, status: "draft" };
}

async function resequence(db: Db, quoteId: string) {
  const rows = await many(db, `SELECT * FROM quote_lines WHERE quote_id = $1`, [quoteId]);
  const ordered = orderQuoteLines(rows.map(toLine));
  for (let index = 0; index < ordered.length; index += 1) {
    await db.query(`UPDATE quote_lines SET position = $2 WHERE id = $1`, [ordered[index]!.id, index]);
  }
  return ordered;
}

export async function scanQuotePart(
  db: Db,
  actor: Actor,
  jobId: string,
  input: { barcode: string; presetId?: string; authorisedLabourCents?: number; qty?: number },
) {
  return db.tx(async (tx) => {
    const job = await lockJob(tx, jobId);
    if (["collected", "cancelled"].includes(str(job.status))) throw new HttpError(409, "This job is closed.");
    const part = await one<PartRow>(tx, `SELECT * FROM parts WHERE barcode = $1 OR sku = $1`, [input.barcode.trim()]);
    if (!part || num(part.active) !== 1) throw new HttpError(404, "No active part uses that barcode.");
    const priced = await pricePart(tx, part);
    const matches = await many(
      tx,
      `SELECT * FROM presets WHERE lower(device_model) = lower($1) AND (part_grade = '' OR lower(part_grade) = lower($2))`,
      [str(job.model), str(part.grade)],
    );
    let preset = input.presetId ? await one(tx, `SELECT * FROM presets WHERE id = $1`, [input.presetId]) : matches.length === 1 ? matches[0] : null;
    if (input.presetId && !preset) throw new HttpError(404, "That repair service was not found.");
    const choicePayload = {
      code: "labour_required",
      choices: matches.map((row) => ({
        id: str(row.id),
        repair_type: str(row.repair_type),
        device_model: str(row.device_model),
        labour_cents: labourAmount(row, priced.pricing.defaultLabourCents),
        estimated_minutes: num(row.estimated_minutes),
      })),
      barcode: input.barcode.trim(),
    };
    if (!preset && matches.length > 1 && input.authorisedLabourCents == null) {
      throw new HttpError(409, "More than one repair service matches. Choose one.", choicePayload);
    }
    let labourCents: number | null = null;
    let taskId: string | null = null;
    let taskLabel = "Labour";
    if (input.authorisedLabourCents != null) {
      assertCan(actor, "labour.authorise");
      if (!Number.isInteger(input.authorisedLabourCents) || input.authorisedLabourCents < 0) {
        throw new HttpError(400, "Enter the labour charge in cents.");
      }
      labourCents = input.authorisedLabourCents;
      taskId = preset ? str(preset.id) : `manual-${str(job.id)}`;
      taskLabel = preset ? `${str(preset.repair_type)} labour` : "Authorised labour";
    } else if (preset) {
      labourCents = labourAmount(preset, priced.pricing.defaultLabourCents);
      taskId = str(preset.id);
      taskLabel = `${str(preset.repair_type)} labour`;
    } else {
      throw new HttpError(
        409,
        "Choose the repair service or enter an authorised labour charge before this part can be quoted.",
        choicePayload,
      );
    }
    const quote = await ensureDraft(tx, str(job.id));
    const qty = input.qty ?? 1;
    if (!Number.isInteger(qty) || qty <= 0) throw new HttpError(400, "Quantity must be a whole number.");
    await tx.query(
      `INSERT INTO quote_lines(id, quote_id, kind, repair_task_id, part_id, sku, description, qty, unit_cents, cost_cents, gst_treatment, position)
       VALUES ($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,0)`,
      [
        id(),
        str(quote.id),
        str(part.grade) === "" && num(part.cost_cents) === 0 ? "consumable" : "part",
        taskId,
        str(part.id),
        str(part.sku),
        str(part.name),
        qty,
        priced.sellCents,
        num(part.cost_cents),
        str(part.gst_treatment),
      ],
    );
    const existingLabour = await one(
      tx,
      `SELECT id FROM quote_lines WHERE quote_id = $1 AND kind = 'labour' AND repair_task_id = $2`,
      [str(quote.id), taskId],
    );
    if (!existingLabour) {
      await tx.query(
        `INSERT INTO quote_lines(id, quote_id, kind, repair_task_id, part_id, sku, description, qty, unit_cents, cost_cents, gst_treatment, position)
         VALUES ($1,$2,'labour',$3,NULL,NULL,$4,1,$5,NULL,'inclusive',0)`,
        [id(), str(quote.id), taskId, taskLabel, labourCents],
      );
    }
    const lines = await resequence(tx, str(quote.id));
    const pricing = await setting(tx, "pricing", DEFAULT_PRICING);
    return { quoteId: str(quote.id), ...quoteTotals(lines, pricing.gstRegistered, pricing.gstRateBps), choices: matches };
  });
}

export async function addDiscount(
  db: Db,
  actor: Actor,
  jobId: string,
  description: string,
  amountCents: number,
  discountType?: "fixed" | "percent" | "promo",
) {
  const { assertDiscountAllowed, formatDiscountDescription } = await import("./discount-rules.js");
  return db.tx(async (tx) => {
    const job = await lockJob(tx, jobId);
    const quote = await ensureDraft(tx, str(job.id));
    const kind = discountType ?? "fixed";
    await assertDiscountAllowed(tx, actor, str(quote.id), amountCents, kind);
    const labelled = formatDiscountDescription(kind, description);
    await tx.query(
      `INSERT INTO quote_lines(id, quote_id, kind, description, qty, unit_cents, gst_treatment, position)
       VALUES ($1,$2,'discount',$3,1,$4,'inclusive',0)`,
      [id(), str(quote.id), labelled, -amountCents],
    );
    const lines = await resequence(tx, str(quote.id));
    const pricing = await setting(tx, "pricing", DEFAULT_PRICING);
    let totals;
    try {
      totals = quoteTotals(lines, pricing.gstRegistered, pricing.gstRateBps);
    } catch {
      throw new HttpError(409, "That discount would exceed the quote total.");
    }
    await audit(tx, actor.id, "quote.discount", "quote", str(quote.id), { amountCents, kind });
    return totals;
  });
}

export async function removeQuoteLine(db: Db, actor: Actor, jobId: string, lineId: string) {
  return db.tx(async (tx) => {
    const job = await lockJob(tx, jobId);
    if (["collected", "cancelled"].includes(str(job.status))) throw new HttpError(409, "This job is closed.");
    const quote = await one(tx, `SELECT * FROM quotes WHERE job_id = $1 AND status = 'draft' ORDER BY version DESC LIMIT 1`, [str(job.id)]);
    if (!quote) throw new HttpError(409, "Only draft quotes can be edited. Reissue to change an issued quote.");
    const line = await one(tx, `SELECT * FROM quote_lines WHERE id = $1 AND quote_id = $2`, [lineId, str(quote.id)]);
    if (!line) throw new HttpError(404, "That quote line was not found on the draft.");
    await tx.query(`DELETE FROM quote_lines WHERE id = $1`, [lineId]);
    const lines = await resequence(tx, str(quote.id));
    const pricing = await setting(tx, "pricing", DEFAULT_PRICING);
    const totals = quoteTotals(lines, pricing.gstRegistered, pricing.gstRateBps);
    await audit(tx, actor.id, "quote.line.remove", "quote", str(quote.id), { lineId, kind: str(line.kind) });
    return totals;
  });
}

export async function setQuoteLineQty(db: Db, actor: Actor, jobId: string, lineId: string, qty: number) {
  if (!Number.isInteger(qty) || qty <= 0) throw new HttpError(400, "Quantity must be a whole number.");
  return db.tx(async (tx) => {
    const job = await lockJob(tx, jobId);
    if (["collected", "cancelled"].includes(str(job.status))) throw new HttpError(409, "This job is closed.");
    const quote = await one(tx, `SELECT * FROM quotes WHERE job_id = $1 AND status = 'draft' ORDER BY version DESC LIMIT 1`, [str(job.id)]);
    if (!quote) throw new HttpError(409, "Only draft quotes can be edited.");
    const line = await one(tx, `SELECT * FROM quote_lines WHERE id = $1 AND quote_id = $2`, [lineId, str(quote.id)]);
    if (!line) throw new HttpError(404, "That quote line was not found on the draft.");
    if (str(line.kind) === "labour" || str(line.kind) === "discount") {
      throw new HttpError(409, "Change labour or discount by removing the line and adding it again.");
    }
    await tx.query(`UPDATE quote_lines SET qty = $2 WHERE id = $1`, [lineId, qty]);
    const lines = await resequence(tx, str(quote.id));
    const pricing = await setting(tx, "pricing", DEFAULT_PRICING);
    const totals = quoteTotals(lines, pricing.gstRegistered, pricing.gstRateBps);
    await audit(tx, actor.id, "quote.line.qty", "quote", str(quote.id), { lineId, qty });
    return totals;
  });
}

export async function issueQuote(db: Db, actor: Actor, jobId: string) {
  return db.tx(async (tx) => {
    const job = await lockJob(tx, jobId);
    const quote = await one(tx, `SELECT * FROM quotes WHERE job_id = $1 AND status = 'draft' ORDER BY version DESC LIMIT 1`, [str(job.id)]);
    if (!quote) throw new HttpError(409, "Add a part or a labour charge before issuing the quote.");
    const lines = await resequence(tx, str(quote.id));
    if (!lines.some((line) => line.kind === "labour")) {
      throw new HttpError(409, "Add a labour charge before issuing the quote. Labour sits after the parts.");
    }
    const pricing = await setting(tx, "pricing", DEFAULT_PRICING);
    const totals = quoteTotals(lines, pricing.gstRegistered, pricing.gstRateBps);
    const at = nowIso();
    await tx.query(`UPDATE quotes SET status = 'superseded' WHERE job_id = $1 AND status = 'issued' AND id <> $2`, [str(job.id), str(quote.id)]);
    const doc = await setting(tx, "quote_document", { validityDays: 14 }) as { validityDays?: number };
    const validityDays = Math.max(1, num(doc.validityDays) || 14);
    const expiresOn = new Date(Date.now() + validityDays * 86400000).toISOString().slice(0, 10);
    await tx.query(`UPDATE quotes SET status = 'issued', total_cents = $2, gst_cents = $3, issued_at = $4, expires_on = $5 WHERE id = $1`, [
      str(quote.id),
      totals.totalCents,
      totals.gstCents,
      at,
      expiresOn,
    ]);
    if (["checked_in", "diagnosing"].includes(str(job.status))) {
      await tx.query(`UPDATE jobs SET status = 'awaiting_approval', next_action = $2, updated_at = $3 WHERE id = $1`, [
        str(job.id),
        suggestedNextAction("awaiting_approval"),
        at,
      ]);
      await tx.query(`INSERT INTO job_events(id, job_id, at, actor_id, from_status, to_status, note) VALUES ($1,$2,$3,$4,$5,'awaiting_approval','Quote issued')`, [
        id(),
        str(job.id),
        at,
        actor.id,
        str(job.status),
      ]);
    }
    await audit(tx, actor.id, "quote.issue", "quote", str(quote.id), totals);
    return { quoteId: str(quote.id), ...totals };
  });
}

export async function approveQuote(db: Db, actor: Actor | null, jobId: string, key: string | undefined) {
  return withKey(db, key, async (tx) => {
    const job = await lockJob(tx, jobId);
    const quote = await one(tx, `SELECT * FROM quotes WHERE job_id = $1 AND status = 'issued' ORDER BY version DESC LIMIT 1`, [str(job.id)]);
    if (!quote) throw new HttpError(409, "There is no issued quote to approve.");
    {
      const { assertConsentAllowsRepairProgress } = await import("./consent.js");
      await assertConsentAllowsRepairProgress(tx, str(job.id), job.terms_delivered_at, {
        operation: "approve_quote",
        quoteId: str(quote.id),
        quoteVersion: num(quote.version),
      });
    }
    if (quote.expires_on && str(quote.expires_on) < brisbaneToday()) {
      throw new HttpError(409, "This quote has expired. Reissue it so prices are current, then approve again.");
    }
    if (str(job.status) === "cancelled") throw new HttpError(409, "This job is cancelled.");
    await releaseReservations(tx, str(job.id), actor?.id ?? null);
    const lines = await linesFor(tx, "quote_lines", "quote_id", str(quote.id));
    const shortfalls: { partId: string; shortfall: number }[] = [];
    for (const line of lines) {
      if ((line.kind !== "part" && line.kind !== "consumable") || !line.partId) continue;
      const result = await reservePart(tx, str(job.id), line.partId, line.qty, `${key}:${line.partId}`, actor?.id ?? null);
      if (result.shortfall > 0) shortfalls.push({ partId: line.partId, shortfall: result.shortfall });
    }
    if (num(job.approval_required) === 1) {
      throw new HttpError(409, "The quote price or scope changed after the last approval. Record a fresh customer approval first.");
    }
    const at = nowIso();
    await tx.query(`UPDATE quotes SET status = 'approved', decided_at = $2 WHERE id = $1`, [str(quote.id), at]);
    await tx.query(`UPDATE invoices SET status = 'superseded' WHERE job_id = $1 AND status = 'open'`, [str(job.id)]);
    const invoiceId = id();
    await tx.query(
      `INSERT INTO invoices(id, job_id, quote_id, total_cents, gst_cents, status, created_at) VALUES ($1,$2,$3,$4,$5,'open',$6)`,
      [invoiceId, str(job.id), str(quote.id), num(quote.total_cents), num(quote.gst_cents), at],
    );
    for (const line of lines) {
      await tx.query(
        `INSERT INTO invoice_lines(id, invoice_id, kind, repair_task_id, part_id, sku, description, qty, unit_cents, cost_cents, gst_treatment, position)
         VALUES ($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,$12)`,
        [id(), invoiceId, line.kind, line.repairTaskId, line.partId, line.sku, line.description, line.qty, line.unitCents, line.costCents, line.gstTreatment, lines.indexOf(line)],
      );
    }
    await copyChecks(tx, str(job.id), lines);
    const nextStatus: JobStatus = shortfalls.length > 0 ? "awaiting_parts" : "in_repair";
    await tx.query(
      `UPDATE jobs SET status = $2, intake_mode = 'repair', next_action = $3, updated_at = $4 WHERE id = $1`,
      [str(job.id), nextStatus, suggestedNextAction(nextStatus), at],
    );
    await tx.query(`INSERT INTO job_events(id, job_id, at, actor_id, from_status, to_status, note) VALUES ($1,$2,$3,$4,$5,$6,'Quote approved')`, [
      id(),
      str(job.id),
      at,
      actor?.id ?? null,
      str(job.status),
      nextStatus,
    ]);
    await audit(tx, actor?.id ?? null, "quote.approve", "quote", str(quote.id), { invoiceId, shortfalls });
    try {
      const { recordQuoteVersionApproval } = await import("./techbench-nq.js");
      await recordQuoteVersionApproval(tx, actor, str(job.id), {
        method: actor ? "staff" : "portal",
        quoteId: str(quote.id),
      });
    } catch {
      /* approval ledger best-effort */
    }
    return { quoteId: str(quote.id), invoiceId, status: nextStatus, shortfalls };
  });
}

async function reservePart(db: Db, jobId: string, partId: string, qty: number, key: string, actorId: string | null) {
  const existing = await one(db, `SELECT * FROM reservations WHERE idempotency_key = $1`, [key]);
  if (existing) return { reservedNow: num(existing.qty), shortfall: 0, replay: true };
  const part = await lockPart(db, partId);
  const alreadyRow = await one<{ qty: number }>(
    db,
    `SELECT COALESCE(SUM(qty), 0)::int AS qty FROM reservations WHERE job_id = $1 AND part_id = $2 AND status = 'reserved'`,
    [jobId, partId],
  );
  const already = num(alreadyRow?.qty);
  const still = Math.max(qty - already, 0);
  const avail = num(part.on_hand) - num(part.reserved);
  const take = Math.min(Math.max(avail, 0), still);
  if (take > 0) {
    await movement(db, partId, 0, take, "reserve", actorId, jobId, "Reserved for approved quote");
    await db.query(
      `INSERT INTO reservations(id, job_id, part_id, qty, status, idempotency_key, created_at) VALUES ($1,$2,$3,$4,'reserved',$5,$6)`,
      [id(), jobId, partId, take, key, nowIso()],
    );
  }
  return { reservedNow: take, shortfall: still - take, replay: false };
}

async function copyChecks(db: Db, jobId: string, lines: QuoteLine[]) {
  const existing = await one<{ n: number }>(db, `SELECT COUNT(*)::int AS n FROM checklist_items WHERE job_id = $1`, [jobId]);
  if (num(existing?.n) > 0) return;
  const taskIds = [...new Set(lines.map((line) => line.repairTaskId).filter(Boolean))] as string[];
  for (const taskId of taskIds) {
    const preset = await one(db, `SELECT checks_json FROM presets WHERE id = $1`, [taskId]);
    if (!preset) continue;
    const checks = JSON.parse(str(preset.checks_json)) as { phase: string; label: string }[];
    for (const check of checks) {
      await db.query(`INSERT INTO checklist_items(id, job_id, phase, label) VALUES ($1,$2,$3,$4)`, [id(), jobId, check.phase, check.label]);
    }
  }
}

export async function declineQuote(db: Db, actor: Actor | null, jobId: string) {
  return db.tx(async (tx) => {
    const job = await lockJob(tx, jobId);
    const quote = await one(tx, `SELECT * FROM quotes WHERE job_id = $1 AND status = 'issued' ORDER BY version DESC LIMIT 1`, [str(job.id)]);
    if (!quote) throw new HttpError(409, "There is no issued quote to decline.");
    await tx.query(`UPDATE quotes SET status = 'declined', decided_at = $2 WHERE id = $1`, [str(quote.id), nowIso()]);
    await tx.query(`UPDATE jobs SET status = 'diagnosing', next_action = $2, updated_at = $3 WHERE id = $1`, [
      str(job.id),
      "Customer declined the repair. The diagnostic fee stays payable.",
      nowIso(),
    ]);
    await tx.query(`INSERT INTO job_events(id, job_id, at, actor_id, from_status, to_status, note) VALUES ($1,$2,$3,$4,$5,'diagnosing','Quote declined')`, [
      id(),
      str(job.id),
      nowIso(),
      actor?.id ?? null,
      str(job.status),
    ]);
    return { declined: true };
  });
}

export async function fitPart(db: Db, actor: Actor, jobId: string, partId: string, qty: number) {
  return db.tx(async (tx) => {
    const job = await lockJob(tx, jobId);
    const rows = await many(tx, `SELECT * FROM reservations WHERE job_id = $1 AND part_id = $2 AND status = 'reserved' AND qty = $3 FOR UPDATE`, [
      str(job.id),
      partId,
      qty,
    ]);
    const row = rows[0];
    if (!row) throw new HttpError(409, "That quantity is not reserved on this job.");
    await movement(tx, partId, -qty, -qty, "fit", actor.id, str(job.id), "Fitted to the device");
    await tx.query(`UPDATE reservations SET status = 'fitted' WHERE id = $1`, [str(row.id)]);
    await tx.query(`UPDATE checklist_items SET part_id = $2 WHERE job_id = $1 AND part_id IS NULL AND phase = 'post'`, [str(job.id), partId]);
    return { fitted: qty };
  });
}

export async function takeDiagnostic(db: Db, actor: Actor, jobId: string, amountCents: number, method: string, key: string | undefined) {
  if (!["cash", "manual_terminal", "bank"].includes(method)) throw new HttpError(400, "Use cash, bank, or a manual terminal entry for this path.");
  return withKey(db, key, async (tx) => {
    const job = await lockJob(tx, jobId);
    if (num(job.diagnostic_disclosed) !== 1) {
      throw new HttpError(409, "Tell the customer about the diagnostic fee and record that the terms were given first.");
    }
    const paid = await one<{ amount: number }>(
      tx,
      `SELECT COALESCE(SUM(amount_cents),0)::int AS amount FROM payments WHERE job_id = $1 AND kind = 'diagnostic' AND status = 'confirmed'`,
      [str(job.id)],
    );
    if (num(paid?.amount) + amountCents > num(job.diagnostic_cents)) {
      throw new HttpError(400, "That is more than the diagnostic fee shown to the customer.");
    }
    const paymentId = id();
    await tx.query(
      `INSERT INTO payments(id, job_id, customer_id, kind, amount_cents, method, status, idempotency_key, reconciliation, created_at, confirmed_at)
       VALUES ($1,$2,$3,'diagnostic',$4,$5,'confirmed',$6,$7,$8,$8)`,
      [
        paymentId,
        str(job.id),
        str(job.customer_id),
        amountCents,
        method,
        key,
        method === "manual_terminal" ? "needs" : "not_required",
        nowIso(),
      ],
    );
    await audit(tx, actor.id, "payment.diagnostic", "payment", paymentId, { amountCents, method });
    return { paymentId, status: "confirmed" };
  });
}

export async function squareLiveConfigured(db?: Db) {
  if (!db) return Boolean(process.env.SQUARE_ACCESS_TOKEN) && process.env.SQUARE_ENV === "production";
  const { squareLiveConfigured: live } = await import("./square.js");
  return live(db);
}

export async function liveTerminalEnabled(db: Db) {
  const { liveTerminalEnabled: enabled } = await import("./square.js");
  return enabled(db);
}

export async function createTerminalCheckout(
  db: Db,
  actor: Actor,
  input: { invoiceId?: string; jobId?: string; kind: "repair" | "diagnostic" | "pos"; deviceId?: string },
  key: string | undefined,
) {
  const { assertNotTrainingBlocked } = await import("./training-mode.js");
  await assertNotTrainingBlocked(db, "payment");
  return withKey(db, key, async (tx) => {
    const live = await liveTerminalEnabled(tx);
    const mode = live ? "live" : "sandbox";
    let amount = 0;
    let jobId: string | null = input.jobId ?? null;
    let invoiceId: string | null = input.invoiceId ?? null;
    let customerId: string | null = null;
    if (input.kind === "repair") {
      const invoice = await one(tx, `SELECT * FROM invoices WHERE id = $1`, [input.invoiceId]);
      if (!invoice || str(invoice.status) !== "open") throw new HttpError(404, "Invoice not found.");
      const job = await lockJob(tx, str(invoice.job_id));
      const { jobMoney } = await import("./readmodel.js");
      const finance = await jobMoney(tx, job);
      if (finance.needsFreshApproval) throw new HttpError(409, "The quote changed. Ask for approval again before taking payment.");
      amount = finance.money.squareRepairCents;
      jobId = str(job.id);
      customerId = str(job.customer_id);
      invoiceId = str(invoice.id);
    } else if (input.kind === "diagnostic") {
      const job = await lockJob(tx, input.jobId ?? "");
      const { jobMoney } = await import("./readmodel.js");
      const finance = await jobMoney(tx, job);
      amount = finance.money.squareDiagnosticCents;
      jobId = str(job.id);
      customerId = str(job.customer_id);
    } else {
      const sale = await one(tx, `SELECT * FROM pos_sales WHERE id = $1`, [input.jobId]);
      if (!sale) throw new HttpError(404, "Sale not found.");
      amount = num(sale.total_cents);
      customerId = sale.customer_id ? str(sale.customer_id) : null;
      invoiceId = sale.invoice_id ? str(sale.invoice_id) : null;
    }
    if (amount <= 0) throw new HttpError(409, "Nothing is due on this charge.");
    const paymentId = id();
    const checkoutId = `chk_${paymentId}`;
    await tx.query(
      `INSERT INTO payments(id, job_id, invoice_id, pos_sale_id, customer_id, kind, amount_cents, method, status, square_checkout_id, idempotency_key, reconciliation, created_at)
       VALUES ($1,$2,$3,$4,$5,$6,$7,'square','pending',$8,$9,'not_required',$10)`,
      [paymentId, jobId, invoiceId, input.kind === "pos" ? input.jobId : null, customerId, input.kind, amount, checkoutId, key, nowIso()],
    );
    if (input.kind === "pos") {
      await tx.query(`UPDATE pos_sales SET status = 'paying' WHERE id = $1`, [input.jobId]);
    }
    if (live) {
      const { sendSquareCheckout } = await import("./square.js");
      await sendSquareCheckout(tx, amount, checkoutId, input.deviceId);
    }
    await audit(tx, actor.id, "payment.checkout", "payment", paymentId, { amount, mode, checkoutId });
    return { paymentId, checkoutId, amountCents: amount, currency: "AUD", status: "pending", mode, sandbox: mode === "sandbox" };
  });
}

export async function confirmSandboxCheckout(db: Db, actor: Actor, checkoutId: string) {
  if (await liveTerminalEnabled(db)) throw new HttpError(409, "Live Square is on. Wait for the webhook instead of the sandbox confirm.");
  return db.tx(async (tx) => applyCheckout(tx, checkoutId, `pay_${checkoutId}`, actor.id, true));
}

export async function applyCheckout(db: Db, checkoutId: string, squarePaymentId: string, actorId: string | null, sandbox: boolean) {
  const payment = await one(db, `SELECT * FROM payments WHERE square_checkout_id = $1 FOR UPDATE`, [checkoutId]);
  if (!payment) throw new HttpError(404, "Checkout not found.");
  if (str(payment.status) === "confirmed") return { paymentId: str(payment.id), status: "confirmed", replay: true };
  if (!["pending", "unknown"].includes(str(payment.status))) throw new HttpError(409, "This checkout is already closed.");
  const existingPay = await one(db, `SELECT id FROM payments WHERE square_payment_id = $1`, [squarePaymentId]);
  if (existingPay && str(existingPay.id) !== str(payment.id)) throw new HttpError(409, "That Square payment is already linked.");
  await db.query(
    `UPDATE payments SET status = 'confirmed', square_payment_id = $2, confirmed_at = $3, reconciliation = 'matched', sandbox = $4 WHERE id = $1`,
    [str(payment.id), squarePaymentId, nowIso(), sandbox ? 1 : 0],
  );
  if (str(payment.kind) === "pos" && payment.pos_sale_id) {
    await deductPosStock(db, str(payment.pos_sale_id), actorId);
    await db.query(`UPDATE pos_sales SET status = 'paid' WHERE id = $1`, [str(payment.pos_sale_id)]);
    try {
      const { markRefurbSoldForSale } = await import("./techbench-nq.js");
      await markRefurbSoldForSale(db, str(payment.pos_sale_id), actorId);
    } catch (error) {
      if (error instanceof HttpError) throw error;
    }
  }
  if (payment.job_id) await rebuildApplications(db, str(payment.job_id));
  await audit(db, actorId, sandbox ? "payment.sandbox" : "payment.webhook", "payment", str(payment.id), { squarePaymentId });
  return { paymentId: str(payment.id), status: "confirmed", replay: false, sandbox };
}

async function rebuildApplications(db: Db, jobId: string) {
  const job = await one(db, `SELECT * FROM jobs WHERE id = $1`, [jobId]);
  if (!job) return;
  const { jobMoney } = await import("./readmodel.js");
  const finance = await jobMoney(db, job);
  await db.query(`DELETE FROM payment_applications WHERE invoice_id IN (SELECT id FROM invoices WHERE job_id = $1)`, [jobId]);
  if (!finance.invoice || finance.money.creditCents <= 0) return;
  let left = finance.money.creditCents;
  for (const payment of finance.payments.filter((row) => row.kind === "diagnostic" && row.status === "confirmed")) {
    if (left <= 0) break;
    const refunded = finance.refunds.filter((row) => str(row.payment_id) === str(payment.id)).reduce((sum, row) => sum + num(row.amount_cents), 0);
    const net = num(payment.amount_cents) - refunded;
    const take = Math.min(Math.max(net, 0), left);
    if (take <= 0) continue;
    await db.query(`INSERT INTO payment_applications(id, payment_id, invoice_id, amount_cents) VALUES ($1,$2,$3,$4)`, [
      id(),
      str(payment.id),
      str(finance.invoice.id),
      take,
    ]);
    left -= take;
  }
}

export async function recheckPayment(db: Db, paymentId: string) {
  const payment = await one(db, `SELECT * FROM payments WHERE id = $1`, [paymentId]);
  if (!payment) throw new HttpError(404, "Payment not found.");
  const age = Date.now() - Date.parse(str(payment.created_at));
  let status = str(payment.status);
  if (status === "pending" && age > 90_000) status = "unknown";
  await db.query(`UPDATE payments SET status = $2, rechecked_at = $3 WHERE id = $1`, [paymentId, status === "pending" ? "unknown" : status, nowIso()]);
  return { status: status === "pending" ? "unknown" : status, rechecked: true, amountCents: num(payment.amount_cents), currency: "AUD" };
}

export async function cancelCheckout(db: Db, actor: Actor, paymentId: string) {
  const payment = await one(db, `SELECT * FROM payments WHERE id = $1`, [paymentId]);
  if (!payment) throw new HttpError(404, "Payment not found.");
  if (str(payment.status) === "confirmed") throw new HttpError(409, "This payment is already confirmed.");
  const rechecked = payment.rechecked_at;
  if (str(payment.status) === "pending" || (str(payment.status) === "unknown" && !rechecked)) {
    throw new HttpError(409, "Recheck this checkout before retrying or cancelling it.");
  }
  await db.query(`UPDATE payments SET status = 'cancelled' WHERE id = $1`, [paymentId]);
  if (payment.pos_sale_id) await db.query(`UPDATE pos_sales SET status = 'open' WHERE id = $1 AND status = 'paying'`, [str(payment.pos_sale_id)]);
  await audit(db, actor.id, "payment.cancel", "payment", paymentId, {});
  return { status: "cancelled" };
}

export async function applyWebhook(
  db: Db,
  body: { checkoutId: string; paymentId: string; amountCents: number; currency: string; status: string },
) {
  return db.tx(async (tx) => {
    const payment = await one(tx, `SELECT * FROM payments WHERE square_checkout_id = $1 FOR UPDATE`, [body.checkoutId]);
    if (!payment) throw new HttpError(404, "Checkout not found.");
    if (str(payment.status) === "confirmed" && str(payment.square_payment_id) === body.paymentId) {
      return { paymentId: str(payment.id), status: "confirmed", replay: true };
    }
    if (num(payment.amount_cents) !== body.amountCents || body.currency !== "AUD" || str(payment.currency) !== "AUD") {
      await tx.query(`UPDATE payments SET status = 'failed' WHERE id = $1 AND status <> 'confirmed'`, [str(payment.id)]);
      throw new HttpError(400, "The webhook does not match this checkout, amount, or currency.");
    }
    if (body.status !== "COMPLETED") {
      await tx.query(`UPDATE payments SET status = 'cancelled' WHERE id = $1 AND status <> 'confirmed'`, [str(payment.id)]);
      return { paymentId: str(payment.id), status: "cancelled", replay: false };
    }
    return applyCheckout(tx, body.checkoutId, body.paymentId, null, false);
  });
}

export async function createAppointment(
  db: Db,
  actor: Actor,
  input: {
    customerId?: string;
    customerName: string;
    customerPhone?: string;
    deviceType: string;
    brand: string;
    model: string;
    fault: string;
    startsAt: string;
    durationMinutes: number;
  },
) {
  const appointmentId = id();
  await db.query(
    `INSERT INTO appointments(id, customer_id, customer_name, customer_phone, device_type, brand, model, fault, starts_at, duration_minutes, status, created_at)
     VALUES ($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,'booked',$11)`,
    [
      appointmentId,
      input.customerId ?? null,
      input.customerName.trim(),
      input.customerPhone ?? "",
      input.deviceType,
      input.brand.trim(),
      input.model.trim(),
      input.fault.trim(),
      input.startsAt,
      input.durationMinutes,
      nowIso(),
    ],
  );
  await audit(db, actor.id, "appointment.create", "appointment", appointmentId, {});
  return { id: appointmentId };
}

export async function convertAppointment(db: Db, actor: Actor, appointmentId: string, intakeMode: "assessment" | "repair") {
  return db.tx(async (tx) => {
    const appointment = await one(tx, `SELECT * FROM appointments WHERE id = $1 FOR UPDATE`, [appointmentId]);
    if (!appointment || str(appointment.status) !== "booked") throw new HttpError(409, "That appointment cannot be checked in.");
    const created = await createJobInTx(tx, actor, {
      customerId: appointment.customer_id ? str(appointment.customer_id) : undefined,
      customer: appointment.customer_id ? undefined : { name: str(appointment.customer_name), phone: str(appointment.customer_phone) },
      deviceType: str(appointment.device_type),
      brand: str(appointment.brand),
      model: str(appointment.model),
      fault: str(appointment.fault),
      intakeMode,
      appointmentId,
      estimateMinutes: num(appointment.duration_minutes),
    });
    await tx.query(`UPDATE appointments SET status = 'converted', job_id = $2 WHERE id = $1`, [appointmentId, created.id]);
    return created;
  });
}

export async function manualPayment(
  db: Db,
  actor: Actor,
  input: { invoiceId?: string; jobId?: string; amountCents: number; method: string },
  key: string | undefined,
) {
  assertCan(actor, "payments.take");
  const { assertNotTrainingBlocked } = await import("./training-mode.js");
  await assertNotTrainingBlocked(db, "payment");
  return withKey(db, key, async (tx) => {
    const invoice = input.invoiceId ? await one(tx, `SELECT * FROM invoices WHERE id = $1`, [input.invoiceId]) : null;
    const job = await lockJob(tx, str(invoice?.job_id ?? input.jobId));
    const { jobMoney } = await import("./readmodel.js");
    const finance = await jobMoney(tx, job);
    if (input.amountCents <= 0 || input.amountCents > finance.money.squareRepairCents) {
      throw new HttpError(400, "That is more than the remaining balance.");
    }
    const paymentId = id();
    await tx.query(
      `INSERT INTO payments(id, job_id, invoice_id, customer_id, kind, amount_cents, method, status, idempotency_key, reconciliation, created_at, confirmed_at)
       VALUES ($1,$2,$3,$4,'repair',$5,$6,'confirmed',$7,$8,$9,$9)`,
      [
        paymentId,
        str(job.id),
        invoice ? str(invoice.id) : finance.invoice ? str(finance.invoice.id) : null,
        str(job.customer_id),
        input.amountCents,
        input.method,
        key,
        input.method === "manual_terminal" ? "needs" : "not_required",
        nowIso(),
      ],
    );
    await audit(tx, actor.id, "payment.manual", "payment", paymentId, { method: input.method });
    return { paymentId, status: "confirmed", reconciliation: input.method === "manual_terminal" ? "needs" : "not_required" };
  });
}

export async function refundPayment(db: Db, actor: Actor, paymentId: string, amountCents: number, key: string | undefined) {
  assertCan(actor, "refunds.manage");
  return withKey(db, key, async (tx) => {
    const payment = await one(tx, `SELECT * FROM payments WHERE id = $1 FOR UPDATE`, [paymentId]);
    if (!payment || str(payment.status) !== "confirmed") throw new HttpError(409, "Only a confirmed payment can be refunded.");
    const already = await one<{ amount: number }>(
      tx,
      `SELECT COALESCE(SUM(amount_cents),0)::int AS amount FROM refunds WHERE payment_id = $1 AND status = 'confirmed'`,
      [paymentId],
    );
    if (amountCents <= 0 || num(already?.amount) + amountCents > num(payment.amount_cents)) {
      throw new HttpError(400, "That refund is more than the amount still refundable.");
    }
    const live = (await squareLiveConfigured(tx)) && str(payment.method) === "square";
    let squareRefundId: string | null = null;
    let status = "confirmed";
    if (live) {
      squareRefundId = await sendSquareRefund(str(payment.square_payment_id), amountCents, key!);
      status = "confirmed";
    }
    const refundId = id();
    await tx.query(
      `INSERT INTO refunds(id, payment_id, amount_cents, status, square_refund_id, idempotency_key, created_at, confirmed_at)
       VALUES ($1,$2,$3,$4,$5,$6,$7,$7)`,
      [refundId, paymentId, amountCents, status, squareRefundId, key, nowIso()],
    );
    if (payment.job_id) await rebuildApplications(tx, str(payment.job_id));
    await audit(tx, actor.id, "payment.refund", "refund", refundId, { amountCents, sandbox: !live });
    return { refundId, status, sandbox: !live };
  });
}

async function sendSquareRefund(squarePaymentId: string, amountCents: number, key: string) {
  const token = process.env.SQUARE_ACCESS_TOKEN;
  if (!token || !squarePaymentId) throw new HttpError(409, "This payment has no Square id to refund.");
  const host = process.env.SQUARE_ENV === "production" ? "https://connect.squareup.com" : "https://connect.squareupsandbox.com";
  const response = await fetch(`${host}/v2/refunds`, {
    method: "POST",
    headers: { authorization: `Bearer ${token}`, "content-type": "application/json", "Square-Version": "2024-12-18" },
    body: JSON.stringify({ idempotency_key: key, payment_id: squarePaymentId, amount_money: { amount: amountCents, currency: "AUD" } }),
  });
  if (!response.ok) throw new HttpError(502, "Square did not accept the refund.");
  const body = (await response.json()) as { refund?: { id?: string } };
  return body.refund?.id ?? null;
}

export async function receiveSupplier(db: Db, actor: Actor, orderId: string, qty: number, key: string | undefined) {
  return withKey(db, key, async (tx) => {
    const order = await one(tx, `SELECT * FROM supplier_orders WHERE id = $1 FOR UPDATE`, [orderId]);
    if (!order) throw new HttpError(404, "Supplier order not found.");
    const remaining = num(order.qty) - num(order.qty_received);
    if (!Number.isInteger(qty) || qty <= 0 || qty > remaining) throw new HttpError(400, "That receipt is more than the order still expects.");
    const job = order.job_id ? await one(tx, `SELECT * FROM jobs WHERE id = $1`, [str(order.job_id)]) : null;
    const approved = job
      ? await one(tx, `SELECT id FROM quotes WHERE job_id = $1 AND status = 'approved' ORDER BY version DESC LIMIT 1`, [str(job.id)])
      : null;
    let stillNeeded = 0;
    if (job && approved && str(job.status) !== "cancelled") {
      const line = await one<{ qty: number }>(
        tx,
        `SELECT COALESCE(SUM(qty),0)::int AS qty FROM quote_lines WHERE quote_id = $1 AND part_id = $2 AND kind IN ('part','consumable')`,
        [str(approved.id), str(order.part_id)],
      );
      const held = await one<{ qty: number }>(
        tx,
        `SELECT COALESCE(SUM(qty),0)::int AS qty FROM reservations WHERE job_id = $1 AND part_id = $2 AND status IN ('reserved','fitted')`,
        [str(job.id), str(order.part_id)],
      );
      stillNeeded = Math.max(num(line?.qty) - num(held?.qty), 0);
    }
    const allocation = allocateReceipt({
      qty,
      jobStatus: job && approved && str(job.status) !== "cancelled" ? "approved" : "cancelled",
      stillNeeded,
    });
    await movement(tx, str(order.part_id), allocation.onHandDelta, allocation.reservedDelta, "receive", actor.id, job ? str(job.id) : null, "Supplier receipt");
    if (allocation.allocatedToJob > 0 && job) {
      await tx.query(
        `INSERT INTO reservations(id, job_id, part_id, qty, status, idempotency_key, created_at) VALUES ($1,$2,$3,$4,'reserved',$5,$6)`,
        [id(), str(job.id), str(order.part_id), allocation.allocatedToJob, `${key}:alloc`, nowIso()],
      );
    }
    const received = num(order.qty_received) + qty;
    const status = received >= num(order.qty) ? "received" : "partial";
    await tx.query(`UPDATE supplier_orders SET qty_received = $2, status = $3 WHERE id = $1`, [orderId, received, status]);
    const result = { ...allocation, status, qtyReceived: received, jobId: job ? str(job.id) : null };
    return result;
  }).then(async (result) => {
    if (result.jobId && result.status === "received") {
      try {
        const { notifyPartsArrived } = await import("./bench-pack.js");
        await notifyPartsArrived(db, actor, result.jobId);
      } catch {
        /* SMS is best-effort */
      }
    }
    return result;
  });
}

export async function adjustStock(db: Db, actor: Actor, partId: string, kind: "receive" | "count" | "adjust" | "return", qty: number, note: string) {
  assertCan(actor, "stock.adjust");
  return db.tx(async (tx) => {
    const part = await lockPart(tx, partId);
    if (kind === "count") {
      const delta = qty - num(part.on_hand);
      if (qty < num(part.reserved)) throw new HttpError(409, "The count is below the quantity reserved for jobs.");
      await movement(tx, partId, delta, 0, "count", actor.id, null, note || "Stock count");
      return { onHand: qty };
    }
    const delta = kind === "adjust" ? qty : Math.abs(qty);
    if (kind === "adjust" && !note.trim()) throw new HttpError(400, "Enter a reason for the adjustment.");
    await movement(tx, partId, delta, 0, kind, actor.id, null, note);
    return { delta };
  });
}

export async function createSupplierOrder(db: Db, actor: Actor, input: { jobId?: string; partId: string; supplier: string; qty: number; eta?: string }) {
  const orderId = id();
  await db.query(
    `INSERT INTO supplier_orders(id, job_id, part_id, supplier, qty, eta, status, created_at) VALUES ($1,$2,$3,$4,$5,$6,'ordered',$7)`,
    [orderId, input.jobId ?? null, input.partId, input.supplier.trim(), input.qty, input.eta ?? null, nowIso()],
  );
  if (input.jobId) {
    const job = await one(db, `SELECT status FROM jobs WHERE id = $1`, [input.jobId]);
    if (job && ["diagnosing", "awaiting_approval", "in_repair"].includes(str(job.status))) {
      await db.query(`UPDATE jobs SET status = 'awaiting_parts', next_action = $2, updated_at = $3 WHERE id = $1`, [
        input.jobId,
        suggestedNextAction("awaiting_parts"),
        nowIso(),
      ]);
    }
  }
  await audit(db, actor.id, "supplier.order", "supplier_order", orderId, input);
  return { id: orderId };
}

export async function posScan(db: Db, actor: Actor, input: { saleId?: string; barcode: string; presetId?: string }) {
  assertCan(actor, "pos.sell");
  return db.tx(async (tx) => {
    let saleId = input.saleId;
    if (!saleId) {
      saleId = id();
      await tx.query(`INSERT INTO pos_sales(id, status, created_at) VALUES ($1,'open',$2)`, [saleId, nowIso()]);
    }
    const sale = await one(tx, `SELECT * FROM pos_sales WHERE id = $1 FOR UPDATE`, [saleId]);
    if (!sale || str(sale.status) !== "open") throw new HttpError(409, "This sale is already finished.");
    const part = await one<PartRow>(tx, `SELECT * FROM parts WHERE barcode = $1 OR sku = $1`, [input.barcode.trim()]);
    if (!part) throw new HttpError(404, "No part uses that barcode.");
    const priced = await pricePart(tx, part);
    await tx.query(
      `INSERT INTO pos_lines(id, sale_id, kind, part_id, sku, description, qty, unit_cents, cost_cents, gst_treatment, position)
       VALUES ($1,$2,'part',$3,$4,$5,1,$6,$7,$8,0)`,
      [id(), saleId, str(part.id), str(part.sku), str(part.name), priced.sellCents, num(part.cost_cents), str(part.gst_treatment)],
    );
    if (input.presetId) {
      const preset = await one(tx, `SELECT * FROM presets WHERE id = $1`, [input.presetId]);
      if (!preset) throw new HttpError(404, "Repair service not found.");
      const existing = await one(tx, `SELECT id FROM pos_lines WHERE sale_id = $1 AND kind = 'labour' AND repair_task_id = $2`, [saleId, input.presetId]);
      if (!existing) {
        await tx.query(
          `INSERT INTO pos_lines(id, sale_id, kind, repair_task_id, description, qty, unit_cents, gst_treatment, position)
           VALUES ($1,$2,'labour',$3,$4,1,$5,'inclusive',0)`,
          [id(), saleId, input.presetId, `${str(preset.repair_type)} labour`, labourAmount(preset, priced.pricing.defaultLabourCents)],
        );
      }
    }
    const rows = await many(tx, `SELECT * FROM pos_lines WHERE sale_id = $1`, [saleId]);
    const lines = orderQuoteLines(rows.map(toLine));
    for (let index = 0; index < lines.length; index += 1) {
      await tx.query(`UPDATE pos_lines SET position = $2 WHERE id = $1`, [lines[index]!.id, index]);
    }
    const pricing = await setting(tx, "pricing", DEFAULT_PRICING);
    const totals = quoteTotals(lines, pricing.gstRegistered, pricing.gstRateBps);
    await tx.query(`UPDATE pos_sales SET total_cents = $2, gst_cents = $3 WHERE id = $1`, [saleId, totals.totalCents, totals.gstCents]);
    await audit(tx, actor.id, "pos.scan", "pos", saleId, { sku: str(part.sku) });
    return { saleId, ...totals };
  });
}

async function deductPosStock(db: Db, saleId: string, actorId: string | null) {
  const lines = await many(db, `SELECT * FROM pos_lines WHERE sale_id = $1 AND part_id IS NOT NULL`, [saleId]);
  for (const line of lines) {
    const part = await lockPart(db, str(line.part_id));
    if (num(part.on_hand) - num(part.reserved) < num(line.qty)) throw new HttpError(409, `${str(part.name)} is no longer available.`);
    await movement(db, str(line.part_id), -num(line.qty), 0, "pos_sale", actorId, null, "POS sale");
  }
}

export async function posPay(db: Db, actor: Actor, saleId: string, method: string, key: string | undefined) {
  assertCan(actor, "pos.sell");
  const { assertNotTrainingBlocked } = await import("./training-mode.js");
  await assertNotTrainingBlocked(db, "payment");
  if (method === "square") {
    const sale = await one(db, `SELECT * FROM pos_sales WHERE id = $1`, [saleId]);
    if (!sale) throw new HttpError(404, "Sale not found.");
    return createTerminalCheckout(db, actor, { kind: "pos", jobId: saleId }, key);
  }
  return withKey(db, key, async (tx) => {
    const sale = await one(tx, `SELECT * FROM pos_sales WHERE id = $1 FOR UPDATE`, [saleId]);
    if (!sale || str(sale.status) !== "open") throw new HttpError(409, "This sale is already finished.");
    await deductPosStock(tx, saleId, actor.id);
    const invoiceId = id();
    await tx.query(`INSERT INTO invoices(id, pos_sale_id, total_cents, gst_cents, status, created_at) VALUES ($1,$2,$3,$4,'open',$5)`, [
      invoiceId,
      saleId,
      num(sale.total_cents),
      num(sale.gst_cents),
      nowIso(),
    ]);
    const paymentId = id();
    await tx.query(
      `INSERT INTO payments(id, invoice_id, pos_sale_id, kind, amount_cents, method, status, idempotency_key, reconciliation, created_at, confirmed_at)
       VALUES ($1,$2,$3,'pos',$4,$5,'confirmed',$6,$7,$8,$8)`,
      [paymentId, invoiceId, saleId, num(sale.total_cents), method, key, method === "manual_terminal" ? "needs" : "not_required", nowIso()],
    );
    await tx.query(`UPDATE pos_sales SET status = 'paid', invoice_id = $2 WHERE id = $1`, [saleId, invoiceId]);
    try {
      const { markRefurbSoldForSale } = await import("./techbench-nq.js");
      await markRefurbSoldForSale(tx, saleId, actor.id);
    } catch (error) {
      if (error instanceof HttpError) throw error;
      /* no refurbished lines */
    }
    return { paymentId, status: "confirmed", invoiceId };
  });
}

export async function issueStoreCredit(db: Db, actor: Actor, customerId: string, amountCents: number, note: string, key: string | undefined) {
  assertCan(actor, "refunds.manage");
  if (!Number.isInteger(amountCents) || amountCents <= 0) throw new HttpError(400, "Issue a positive credit amount.");
  return withKey(db, key, async (tx) => {
    await one(tx, `SELECT id FROM customers WHERE id = $1 FOR UPDATE`, [customerId]);
    const creditId = id();
    const at = nowIso();
    await tx.query(
      `INSERT INTO store_credit(id, customer_id, amount_cents, note, idempotency_key, actor_id, created_at) VALUES ($1,$2,$3,$4,$5,$6,$7)`,
      [creditId, customerId, amountCents, note, key, actor.id, at],
    );
    await audit(tx, actor.id, "store_credit.issue", "customer", customerId, { creditId, amountCents, note });
    return { id: creditId };
  });
}

export async function redeemStoreCredit(db: Db, actor: Actor, customerId: string, amountCents: number, invoiceId: string | null, key: string | undefined) {
  assertCan(actor, "payments.take");
  if (!Number.isInteger(amountCents) || amountCents <= 0) throw new HttpError(400, "Enter a positive redeem amount.");
  return withKey(db, key, async (tx) => {
    await one(tx, `SELECT id FROM customers WHERE id = $1 FOR UPDATE`, [customerId]);
    const balance = await one<{ amount: number }>(tx, `SELECT COALESCE(SUM(amount_cents),0)::int AS amount FROM store_credit WHERE customer_id = $1`, [customerId]);
    const available = num(balance?.amount);
    if (amountCents > available) throw new HttpError(409, "That is more store credit than the customer has.");
    const rowId = id();
    const at = nowIso();
    await tx.query(
      `INSERT INTO store_credit(id, customer_id, amount_cents, note, idempotency_key, invoice_id, actor_id, created_at) VALUES ($1,$2,$3,'Redeemed',$4,$5,$6,$7)`,
      [rowId, customerId, -amountCents, key, invoiceId, actor.id, at],
    );
    await audit(tx, actor.id, "store_credit.redeem", "customer", customerId, {
      amountCents,
      balanceBefore: available,
      balanceAfter: available - amountCents,
      invoiceId,
      rowId,
    });
    return { redeemed: amountCents, balanceCents: available - amountCents };
  });
}

export async function createSigningLink(db: Db, actor: Actor, jobId: string, document: DocKind) {
  const job = await one(db, `SELECT * FROM jobs WHERE id = $1 OR number = $1`, [jobId]);
  if (!job) throw new HttpError(404, "Job not found.");
  await assertDocumentReady(db, job, document);
  const token = randomToken();
  const quote = document === "quote" ? await one(db, `SELECT id FROM quotes WHERE job_id = $1 AND status IN ('issued','approved') ORDER BY version DESC LIMIT 1`, [str(job.id)]) : null;
  await db.query(
    `INSERT INTO signing_links(id, token_hash, job_id, document, quote_id, expires_at, created_by, created_at) VALUES ($1,$2,$3,$4,$5,$6,$7,$8)`,
    [id(), sha256(token), str(job.id), document, quote ? str(quote.id) : null, new Date(Date.now() + 7 * 86400000).toISOString(), actor.id, nowIso()],
  );
  return { token, brief: BRIEFS[document] };
}

async function assertDocumentReady(db: Db, job: Record<string, unknown>, document: DocKind) {
  if (document === "intake" && !job.terms_delivered_at) {
    throw new HttpError(409, "Show the customer the full terms and repair notice before asking them to sign.");
  }
  if (document === "quote") {
    const quote = await one(db, `SELECT id FROM quotes WHERE job_id = $1 AND status = 'issued' ORDER BY version DESC LIMIT 1`, [str(job.id)]);
    if (!quote) throw new HttpError(409, "Issue the quote, and show it in full, before asking for approval.");
  }
}

export async function startTerminalSignature(db: Db, actor: Actor, jobId: string, document: DocKind, signerName: string) {
  const live = await liveTerminalEnabled(db);
  const job = await one(db, `SELECT * FROM jobs WHERE id = $1`, [jobId]);
  if (!job) throw new HttpError(404, "Job not found.");
  await assertDocumentReady(db, job, document);
  const actionId = id();
  await db.query(
    `INSERT INTO terminal_actions(id, job_id, document, brief, status, square_action_id, sandbox, created_at) VALUES ($1,$2,$3,$4,'pending',$5,$6,$7)`,
    [actionId, str(job.id), document, BRIEFS[document], live ? null : `sandbox_${actionId}`, live ? 0 : 1, nowIso()],
  );
  return { actionId, brief: BRIEFS[document], status: "pending", sandbox: !live, liveEnabled: live };
}

export async function completeSandboxSignature(db: Db, actor: Actor, actionId: string, signerName: string, imageBase64: string) {
  if (await liveTerminalEnabled(db)) throw new HttpError(409, "Live Terminal signing is on. Wait for Square.");
  return db.tx(async (tx) => {
    const action = await one(tx, `SELECT * FROM terminal_actions WHERE id = $1 FOR UPDATE`, [actionId]);
    if (!action) throw new HttpError(404, "Signature request not found.");
    const existing = await one(tx, `SELECT id FROM signatures WHERE square_action_id = $1`, [`sandbox_${actionId}`]);
    if (existing) return { signatureId: str(existing.id), replay: true, sandbox: true };
    const signatureId = await saveSignature(tx, {
      jobId: str(action.job_id),
      document: str(action.document) as DocKind,
      signerName,
      method: "terminal",
      staffUserId: actor.id,
      squareActionId: `sandbox_${actionId}`,
      sandbox: true,
      imageBase64,
    });
    await tx.query(`UPDATE terminal_actions SET status = 'completed', completed_at = $2 WHERE id = $1`, [actionId, nowIso()]);
    return { signatureId, replay: false, sandbox: true };
  });
}

export async function captureJobSignature(
  db: Db,
  actor: Actor,
  jobId: string,
  document: DocKind,
  signerName: string,
  imageBase64: string,
) {
  if (document === "pickup") assertCan(actor, "handover.record");
  const job = await one(db, `SELECT * FROM jobs WHERE id = $1 OR number = $1`, [jobId]);
  if (!job) throw new HttpError(404, "Job not found.");
  await assertDocumentReady(db, job, document);
  const signatureId = await saveSignature(db, {
    jobId: str(job.id),
    document,
    signerName,
    method: "browser",
    staffUserId: actor.id,
    squareActionId: null,
    sandbox: false,
    imageBase64,
  });
  return { signatureId };
}

export async function saveSignature(
  db: Db,
  input: {
    jobId: string;
    document: DocKind;
    signerName: string;
    method: "terminal" | "browser";
    staffUserId: string | null;
    squareActionId: string | null;
    sandbox: boolean;
    imageBase64: string;
    quoteId?: string | null;
  },
) {
  if (!input.signerName.trim()) throw new HttpError(400, "Enter the signer's name.");
  if (!input.imageBase64.startsWith("data:image/png;base64,") && !/^[A-Za-z0-9+/=]+$/.test(input.imageBase64.slice(0, 40))) {
    throw new HttpError(400, "The signature image is not valid.");
  }
  const job = await one(db, `SELECT * FROM jobs WHERE id = $1`, [input.jobId]);
  if (!job) throw new HttpError(404, "Job not found.");
  const quote = input.document === "quote"
    ? await one(db, `SELECT * FROM quotes WHERE job_id = $1 AND status IN ('issued','approved') ORDER BY version DESC LIMIT 1`, [input.jobId])
    : null;
  const signatureId = id();
  await db.query(
    `INSERT INTO signatures(id, job_id, document, terms_version_id, quote_id, snapshot_json, brief, signer_name, signed_at, method, staff_user_id, square_action_id, sandbox, image_base64)
     VALUES ($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,$12,$13,$14)`,
    [
      signatureId,
      input.jobId,
      input.document,
      job.terms_version_id ? str(job.terms_version_id) : null,
      quote ? str(quote.id) : input.quoteId ?? null,
      str(job.terms_snapshot ?? "{}"),
      BRIEFS[input.document],
      input.signerName.trim(),
      nowIso(),
      input.method,
      input.staffUserId,
      input.squareActionId,
      input.sandbox ? 1 : 0,
      input.imageBase64,
    ],
  );
  return signatureId;
}

export async function openSigningLink(db: Db, token: string) {
  const link = await one(db, `SELECT * FROM signing_links WHERE token_hash = $1`, [sha256(token)]);
  if (!link) return { state: "missing" as const };
  if (link.used_at) return { state: "used" as const };
  if (str(link.expires_at) < nowIso()) return { state: "expired" as const };
  const job = await one(db, `SELECT * FROM jobs WHERE id = $1`, [str(link.job_id)]);
  if (!job) return { state: "missing" as const };
  if (str(link.document) === "quote" && link.quote_id) {
    const quote = await one(db, `SELECT status FROM quotes WHERE id = $1`, [str(link.quote_id)]);
    if (!quote || str(quote.status) === "superseded" || str(quote.status) === "declined") return { state: "stale" as const };
  }
  const customer = await one(db, `SELECT name FROM customers WHERE id = $1`, [str(job.customer_id)]);
  const lines = link.quote_id ? await linesFor(db, "quote_lines", "quote_id", str(link.quote_id)) : [];
  const quote = link.quote_id ? await one(db, `SELECT * FROM quotes WHERE id = $1`, [str(link.quote_id)]) : null;
  return {
    state: "open" as const,
    link,
    job,
    customerName: customer ? str(customer.name) : "",
    lines,
    quote,
    snapshot: job.terms_snapshot ? JSON.parse(str(job.terms_snapshot)) : null,
    brief: BRIEFS[str(link.document) as DocKind],
  };
}

export async function consumeSigningLink(db: Db, token: string, input: { signerName: string; imageBase64: string; decision?: "approve" | "decline" }) {
  return db.tx(async (tx) => {
    const link = await one(tx, `SELECT * FROM signing_links WHERE token_hash = $1 FOR UPDATE`, [sha256(token)]);
    if (!link) throw new HttpError(404, "This link is not valid.");
    if (link.used_at) throw new HttpError(409, "This link has already been used.");
    if (str(link.expires_at) < nowIso()) throw new HttpError(410, "This link has expired.");
    const document = str(link.document) as DocKind;
    if (document === "quote" && input.decision === "decline") {
      const staff = link.created_by ? await one(tx, `SELECT * FROM users WHERE id = $1`, [str(link.created_by)]) : null;
      const actor = staff
        ? { id: str(staff.id), name: str(staff.name), email: str(staff.email), role: str(staff.role) as Actor["role"] }
        : null;
      await declineQuote(tx, actor, str(link.job_id));
      await tx.query(`UPDATE signing_links SET used_at = $2 WHERE id = $1`, [str(link.id), nowIso()]);
      return { done: "declined" };
    }
    const signatureId = await saveSignature(tx, {
      jobId: str(link.job_id),
      document,
      signerName: input.signerName,
      method: "browser",
      staffUserId: link.created_by ? str(link.created_by) : null,
      squareActionId: null,
      sandbox: false,
      imageBase64: input.imageBase64,
      quoteId: link.quote_id ? str(link.quote_id) : null,
    });
    if (document === "quote" && input.decision === "approve") {
      const quote = await one(tx, `SELECT status FROM quotes WHERE id = $1`, [str(link.quote_id)]);
      if (quote && str(quote.status) === "issued") {
        await approveQuote(tx, link.created_by ? { id: str(link.created_by), name: "Link", email: "", role: "counter" } : null, str(link.job_id), `link-${str(link.id)}`);
      }
    }
    await tx.query(`UPDATE signing_links SET used_at = $2 WHERE id = $1`, [str(link.id), nowIso()]);
    return { done: "signed", signatureId };
  });
}

export async function sendJobSms(
  db: Db,
  actor: Actor,
  jobId: string,
  template:
    | "quote"
    | "parts_delay"
    | "ready"
    | "eta_update"
    | "checkin"
    | "pickup_nudge"
    | "parts_arrived"
    | "uncollected_d3"
    | "uncollected_d7"
    | "uncollected_d14",
) {
  const job = await one(db, `SELECT * FROM jobs WHERE id = $1 OR number = $1`, [jobId]);
  if (!job) throw new HttpError(404, "Job not found.");
  const customer = await one(db, `SELECT * FROM customers WHERE id = $1`, [str(job.customer_id)]);
  if (!customer || !str(customer.phone)) throw new HttpError(409, "This customer has no phone number.");
  const quote = await one(db, `SELECT id, version FROM quotes WHERE job_id = $1 ORDER BY version DESC LIMIT 1`, [str(job.id)]);
  const order = await one(db, `SELECT id, eta FROM supplier_orders WHERE job_id = $1 ORDER BY created_at DESC LIMIT 1`, [str(job.id)]);
  const { waitTimeLabel } = await import("./board-pairing.js");
  const waitLabel = waitTimeLabel({
    status: str(job.status),
    promisedOn: job.promised_on ? str(job.promised_on) : null,
    partsEta: job.parts_eta ? str(job.parts_eta) : order?.eta ? str(order.eta) : null,
    estimateMinutes: job.estimate_minutes == null ? null : num(job.estimate_minutes),
  });
  const etaText = job.parts_eta ? str(job.parts_eta) : order?.eta ? str(order.eta) : waitLabel;
  const dedupe =
    template === "quote"
      ? `quote:${str(job.id)}:${quote ? str(quote.id) : "none"}`
      : template === "parts_delay"
        ? `parts:${str(job.id)}:${order ? str(order.id) : "none"}:${etaText}`
        : template === "eta_update"
          ? `eta:${str(job.id)}:${etaText}:${str(job.updated_at).slice(0, 16)}`
          : template === "checkin"
            ? `checkin:${str(job.id)}`
            : template === "pickup_nudge"
              ? `pickup:${str(job.id)}:${str(job.updated_at).slice(0, 13)}`
              : template === "parts_arrived"
                ? `parts_arrived:${str(job.id)}:${order ? str(order.id) : "none"}:${nowIso().slice(0, 13)}`
                : template.startsWith("uncollected_")
                  ? `${template}:${str(job.id)}`
                  : `ready:${str(job.id)}:${str(job.updated_at)}`;
  const existing = await one(db, `SELECT * FROM sms_messages WHERE dedupe_key = $1`, [dedupe]);
  if (existing) return { id: str(existing.id), status: str(existing.status), duplicate: true };
  const shop = await setting(db, "shop", DEFAULT_SHOP);
  let readyExtra = "";
  if (template === "ready") {
    const { readyBalanceText } = await import("./shop-features.js");
    readyExtra = await readyBalanceText(db, str(job.id));
  }
  const { renderSmsTemplate } = await import("./standout-features.js");
  const body = await renderSmsTemplate(db, template, {
    shop: shop.name,
    number: str(job.number),
    device: `${str(job.brand)} ${str(job.model)}`.trim(),
    eta: job.promised_on ? str(job.promised_on) : etaText,
    balance: readyExtra,
    wait: waitLabel,
  });
  const { sendSmsViaProvider } = await import("./integrations.js");
  const sent = await sendSmsViaProvider(db, str(customer.phone), body, shop.name);
  const status = sent.status;
  const providerId = sent.providerId;
  const messageId = id();
  try {
    await db.query(
      `INSERT INTO sms_messages(id, job_id, template, dedupe_key, to_phone, body, status, provider_id, created_at) VALUES ($1,$2,$3,$4,$5,$6,$7,$8,$9)`,
      [messageId, str(job.id), template, dedupe, str(customer.phone), body, status, providerId, nowIso()],
    );
  } catch (error) {
    const again = await one(db, `SELECT * FROM sms_messages WHERE dedupe_key = $1`, [dedupe]);
    if (again) return { id: str(again.id), status: str(again.status), duplicate: true };
    throw error;
  }
  await audit(db, actor.id, "sms.send", "sms", messageId, { template, status });
  const { smsStatusLabel } = await import("./ops-complete.js");
  return {
    id: messageId,
    status,
    statusLabel: smsStatusLabel(status),
    duplicate: false,
    body,
    simulated: status === "simulated",
    failed: status === "failed",
  };
}

export async function recordCheck(db: Db, actor: Actor, jobId: string, itemId: string, result: "pass" | "fail" | "na", notes: string) {
  if (!["pass", "fail", "na"].includes(result)) throw new HttpError(400, "Mark the check pass, fail, or not applicable.");
  await db.query(`UPDATE checklist_items SET result = $2, notes = $3, actor_id = $4, at = $5 WHERE id = $1 AND job_id = $6`, [
    itemId,
    result,
    notes,
    actor.id,
    nowIso(),
    jobId,
  ]);
}

export async function markReady(db: Db, actor: Actor, jobId: string, exceptionReason?: string) {
  try {
    const { assertReadyPhotoGate } = await import("./shop-floor-pack.js");
    await assertReadyPhotoGate(db, jobId);
  } catch (error) {
    if (error instanceof HttpError) throw error;
    /* photo gate optional on very old DBs */
  }
  return db.tx(async (tx) => {
    const job = await lockJob(tx, jobId);
    const status = str(job.status);
    if (status !== "testing" && !exceptionReason?.trim()) {
      throw new HttpError(409, "Move the job to QC / testing before marking ready, or record an authorised exception.");
    }
    const items = await many(tx, `SELECT * FROM checklist_items WHERE job_id = $1 AND phase = 'post'`, [str(job.id)]);
    const { assertPostQcAllowsProgress, auditQcException, summarisePostQc } = await import("./qc-gate.js");
    assertPostQcAllowsProgress(items, exceptionReason, actor, "ready");
    const summary = summarisePostQc(items);
    if (exceptionReason?.trim()) {
      await auditQcException(tx, actor, str(job.id), exceptionReason.trim(), "ready", summary);
    }
    const at = nowIso();
    await tx.query(`UPDATE jobs SET status = 'ready_for_pickup', next_action = $2, updated_at = $3 WHERE id = $1`, [
      str(job.id),
      suggestedNextAction("ready_for_pickup"),
      at,
    ]);
    await tx.query(`INSERT INTO job_events(id, job_id, at, actor_id, from_status, to_status, note) VALUES ($1,$2,$3,$4,$5,'ready_for_pickup','Checks complete')`, [
      id(),
      str(job.id),
      at,
      actor.id,
      str(job.status),
    ]);
    return { status: "ready_for_pickup" as const, jobId: str(job.id), number: str(job.number), brand: str(job.brand), model: str(job.model) };
  }).then(async (result) => {
    try {
      const { scheduleUncollectedLadder } = await import("./bench-pack.js");
      await scheduleUncollectedLadder(db, result.jobId);
    } catch {
      /* ladder is best-effort */
    }
    try {
      const { ensureCollectionFollowup } = await import("./techbench-nq.js");
      await ensureCollectionFollowup(db, result.jobId);
    } catch {
      /* follow-up row is best-effort */
    }
    return result;
  });
}

export async function startTimer(db: Db, actor: Actor, jobId: string) {
  const active = await one(db, `SELECT id FROM timer_sessions WHERE technician_id = $1 AND ended_at IS NULL AND paused_at IS NULL`, [actor.id]);
  if (active) throw new HttpError(409, "Stop or pause the timer that is already running.");
  const timerId = id();
  await db.query(`INSERT INTO timer_sessions(id, job_id, technician_id, started_at) VALUES ($1,$2,$3,$4)`, [timerId, jobId, actor.id, nowIso()]);
  return { id: timerId };
}

export async function pauseTimer(db: Db, actor: Actor, timerId: string) {
  await db.query(`UPDATE timer_sessions SET paused_at = $2 WHERE id = $1 AND technician_id = $3 AND ended_at IS NULL`, [timerId, nowIso(), actor.id]);
}

export async function resumeTimer(db: Db, actor: Actor, timerId: string) {
  const active = await one(db, `SELECT id FROM timer_sessions WHERE technician_id = $1 AND ended_at IS NULL AND paused_at IS NULL`, [actor.id]);
  if (active) throw new HttpError(409, "Another timer is already running.");
  await db.query(`UPDATE timer_sessions SET paused_at = NULL WHERE id = $1 AND technician_id = $2`, [timerId, actor.id]);
}

export async function stopTimer(db: Db, actor: Actor, timerId: string) {
  await db.query(`UPDATE timer_sessions SET ended_at = $2, paused_at = NULL WHERE id = $1 AND technician_id = $3 AND ended_at IS NULL`, [
    timerId,
    nowIso(),
    actor.id,
  ]);
}

export async function correctTimer(db: Db, actor: Actor, timerId: string, startedAt: string, endedAt: string, reason: string) {
  assertCan(actor, "timer.correct");
  const row = await one(db, `SELECT * FROM timer_sessions WHERE id = $1`, [timerId]);
  if (!row) throw new HttpError(404, "Timer not found.");
  if (!reason.trim()) throw new HttpError(400, "Enter why the time is being corrected.");
  await db.query(`UPDATE timer_sessions SET started_at = $2, ended_at = $3, paused_at = NULL WHERE id = $1`, [timerId, startedAt, endedAt]);
  await db.query(`INSERT INTO timer_corrections(id, session_id, actor_id, reason, before_json, after_json, at) VALUES ($1,$2,$3,$4,$5,$6,$7)`, [
    id(),
    timerId,
    actor.id,
    reason.trim(),
    JSON.stringify(row),
    JSON.stringify({ startedAt, endedAt }),
    nowIso(),
  ]);
}

export async function handover(db: Db, actor: Actor, jobId: string, input: { collectorName: string; accessories: string; discrepancies: string; balanceAcknowledged: boolean }) {
  assertCan(actor, "handover.record");
  return db.tx(async (tx) => {
    const job = await lockJob(tx, jobId);
    if (str(job.status) !== "ready_for_pickup") throw new HttpError(409, "The device is not ready for pickup.");
    const exception = job.ready_exception ? str(job.ready_exception) : "";
    if (!exception) {
      const items = await many(tx, `SELECT * FROM checklist_items WHERE job_id = $1 AND phase = 'post'`, [str(job.id)]);
      const { assertPostQcAllowsProgress } = await import("./qc-gate.js");
      assertPostQcAllowsProgress(items, undefined, actor, "collected");
    }
    const { jobMoney } = await import("./readmodel.js");
    const finance = await jobMoney(tx, job);
    const due = finance.money.repairDueCents + finance.money.diagnosticDueCents;
    if (due > 0 && input.balanceAcknowledged !== true) {
      throw new HttpError(409, "The balance is still due. Record the payment, or acknowledge the balance, before handover.");
    }
    if (due > 0 && input.balanceAcknowledged === true && !permits(actor, "payments.take")) {
      throw new HttpError(403, "Releasing with a balance owing needs counter or manager approval.");
    }
    if (!input.collectorName.trim()) throw new HttpError(400, "Enter who collected the device.");
    const at = nowIso();
    await tx.query(
      `INSERT INTO handovers(id, job_id, collector_name, staff_user_id, accessories, discrepancies, balance_cents, balance_acknowledged, at)
       VALUES ($1,$2,$3,$4,$5,$6,$7,$8,$9)`,
      [id(), str(job.id), input.collectorName.trim(), actor.id, input.accessories, input.discrepancies, due, input.balanceAcknowledged ? 1 : 0, at],
    );
    await tx.query(`INSERT INTO tray_moves(id, job_id, at, actor_id, from_location, to_location, note) VALUES ($1,$2,$3,$4,$5,NULL,'Cleared at handover')`, [
      id(),
      str(job.id),
      at,
      actor.id,
      job.tray ? str(job.tray) : null,
    ]);
    const today = brisbaneToday();
    await tx.query(
      `UPDATE jobs SET status = 'collected', tray = NULL, next_action = $2, updated_at = $3,
         warranty_starts_on = COALESCE(warranty_starts_on, $4),
         warranty_days = CASE WHEN COALESCE(warranty_days, 0) = 0 THEN 90 ELSE warranty_days END
       WHERE id = $1`,
      [str(job.id), suggestedNextAction("collected"), at, today],
    );
    await releaseReservations(tx, str(job.id), actor.id);
    await tx.query(`INSERT INTO job_events(id, job_id, at, actor_id, from_status, to_status, note) VALUES ($1,$2,$3,$4,'ready_for_pickup','collected','Handed over')`, [
      id(),
      str(job.id),
      at,
      actor.id,
    ]);
    return { status: "collected", tray: null };
  });
}

export async function benchReport(db: Db, jobId: string) {
  const sessions = await many(db, `SELECT * FROM timer_sessions WHERE job_id = $1`, [jobId]);
  const mapped = sessions.map((row) => ({
    id: str(row.id),
    technicianId: str(row.technician_id),
    jobId,
    startedAt: str(row.started_at),
    pausedAt: row.paused_at ? str(row.paused_at) : null,
    endedAt: row.ended_at ? str(row.ended_at) : null,
  }));
  return benchSeconds(mapped, jobId, nowIso());
}

export async function recordQld(db: Db, actor: Actor, jobId: string, input: { kind: string; onDate?: string; note?: string }) {
  assertCan(actor, "reports.view");
  if (input.kind === "dispose" || input.kind === "surrender") {
    throw new HttpError(409, input.kind === "surrender" ? voluntarySurrenderAllowed().reason : disposalAllowed().reason);
  }
  const found = await one(db, `SELECT id FROM jobs WHERE id = $1 OR number = $1`, [jobId]);
  if (!found) throw new HttpError(404, "Job not found.");
  const resolvedId = str(found.id);
  return db.tx(async (tx) => {
    let row = await one(tx, `SELECT * FROM qld_cases WHERE job_id = $1`, [resolvedId]);
    if (!row) {
      const caseId = id();
      await tx.query(`INSERT INTO qld_cases(id, job_id) VALUES ($1,$2)`, [caseId, resolvedId]);
      row = { id: caseId, job_id: resolvedId };
    }
    if (input.kind === "ready") await tx.query(`UPDATE qld_cases SET ready_on = $2 WHERE id = $1`, [str(row.id), input.onDate]);
    if (input.kind === "formal_notice") await tx.query(`UPDATE qld_cases SET formal_notice_on = $2 WHERE id = $1`, [str(row.id), input.onDate]);
    if (input.kind === "dispute") await tx.query(`UPDATE qld_cases SET dispute = 1, evidence_incomplete = 1 WHERE id = $1`, [str(row.id)]);
    if (input.kind === "competing_claim") await tx.query(`UPDATE qld_cases SET competing_claim = 1 WHERE id = $1`, [str(row.id)]);
    await tx.query(`INSERT INTO qld_events(id, case_id, kind, on_date, note, at, actor_id) VALUES ($1,$2,$3,$4,$5,$6,$7)`, [
      id(),
      str(row.id),
      input.kind,
      input.onDate ?? null,
      input.note ?? "",
      nowIso(),
      actor.id,
    ]);
    if (input.kind === "formal_notice" && input.onDate) {
      const reviewOn = sixMonthReviewDate(input.onDate);
      if (reviewTaskDue(brisbaneToday(), input.onDate)) {
        await tx.query(`INSERT INTO qld_tasks(id, job_id, review_on, created_at) VALUES ($1,$2,$3,$4) ON CONFLICT (job_id, review_on) DO NOTHING`, [
          id(),
          resolvedId,
          reviewOn,
          nowIso(),
        ]);
      }
    }
    return { ok: true };
  });
}

export async function refreshQldTasks(db: Db) {
  const cases = await many(db, `SELECT * FROM qld_cases WHERE formal_notice_on IS NOT NULL`);
  const today = brisbaneToday();
  for (const row of cases) {
    if (!reviewTaskDue(today, str(row.formal_notice_on))) continue;
    await db.query(`INSERT INTO qld_tasks(id, job_id, review_on, created_at) VALUES ($1,$2,$3,$4) ON CONFLICT (job_id, review_on) DO NOTHING`, [
      id(),
      str(row.job_id),
      sixMonthReviewDate(str(row.formal_notice_on)),
      nowIso(),
    ]);
  }
}

export async function profitReport(db: Db, from: string, to: string) {
  const jobs = await many(
    db,
    `SELECT j.* FROM jobs j WHERE j.created_at >= $1 AND j.created_at < $2`,
    [from, to],
  );
  const { jobMoney } = await import("./readmodel.js");
  let revenue = 0;
  let partCost = 0;
  let estimated = 0;
  let actual = 0;
  const rows = [];
  for (const job of jobs) {
    const finance = await jobMoney(db, job);
    if (!finance.repairApproved && !finance.repairDeclined) continue;
    const fitted = await many(db, `SELECT r.qty, l.cost_cents FROM reservations r JOIN quote_lines l ON l.part_id = r.part_id JOIN quotes q ON q.id = l.quote_id AND q.job_id = r.job_id AND q.status = 'approved' WHERE r.job_id = $1 AND r.status = 'fitted'`, [str(job.id)]);
    const cost = fitted.reduce((sum, row) => sum + num(row.qty) * num(row.cost_cents), 0);
    const seconds = await benchReport(db, str(job.id));
    revenue += finance.money.revenueCents;
    partCost += cost;
    estimated += num(job.estimate_minutes) * 60;
    actual += seconds;
    rows.push({
      jobNumber: str(job.number),
      revenueCents: finance.money.revenueCents,
      partCostCents: cost,
      grossProfitCents: finance.money.revenueCents - cost,
      estimatedSeconds: num(job.estimate_minutes) * 60,
      actualSeconds: seconds,
    });
  }
  const expenses = await many(db, `SELECT * FROM expenses WHERE spent_on >= $1 AND spent_on < $2 ORDER BY spent_on`, [from.slice(0, 10), to.slice(0, 10)]);
  return {
    revenueCents: revenue,
    partCostCents: partCost,
    grossProfitCents: revenue - partCost,
    estimatedSeconds: estimated,
    actualSeconds: actual,
    jobs: rows,
    expenses,
    labourTreatment:
      "Labour is included in job revenue and is not deducted as a cost. Gross profit is job revenue minus the supplier cost of parts actually fitted. Bench time is reported beside the result and is not subtracted. Business expenses are listed separately and are not included in job gross profit. A diagnostic fee is revenue only when the repair is declined. When the repair goes ahead, amounts already paid for diagnosis are payments toward that repair, not a second sale.",
  };
}

export async function createBackup(db: Db, actor: Actor, dir: string) {
  assertCan(actor, "backup.manage");
  const tables = [
    "users", "customers", "jobs", "job_events", "job_notes", "quotes", "quote_lines", "invoices", "invoice_lines", "payments", "refunds", "parts", "reservations", "signatures", "terms_versions", "handovers",
  ];
  const dump: Record<string, unknown[]> = {};
  for (const table of tables) dump[table] = await many(db, `SELECT * FROM ${table}`);
  const body = JSON.stringify(dump);
  const fileId = id();
  const { mkdir, writeFile } = await import("node:fs/promises");
  await mkdir(dir, { recursive: true });
  const path = `${dir}/${fileId}.json`;
  await writeFile(path, body);
  await db.query(`INSERT INTO backups(id, created_at, actor_id, bytes, sha256, path) VALUES ($1,$2,$3,$4,$5,$6)`, [
    fileId,
    nowIso(),
    actor.id,
    Buffer.byteLength(body),
    sha256(body),
    path,
  ]);
  return { id: fileId, sha256: sha256(body), bytes: Buffer.byteLength(body) };
}

export async function restoreTest(db: Db, actor: Actor, backupId: string) {
  assertCan(actor, "backup.manage");
  const backup = await one(db, `SELECT * FROM backups WHERE id = $1`, [backupId]);
  if (!backup) throw new HttpError(404, "Backup not found.");
  const { readFile } = await import("node:fs/promises");
  const body = await readFile(str(backup.path), "utf8");
  if (sha256(body) !== str(backup.sha256)) throw new HttpError(409, "The backup file does not match its checksum.");
  const dump = JSON.parse(body) as Record<string, Record<string, unknown>[]>;
  const { openMemory } = await import("./db.js");
  const copy = await openMemory();
  for (const [table, rows] of Object.entries(dump)) {
    if (!/^[a-z_]+$/.test(table)) continue;
    for (const row of rows) {
      const keys = Object.keys(row).filter((key) => /^[a-z0-9_]+$/.test(key));
      const placeholders = keys.map((_, index) => `$${index + 1}`).join(",");
      try {
        await copy.query(`INSERT INTO ${table} (${keys.join(",")}) VALUES (${placeholders})`, keys.map((key) => row[key]));
      } catch (error) {
        const preview = table === "signatures" ? { keys, image: row.image_base64 == null ? null : String(row.image_base64).slice(0, 24) } : { keys };
        throw new HttpError(500, `Restore of ${table} failed: ${error instanceof Error ? error.message : String(error)} ${JSON.stringify(preview)}`);
      }
    }
  }
  const jobs = await one<{ n: number }>(copy, `SELECT COUNT(*)::int AS n FROM jobs`);
  const source = await one<{ n: number }>(db, `SELECT COUNT(*)::int AS n FROM jobs`);
  return { ok: num(jobs?.n) === num(source?.n), jobs: num(jobs?.n) };
}

export async function scheduleFor(db: Db, day: string) {
  const start = new Date(`${day}T00:00:00+10:00`).toISOString();
  const end = new Date(new Date(`${day}T00:00:00+10:00`).getTime() + 86400000).toISOString();
  const appointments = await many(
    db,
    `SELECT * FROM appointments WHERE status = 'booked' AND starts_at >= $1 AND starts_at < $2 ORDER BY starts_at`,
    [start, end],
  );
  const jobs = await many(
    db,
    `SELECT id, number, brand, model, fault, estimate_minutes, status, appointment_id, created_at FROM jobs
     WHERE appointment_id IS NULL AND created_at >= $1 AND created_at < $2 AND status NOT IN ('cancelled') ORDER BY created_at`,
    [start, end],
  );
  const appointmentMinutes = appointments.reduce((sum, row) => sum + num(row.duration_minutes), 0);
  const walkInMinutes = jobs.reduce((sum, row) => sum + (num(row.estimate_minutes) || 30), 0);
  return { appointments, walkIns: jobs, workloadMinutes: appointmentMinutes + walkInMinutes };
}

export { BRIEFS };
