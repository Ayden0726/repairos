import cors from "@fastify/cors";
import multipart from "@fastify/multipart";
import fastifyStatic from "@fastify/static";
import { createHmac, timingSafeEqual } from "node:crypto";
import { access, mkdir, writeFile, readFile } from "node:fs/promises";
import path from "node:path";
import { fileURLToPath } from "node:url";
import {
  DATA_LOSS_NOTICE,
  JOB_PRIORITY_LABEL,
  JOB_STATUS_LABEL,
  REFURBISHED_GOODS_NOTICE,
  can,
  formatAud,
  isJobBarcode,
  jobBarcodePayload,
  delegatablePermissions,
  permissionsForRole,
  ROLE_SUMMARY,
  suggestedNextAction,
  type JobPriority,
  type JobStatus,
  type Role,
} from "@workshop/domain";
import Fastify, { type FastifyReply, type FastifyRequest } from "fastify";
import QRCode from "qrcode";
import { z } from "zod";
import {
  actorFromToken,
  addDiscount,
  addNote,
  adjustStock,
  applyWebhook,
  approveQuote,
  benchReport,
  buildJobWorkflow,
  cancelCheckout,
  changeStatus,
  captureJobSignature,
  completeSandboxSignature,
  confirmSandboxCheckout,
  consumeSigningLink,
  convertAppointment,
  createAppointment,
  createBackup,
  createCustomer,
  createJob,
  createSupplierOrder,
  createTerminalCheckout,
  createUser,
  setUserRole,
  declineQuote,
  deliverTerms,
  fitPart,
  handover,
  issueQuote,
  issueStoreCredit,
  listStaffForLogin,
  liveTerminalEnabled,
  login,
  loginWithPin,
  logout,
  manualPayment,
  setOwnPin,
  changeOwnPassword,
  markReady,
  moveTray,
  openSigningLink,
  pauseTimer,
  posPay,
  posScan,
  profitReport,
  publishTerms,
  receiveSupplier,
  recheckPayment,
  recordCheck,
  recordQld,
  redeemStoreCredit,
  refreshQldTasks,
  refundPayment,
  removeQuoteLine,
  resetPassword,
  restoreTest,
  resumeTimer,
  saveDraftTerms,
  scanQuotePart,
  setQuoteLineQty,
  scheduleFor,
  searchCustomers,
  sendJobSms,
  setRefurbishedPractice,
  setUserActive,
  setupOwner,
  squareLiveConfigured,
  startTerminalSignature,
  startTimer,
  stopTimer,
  correctTimer,
  takeDiagnostic,
  updateDiagnostic,
  updatePricing,
  type DocKind,
} from "./commands.js";
import type { Db } from "./db.js";
import { customerPage } from "./public-page.js";
import { LABEL_JOB, LABEL_REFURB, LABEL_TEST, documentPdf, labelPdf } from "./pdf.js";
import { jobBundle, linesFor, pricePart, type PartRow } from "./readmodel.js";
import { allocateSkuFromName } from "./sku-from-name.js";
import {
  connectPortalHtml,
  discoveryPayload,
  eraseServer,
  ensurePairingCode,
  ownerIdFromBearer,
  regeneratePairingCode,
} from "./pairing.js";
import { APP_VERSION, versionLabel, versionPayload } from "./version.js";
import {
  cashUp,
  createTradeIn,
  createWalkIn,
  createWarrantyFromJob,
  deadStock,
  deletePreset,
  dismissWalkIn,
  getWalkIn,
  importPartsCsv,
  listNotifications,
  listPresets,
  listQuotesDeck,
  duplicateQuote,
  listTradeIns,
  listWalkIns,
  markWalkInConverted,
  pushNotification,
  setPartsEta,
  snapshotInbox,
  techThroughput,
  trayMap,
  uncollectedCalendar,
  upsertPreset,
  waitingBoard,
  waitingBoardHtml,
  waitingBoardPairHtml,
} from "./shop-features.js";
import {
  BOARD_COOKIE,
  boardSessionFromCookie,
  claimBoardDisplay,
  listBoardDisplays,
  pairBoardDisplay,
  revokeBoardDisplay,
} from "./board-pairing.js";
import {
  accountingExport,
  assignJob,
  boardPublicPayload,
  dayAgenda,
  experienceBrief,
  getBoardQuietHours,
  getFaultChips,
  findDuplicateCustomers,
  listAppointments,
  mergeCustomers,
  publicWaitPage,
  reopenWarrantyJob,
  requestPartReorder,
  saveBoardQuietHours,
  saveFaultChips,
  takeDeposit,
  techWorkload,
} from "./experience.js";
import {
  addChecklistItem,
  applyStocktake,
  convertQuoteToTicket,
  createSoftQuote,
  getActiveStocktake,
  homeDashboard,
  inventoryBrowse,
  homeWeekCalendar,
  listChecklistTemplates,
  listSuppliers,
  photoPrompts,
  recordStocktakeCount,
  saveChecklistTemplates,
  saveSupplier,
  seedJobChecklist,
  startStocktake,
} from "./counter-hub.js";
import { getDeviceCatalog } from "./device-catalog.js";
import {
  calculateQuickQuote,
  getRepairCatalogue,
  quoteDeckStats,
  quotePreview,
  saveLabourOverride,
  savePartQuality,
  saveRepairService,
} from "./quote-system.js";
import {
  createPublicEnquiry,
  deleteQuoteOption,
  getEmailTemplates,
  getQuoteDocumentSettings,
  listBundles,
  listPrintHistory,
  listPublicEnquiries,
  listQuoteOptions,
  quoteAnalytics,
  quoteAnalyticsCsv,
  quotePaymentSummary,
  recordQuoteAcceptance,
  saveBundle,
  saveEmailTemplates,
  saveQuoteDocumentSettings,
  saveQuoteOption,
  seedQuoteOptionsFromCatalogue,
  selectQuoteOption,
  sendQuoteEmail,
} from "./quote-complete.js";
import {
  addLostFoundNote,
  applyQuoteTemplate,
  cashUpCount,
  customerHistory,
  listQuoteTemplates,
  lostAndFound,
  pickupDeskLookup,
  pickupQueue,
  promiseNudges,
  recordPickupContact,
  runCheckInPack,
  saveQuoteTemplates,
  setBenchSticky,
  setJobWarrantyDays,
  warrantyForJob,
} from "./shop-desk.js";
import {
  ackHandoffNote,
  convertTradeInToPart,
  createHandoffNote,
  ensureBenchPackDefaults,
  listCounterScripts,
  listExpressLanes,
  listHandoffNotes,
  listReferralSources,
  listShopSites,
  multiShopDaySheet,
  partsEtaBoard,
  photoCompare,
  referralReport,
  runUncollectedStep,
  saveCounterScripts,
  saveShopSites,
  setStorageFee,
  uncollectedLadder,
} from "./bench-pack.js";
import {
  assignUserShop,
  commissionReport,
  createCustomerPortal,
  createPartRma,
  downloadBackup,
  ensureOpsCompleteDefaults,
  getBackupSchedule,
  getLadderAuto,
  getTour,
  listBackups,
  listPartRmas,
  partsExpectedDigest,
  portalApprove,
  portalDecline,
  portalDeposit,
  confirmPendingDeposit,
  portalPageHtml,
  portalSnapshot,
  recentJobSms,
  resolvePartRma,
  runDueLadderAutos,
  runScheduledBackup,
  seedDemoShop,
  setBackupSchedule,
  setJobLadderOptOut,
  setLadderAuto,
  setPartShop,
  setUserCommission,
  shopStockSummary,
  smsHealth,
  startOpsTimers,
  supplierPoPdf,
  weeklyRevenueReport,
} from "./ops-complete.js";
import {
  clearCustomerDisplayForJob,
  consumeCustomerDisplay,
  createCustomerDisplay,
  displayPageHtml,
  displaySnapshot,
} from "./customer-display.js";
import {
  integrationsPublicStatus,
  lookupImei,
  updateImeiIntegration,
  updateSmsIntegration,
} from "./integrations.js";
import {
  pairSquareTerminal,
  recordTerminalTested,
  refreshSquarePairing,
  squarePublicStatus,
  updateSquareCredentials,
  verifySquareAccount,
} from "./square.js";
import {
  cashDrift,
  clearPendingPrints,
  completeShift,
  createStatusLink,
  enqueuePrint,
  enrichJobMoney,
  ensureStandoutDefaults,
  exportFailover,
  getHandoverScript,
  getKnowledge,
  getSmsTemplates,
  exportHealthDiagnostics,
  healthDetail,
  latestShift,
  listPrintQueue,
  lookupIntake,
  markPrint,
  partConflicts,
  promiseLoad,
  publicAttachmentMeta,
  reissueQuote,
  saveKnowledge,
  saveSmsTemplates,
  shiftChecklist,
  statusPageHtml,
  statusSnapshot,
  whosNext,
} from "./standout-features.js";
import { redactInventoryCosts } from "./inventory-costs.js";
import { permits, DEFAULT_DIAGNOSTIC,
  DEFAULT_NOTICES,
  DEFAULT_PRICING,
  DEFAULT_RETENTION,
  DEFAULT_SHOP,
  DEFAULT_SQUARE,
  HttpError,
  audit,
  brisbaneToday,
  id,
  many,
  nowIso,
  num,
  one,
  parseListPagination,
  putSetting,
  rejectInsecureOwnerPassword,
  setting,
  str,
  type Actor, } from "./util.js";

const PNG = /^data:image\/png;base64,[A-Za-z0-9+/=]+$/;

export async function createApp(incomingDb: Db, options: { dataDir: string } = { dataDir: "./data" }) {
  const {
    installTrainingIsolation,
    isolationForDb,
    runWithTrainingRequestContext,
    bindTrainingEmployee,
  } = await import("./training-isolation.js");
  const db = await installTrainingIsolation(incomingDb, options.dataDir);
  await ensureStandoutDefaults(db);
  await ensureBenchPackDefaults(db);
  await ensureOpsCompleteDefaults(db);
  const app = Fastify({ logger: false });
  app.addContentTypeParser("application/x-www-form-urlencoded", { parseAs: "string" }, (_request, body, done) => {
    done(null, typeof body === "string" ? body : body.toString("utf8"));
  });
  app.removeContentTypeParser("application/json");
  app.addContentTypeParser("application/json", { parseAs: "string" }, (request, body, done) => {
    try {
      const text = typeof body === "string" ? body : body.toString("utf8");
      (request as FastifyRequest & { rawBody?: string }).rawBody = text;
      done(null, text ? JSON.parse(text) : {});
    } catch {
      done(new HttpError(400, "The request was not valid JSON."), undefined);
    }
  });
  await app.register(cors, {
    origin: (origin, callback) => {
      if (!origin || /^http:\/\/(127\.0\.0\.1|localhost):4782$/.test(origin)) callback(null, true);
      else callback(null, false);
    },
    allowedHeaders: ["authorization", "content-type", "idempotency-key"],
  });
  await app.register(multipart, { limits: { fileSize: 8 * 1024 * 1024 } });

  const webRoot = process.env.WEB_ROOT
    ? path.resolve(process.env.WEB_ROOT)
    : path.resolve(path.dirname(fileURLToPath(import.meta.url)), "../../desktop/dist");
  let staffUi = false;
  try {
    await access(path.join(webRoot, "index.html"));
    staffUi = true;
  } catch {
    staffUi = false;
  }
  if (staffUi) {
    await app.register(fastifyStatic, { root: webRoot, wildcard: false });
  }

  app.setErrorHandler((error, _request, reply) => {
    if (error instanceof HttpError) {
      return reply.code(error.status).send({ error: error.message, ...error.details });
    }
    if (error instanceof z.ZodError) return reply.code(400).send({ error: error.issues[0]?.message ?? "Check the form." });
    console.error(error);
    return reply.code(500).send({ error: "Something went wrong." });
  });

  app.addHook("onRequest", (request, reply, done) => {
    // Establish ALS synchronously so the rest of this request stays inside the store.
    runWithTrainingRequestContext(isolationForDb(db), () => {
      const host = (request.headers.host ?? "").split(":")[0];
      const publicHost = process.env.CUSTOMER_HOST;
      if (publicHost && host === publicHost) {
        const url = request.url.split("?")[0] ?? "";
        const allowed =
          url.startsWith("/c/") ||
          url.startsWith("/s/") ||
          url.startsWith("/consent/") ||
          url.startsWith("/p/") ||
          url.startsWith("/d/") ||
          url.startsWith("/api/public/consent/") ||
          url.startsWith("/api/public-attachments/") ||
          url === "/api/webhooks/square" ||
          url === "/api/discovery" ||
          url === "/connect" ||
          url === "/health" ||
          url === "/board" ||
          url.startsWith("/w/") ||
          url === "/api/board/session";
        if (!allowed) {
          reply.code(404).send({ error: "Not found." });
          done();
          return;
        }
      }
      done();
    });
  });

  function escapeHtml(value: string): string {
    return str(value)
      .replace(/&/g, "&amp;")
      .replace(/</g, "&lt;")
      .replace(/>/g, "&gt;")
      .replace(/"/g, "&quot;")
      .replace(/'/g, "&#39;");
  }

  function cookieValue(header: string | string[] | undefined, name: string): string | undefined {
    const raw = Array.isArray(header) ? header.join(";") : header;
    if (!raw) return undefined;
    for (const part of raw.split(";")) {
      const trimmed = part.trim();
      const eq = trimmed.indexOf("=");
      if (eq < 0) continue;
      if (trimmed.slice(0, eq) === name) return decodeURIComponent(trimmed.slice(eq + 1));
    }
    return undefined;
  }

  async function actor(request: FastifyRequest): Promise<Actor> {
    const header = request.headers.authorization;
    const token = header?.startsWith("Bearer ") ? header.slice(7) : undefined;
    const user = await actorFromToken(db, token);
    if (!user) throw new HttpError(401, "Sign in again.");
    // Bind this request to the employee so training DB routing stays per-session.
    bindTrainingEmployee(user.id);
    const pathOnly = (request.url || "").split("?")[0] || "";
    const setupAllowlist = new Set([
      "/api/auth/me",
      "/api/auth/complete-setup",
      "/api/auth/logout",
      "/api/auth/mfa/verify",
    ]);
    if (!setupAllowlist.has(pathOnly)) {
      const row = await one<{ must_change_password?: unknown }>(
        db,
        `SELECT must_change_password FROM users WHERE id = $1`,
        [user.id],
      );
      if (num(row?.must_change_password) === 1) {
        throw new HttpError(403, "Complete password setup before continuing.", { requiresSetup: true });
      }
    }
    return user;
  }

  function keyOf(request: FastifyRequest) {
    const value = request.headers["idempotency-key"];
    return Array.isArray(value) ? value[0] : value;
  }

  app.get("/health", async () => {
    const shop = await setting(db, "shop", DEFAULT_SHOP);
    const owner = await one(db, `SELECT id FROM users WHERE role = 'owner' LIMIT 1`);
    const pairingCode = await ensurePairingCode(db);
    let databaseOk = true;
    try {
      await one(db, `SELECT 1 AS ok`);
    } catch {
      databaseOk = false;
    }
    return {
      ok: databaseOk,
      time: nowIso(),
      zone: "Australia/Brisbane",
      service: "workshop-os",
      product: APP_VERSION.product,
      version: APP_VERSION.version,
      codename: APP_VERSION.codename,
      versionLabel: versionLabel(),
      apiCompatibility: APP_VERSION.apiCompatibility,
      buildCommit: process.env.WORKSHOPOS_GIT_SHA || process.env.GIT_COMMIT || null,
      discoveryPort: Number(process.env.DISCOVERY_PORT ?? 4782),
      shopName: (shop.name || "").trim() || "Workshop",
      pairingCode,
      setupNeeded: !owner,
      databaseOk,
      port: Number(process.env.PORT ?? 4781),
      features: { erase: true, pairing: true, discovery: true },
      connectUrl: `http://127.0.0.1:${Number(process.env.PORT ?? 4781)}/connect`,
    };
  });

  app.get("/api/version", async () => ({
    ...versionPayload(),
  }));

  app.get("/api/client-update", async (request) => {
    const q = request.query as { clientVersion?: string };
    const floor = await import("./shop-floor-pack.js");
    return floor.clientUpdateStatus(db, q.clientVersion);
  });

  app.get("/api/shop-floor/settings", async (request) => {
    await actor(request);
    const floor = await import("./shop-floor-pack.js");
    return floor.getShopFloorSettings(db);
  });

  app.put("/api/shop-floor/settings", async (request) => {
    const user = await actor(request);
    const floor = await import("./shop-floor-pack.js");
    const body = floor.shopFloorSettingsZod.parse(request.body ?? {});
    return floor.saveShopFloorSettings(db, user, body);
  });

  app.post("/api/collection/auto-nudge", async (request) => {
    const user = await actor(request);
    if (user.role !== "owner" && user.role !== "admin") {
      throw new HttpError(403, "Only owner or admin can run collection nudges.");
    }
    const floor = await import("./shop-floor-pack.js");
    return floor.runCollectionAutoNudges(db, user);
  });

  app.get("/api/refurb/ageing", async (request) => {
    const user = await actor(request);
    const floor = await import("./shop-floor-pack.js");
    return floor.refurbAgeingReport(db, user);
  });

  app.post("/api/refurbished/:id/price-drop", async (request) => {
    const user = await actor(request);
    const floor = await import("./shop-floor-pack.js");
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z.object({ listCents: z.number().int().nonnegative(), reason: z.string().nullish() }).parse(request.body ?? {});
    return floor.dropRefurbListPrice(db, user, params.id, { listCents: body.listCents, reason: body.reason ?? undefined });
  });

  app.get("/api/supplier-orders/board", async (request) => {
    await actor(request);
    const floor = await import("./shop-floor-pack.js");
    return floor.supplierOrdersBoard(db);
  });

  app.post("/api/jobs/:id/family-visit", async (request) => {
    const user = await actor(request);
    const floor = await import("./shop-floor-pack.js");
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z.object({ visitId: z.string().nullish(), label: z.string().nullish(), customerId: z.string() }).parse(request.body ?? {});
    return floor.createOrAttachFamilyVisit(db, user, {
      jobId: params.id,
      customerId: body.customerId,
      visitId: body.visitId ?? undefined,
      label: body.label ?? undefined,
    });
  });

  app.get("/api/jobs/:id/family-visit", async (request) => {
    await actor(request);
    const floor = await import("./shop-floor-pack.js");
    const params = z.object({ id: z.string() }).parse(request.params);
    return (await floor.familyVisitForJob(db, params.id)) ?? { id: null, jobs: [] };
  });

  app.get("/api/family-visits/:id", async (request) => {
    await actor(request);
    const floor = await import("./shop-floor-pack.js");
    const params = z.object({ id: z.string() }).parse(request.params);
    return floor.familyVisitDetail(db, params.id);
  });

  app.post("/api/tray-audits", async (request) => {
    const user = await actor(request);
    const pack = await import("./counter-pack.js");
    return pack.startTrayAudit(db, user);
  });
  app.get("/api/tray-audits/latest", async (request) => {
    await actor(request);
    const pack = await import("./counter-pack.js");
    return pack.latestTrayAudit(db);
  });
  app.post("/api/tray-audits/:id/scan", async (request) => {
    const user = await actor(request);
    const pack = await import("./counter-pack.js");
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z.object({ tray: z.string().nullish(), jobNumber: z.string().nullish() }).parse(request.body ?? {});
    return pack.scanTrayAudit(db, user, params.id, {
      tray: body.tray ?? undefined,
      jobNumber: body.jobNumber ?? undefined,
    });
  });
  app.post("/api/tray-audits/:id/finish", async (request) => {
    const user = await actor(request);
    const pack = await import("./counter-pack.js");
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z.object({ note: z.string().nullish() }).parse(request.body ?? {});
    return pack.finishTrayAudit(db, user, params.id, body.note ?? undefined);
  });

  app.get("/api/customers/:id/loyalty", async (request) => {
    await actor(request);
    const pack = await import("./counter-pack.js");
    const params = z.object({ id: z.string() }).parse(request.params);
    return pack.customerLoyalty(db, params.id);
  });
  app.post("/api/customers/:id/loyalty", async (request) => {
    const user = await actor(request);
    const pack = await import("./counter-pack.js");
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z.object({ points: z.number().int(), note: z.string().nullish(), kind: z.string().nullish() }).parse(request.body ?? {});
    return pack.adjustLoyalty(db, user, params.id, {
      points: body.points,
      note: body.note ?? undefined,
      kind: body.kind ?? undefined,
    });
  });
  app.post("/api/customers/:id/loyalty/convert", async (request) => {
    const user = await actor(request);
    const pack = await import("./counter-pack.js");
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z.object({ points: z.number().int().positive() }).parse(request.body ?? {});
    return pack.convertLoyaltyToCredit(db, user, params.id, body.points);
  });

  app.get("/api/roster", async (request) => {
    await actor(request);
    const pack = await import("./counter-pack.js");
    const q = z.object({ day: z.string().optional() }).parse(request.query);
    return pack.getRoster(db, q.day);
  });
  app.put("/api/roster", async (request) => {
    const user = await actor(request);
    const pack = await import("./counter-pack.js");
    const body = z
      .object({
        day: z.string().optional(),
        userId: z.string(),
        station: z.enum(["counter", "bench", "off", "owner"]),
        note: z.string().nullish(),
      })
      .parse(request.body ?? {});
    return pack.setRosterEntry(db, user, {
      day: body.day,
      userId: body.userId,
      station: body.station,
      note: body.note ?? undefined,
    });
  });

  app.post("/api/refurbished/:id/marketplace-draft", async (request) => {
    const user = await actor(request);
    const pack = await import("./counter-pack.js");
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z.object({ channel: z.enum(["ebay", "facebook"]).default("facebook") }).parse(request.body ?? {});
    return pack.marketplaceDraft(db, user, params.id, body.channel);
  });

  app.post("/api/supplier-orders/:id/batch-labels", async (request) => {
    const user = await actor(request);
    const pack = await import("./counter-pack.js");
    const params = z.object({ id: z.string() }).parse(request.params);
    return pack.enqueuePoPartLabels(db, user, params.id);
  });

  app.post("/api/quotes/expiry-chase", async (request) => {
    const user = await actor(request);
    if (user.role !== "owner" && user.role !== "admin") {
      throw new HttpError(403, "Only owner or admin can run quote chase.");
    }
    const pack = await import("./counter-pack.js");
    return pack.runQuoteExpiryChase(db, user);
  });

  app.post("/api/buyback/quote", async (request) => {
    const user = await actor(request);
    const pack = await import("./counter-pack.js");
    const body = z
      .object({
        brand: z.string().min(1),
        model: z.string().min(1),
        storage: z.string().nullish(),
        grade: z.string().min(1),
        guideCents: z.number().int().positive(),
        imei: z.string().nullish(),
        customerId: z.string().nullish(),
        customerName: z.string().nullish(),
        customerPhone: z.string().nullish(),
        notes: z.string().nullish(),
        createTradeIn: z.boolean().optional(),
      })
      .parse(request.body ?? {});
    return pack.buybackQuote(db, user, {
      brand: body.brand,
      model: body.model,
      storage: body.storage ?? undefined,
      grade: body.grade,
      guideCents: body.guideCents,
      imei: body.imei ?? undefined,
      customerId: body.customerId ?? undefined,
      customerName: body.customerName ?? undefined,
      customerPhone: body.customerPhone ?? undefined,
      notes: body.notes ?? undefined,
      createTradeIn: body.createTradeIn,
    });
  });

  app.get("/api/buyback/grades", async (request) => {
    await actor(request);
    const pack = await import("./counter-pack.js");
    const settings = await pack.getCounterPackSettings(db);
    return { grades: settings.buybackGrades };
  });

  app.get("/api/discovery", async (request) => {
    const host = `${request.protocol}://${request.headers.host ?? `127.0.0.1:${process.env.PORT ?? 4781}`}`;
    return discoveryPayload(db, host);
  });

  app.get("/connect", async (request, reply) => {
    const host = `${request.protocol}://${request.headers.host ?? `127.0.0.1:${process.env.PORT ?? 4781}`}`;
    const discovery = await discoveryPayload(db, host);
    const primary = discovery.suggestedUrls[0] ?? host;
    return reply.type("text/html").send(connectPortalHtml(discovery, primary));
  });

  app.post("/api/discovery/regenerate-code", async (request) => {
    const user = await actor(request);
    if (user.role !== "owner" && !permits(user, "users.manage")) {
      throw new HttpError(403, "Only the owner or an admin can regenerate the pairing code.");
    }
    await regeneratePairingCode(db);
    const host = `${request.protocol}://${request.headers.host ?? `127.0.0.1:${process.env.PORT ?? 4781}`}`;
    return discoveryPayload(db, host);
  });

  app.get("/api/setup", async () => {
    const count = await one<{ n: number }>(db, `SELECT COUNT(*)::int AS n FROM users`);
    return { needed: num(count?.n) === 0 };
  });

  // Erase accounts from the WinUI client (local always; Postgres with owner auth or ALLOW_LOCAL_RESET=1).
  async function handleErase(request: FastifyRequest) {
    const body = z.object({ confirm: z.string().default("ERASE") }).parse(request.body ?? { confirm: "ERASE" });
    const ownerId = await ownerIdFromBearer(db, request.headers.authorization);
    return eraseServer(db, { confirm: body.confirm || "ERASE", ownerId });
  }

  app.post("/api/setup/erase", async (request) => handleErase(request));
  app.post("/api/setup/reset-local", async (request) => handleErase(request));
  app.post("/api/setup/reset", async (request) => handleErase(request));

  app.post("/api/setup", async (request) => {
    const body = z
      .object({
        name: z.string().min(1),
        email: z.string().email(),
        password: z.string().min(10),
        pin: z.string().nullish(),
        shopName: z.string().nullish(),
        shopPhone: z.string().nullish(),
      })
      .parse(request.body);
    rejectInsecureOwnerPassword(body.password);
    return setupOwner(db, body);
  });

  app.post("/api/auth/login", async (request) => {
    const body = z
      .object({
        email: z.string().optional(),
        username: z.string().optional(),
        password: z.string(),
      })
      .parse(request.body);
    const identifier = (body.email ?? body.username ?? "").trim();
    if (!identifier) throw new HttpError(400, "Enter email or username.");
    return login(db, identifier, body.password);
  });

  app.get("/api/auth/staff", async () => ({ staff: await listStaffForLogin(db) }));

  app.post("/api/auth/pin-login", async (request) => {
    const body = z.object({ userId: z.string().min(1), pin: z.string().min(4).max(6) }).parse(request.body);
    return loginWithPin(db, body.userId, body.pin);
  });

  app.post("/api/auth/mfa/verify", async (request) => {
    const body = z
      .object({
        challengeToken: z.string().min(1),
        code: z.string().min(1),
      })
      .parse(request.body);
    const mfa = await import("./mfa-optional.js");
    return mfa.verifyMfaLogin(db, body.challengeToken, body.code);
  });

  app.post("/api/auth/complete-setup", async (request) => {
    const user = await actor(request);
    const emp = await import("./employees-v3.js");
    const body = z
      .object({
        currentPassword: z.string().optional(),
        temporaryPassword: z.string().optional(),
        newPassword: z.string().min(10),
        confirmPassword: z.string().min(10),
        newPin: z.string().nullish(),
      })
      .parse(request.body);
    if (body.newPassword !== body.confirmPassword) {
      throw new HttpError(400, "New password and confirmation do not match.");
    }
    const current = body.currentPassword ?? body.temporaryPassword ?? "";
    return emp.completePasswordSetup(db, user.id, current, body.newPassword, body.newPin ?? undefined);
  });

  app.post("/api/auth/me/pin", async (request) => {
    const user = await actor(request);
    const body = z
      .object({
        pin: z.string().nullable(),
        currentPassword: z.string().optional(),
      })
      .parse(request.body ?? {});
    return setOwnPin(db, user, body.pin, body.currentPassword);
  });

  app.post("/api/auth/me/password", async (request) => {
    const user = await actor(request);
    const body = z
      .object({
        currentPassword: z.string().min(1),
        newPassword: z.string().min(10),
        confirmPassword: z.string().optional(),
      })
      .parse(request.body ?? {});
    if (body.confirmPassword != null && body.confirmPassword !== body.newPassword) {
      throw new HttpError(400, "New password and confirmation do not match.");
    }
    return changeOwnPassword(db, user, body.currentPassword, body.newPassword);
  });

  app.get("/api/auth/me/pin", async (request) => {
    const user = await actor(request);
    const row = await one<{ pin_hash: string | null }>(db, `SELECT pin_hash FROM users WHERE id = $1`, [user.id]);
    return { hasPin: Boolean(row?.pin_hash) };
  });

  app.post("/api/auth/logout", async (request, reply) => {
    const header = request.headers.authorization;
    if (header?.startsWith("Bearer ")) await logout(db, header.slice(7));
    return reply.send({ ok: true });
  });

  app.get("/api/auth/me", async (request) => {
    const user = await actor(request);
    const row = await one<{
      pin_hash: string | null;
      must_change_password?: number;
      username?: string | null;
      display_name?: string | null;
    }>(db, `SELECT pin_hash, must_change_password, username, display_name FROM users WHERE id = $1`, [user.id]);
    const displayName =
      row?.display_name != null && str(row.display_name).trim() !== "" ? str(row.display_name).trim() : user.name;
    return {
      user: {
        ...user,
        name: displayName,
        hasPin: Boolean(row?.pin_hash),
        mustChangePassword: num(row?.must_change_password) === 1,
        username: row?.username == null ? null : str(row.username),
      },
    };
  });

  app.get("/api/employees/v3", async (request) => {
    const user = await actor(request);
    const emp = await import("./employees-v3.js");
    return emp.listEmployeesV3(db, user);
  });

  app.post("/api/employees/v3", async (request) => {
    const user = await actor(request);
    const emp = await import("./employees-v3.js");
    const body = z
      .object({
        firstName: z.string().min(1),
        lastName: z.string().min(1),
        displayName: z.string().nullish(),
        username: z.string().nullish(),
        email: z.string().email(),
        phone: z.string().nullish(),
        role: z.enum(["admin", "manager", "counter", "technician", "inventory", "accounts", "trainee"]),
        employeeNumber: z.string().nullish(),
        locationIds: z.array(z.string()).nullish(),
        permissionOverrides: z.record(z.unknown()).nullish(),
        financialLimits: z.record(z.unknown()).nullish(),
        pinEnabled: z.boolean().nullish(),
        photoPath: z.string().nullish(),
      })
      .parse(request.body);
    return emp.createEmployee(db, user, {
      firstName: body.firstName,
      lastName: body.lastName,
      displayName: body.displayName ?? undefined,
      username: body.username ?? undefined,
      email: body.email,
      phone: body.phone ?? undefined,
      role: body.role,
      employeeNumber: body.employeeNumber ?? undefined,
      locationIds: body.locationIds ?? undefined,
      permissionOverrides: body.permissionOverrides ?? undefined,
      financialLimits: body.financialLimits ?? undefined,
      pinEnabled: body.pinEnabled ?? undefined,
      photoPath: body.photoPath ?? undefined,
    });
  });

  app.patch("/api/employees/v3/:id", async (request) => {
    const user = await actor(request);
    const emp = await import("./employees-v3.js");
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z
      .object({
        firstName: z.string().min(1).optional(),
        lastName: z.string().min(1).optional(),
        displayName: z.string().nullish(),
        username: z.string().nullish(),
        email: z.string().email().optional(),
        phone: z.string().nullish(),
        role: z.enum(["admin", "manager", "counter", "technician", "inventory", "accounts", "trainee"]).optional(),
        employeeNumber: z.string().nullish(),
        locationIds: z.array(z.string()).optional(),
        permissionOverrides: z.record(z.unknown()).optional(),
        financialLimits: z.record(z.unknown()).optional(),
        pinEnabled: z.boolean().optional(),
        photoPath: z.string().nullish(),
        accountStatus: z.enum(["active", "disabled", "locked"]).optional(),
      })
      .parse(request.body ?? {});
    return emp.updateEmployeeV3(db, user, params.id, {
      ...body,
      displayName: body.displayName === undefined ? undefined : body.displayName,
      username: body.username === undefined ? undefined : body.username,
      phone: body.phone === undefined ? undefined : body.phone,
      employeeNumber: body.employeeNumber === undefined ? undefined : body.employeeNumber,
      photoPath: body.photoPath === undefined ? undefined : body.photoPath,
    });
  });

  app.post("/api/employees/v3/:id/reset-password", async (request) => {
    const user = await actor(request);
    const emp = await import("./employees-v3.js");
    const params = z.object({ id: z.string() }).parse(request.params);
    return emp.resetEmployeePassword(db, user, params.id);
  });

  app.post("/api/employees/v3/:id/reset-pin", async (request) => {
    const user = await actor(request);
    const emp = await import("./employees-v3.js");
    const params = z.object({ id: z.string() }).parse(request.params);
    return emp.resetEmployeePin(db, user, params.id);
  });

  app.post("/api/employees/v3/:id/deactivate", async (request) => {
    const user = await actor(request);
    const emp = await import("./employees-v3.js");
    const params = z.object({ id: z.string() }).parse(request.params);
    return emp.deactivateEmployee(db, user, params.id);
  });

  app.post("/api/employees/v3/:id/reactivate", async (request) => {
    const user = await actor(request);
    const emp = await import("./employees-v3.js");
    const params = z.object({ id: z.string() }).parse(request.params);
    return emp.reactivateEmployee(db, user, params.id);
  });

  app.get("/api/settings", async (request) => {
    const user = await actor(request);
    const [shop, pricing, diagnostic, notices, retention, square, draft, published, presets] = await Promise.all([
      setting(db, "shop", DEFAULT_SHOP),
      setting(db, "pricing", DEFAULT_PRICING),
      setting(db, "diagnostic", DEFAULT_DIAGNOSTIC),
      setting(db, "notices", DEFAULT_NOTICES),
      setting(db, "retention", DEFAULT_RETENTION),
      setting(db, "square", DEFAULT_SQUARE),
      one(db, `SELECT id, body, status FROM terms_versions WHERE status = 'draft' ORDER BY created_at DESC LIMIT 1`),
      many(db, `SELECT id, version, body, published_at, legal_review_confirmed_at FROM terms_versions WHERE status = 'published' ORDER BY version DESC`),
      many(db, `SELECT * FROM presets ORDER BY device_model, repair_type`),
    ]);
    return {
      shop,
      pricing: permits(user, "pricing.manage") ? pricing : { defaultLabourCents: pricing.defaultLabourCents },
      diagnostic: permits(user, "pricing.manage") ? diagnostic : { feeCents: diagnostic.feeCents, policy: diagnostic.policy },
      notices: {
        refurbishedPractice: notices.refurbishedPractice,
        dataLoss: DATA_LOSS_NOTICE,
        refurbished: REFURBISHED_GOODS_NOTICE,
      },
      retention,
      square: {
        mode: (await squareLiveConfigured(db)) ? "live" : "sandbox",
        liveTerminalEnabled: await liveTerminalEnabled(db),
        accountVerifiedAt: square.accountVerifiedAt,
        terminalTestedAt: square.terminalTestedAt,
      },
      terms: { draft, published },
      presets,
      integrations: await integrationsPublicStatus(db),
      user,
    };
  });

  app.get("/api/settings/integrations", async (request) => {
    const user = await actor(request);
    if (!permits(user, "pricing.manage")) {
      throw new HttpError(403, "You do not have permission to view integrations.");
    }
    return integrationsPublicStatus(db);
  });

  app.put("/api/settings/integrations/sms", async (request) => {
    const user = await actor(request);
    const body = z
      .object({
        provider: z.enum(["generic", "twilio"]).optional(),
        apiUrl: z.string().nullish(),
        apiKey: z.string().nullish(),
        from: z.string().nullish(),
        accountSid: z.string().nullish(),
        clearKey: z.boolean().optional(),
      })
      .parse(request.body ?? {});
    return updateSmsIntegration(db, user, body);
  });

  app.put("/api/settings/integrations/imei", async (request) => {
    const user = await actor(request);
    const body = z
      .object({
        apiUrl: z.string().nullish(),
        apiKey: z.string().nullish(),
        clearKey: z.boolean().optional(),
      })
      .parse(request.body ?? {});
    return updateImeiIntegration(db, user, body);
  });

  app.post("/api/imei/lookup", async (request) => {
    const user = await actor(request);
    const body = z.object({ imei: z.string().min(8) }).parse(request.body);
    return lookupImei(db, user, body.imei);
  });

  app.put("/api/settings/pricing", async (request) => {
    const user = await actor(request);
    const body = z
      .object({
        shopMarkupBps: z.number().int(),
        defaultMarkupBps: z.number().int().optional(),
        gstRegistered: z.boolean(),
        gstRateBps: z.number().int().nonnegative(),
        defaultLabourCents: z.number().int().nonnegative(),
        discountStacking: z
          .object({
            allowPercentWithFixed: z.boolean(),
            allowPercentWithPromo: z.boolean(),
            allowFixedWithPromo: z.boolean(),
            maxDiscountLines: z.number().int().positive().max(20),
          })
          .optional(),
      })
      .parse(request.body);
    await updatePricing(db, user, body);
    return { ok: true };
  });

  app.put("/api/settings/diagnostic", async (request) => {
    const user = await actor(request);
    const body = z.object({ feeCents: z.number().int().nonnegative(), policy: z.enum(["apply_to_repair", "keep_separate"]) }).parse(request.body);
    await updateDiagnostic(db, user, body);
    return { ok: true };
  });

  app.put("/api/settings/shop", async (request) => {
    const user = await actor(request);
    if (!permits(user, "pricing.manage")) throw new HttpError(403, "You do not have permission to do that.");
    const body = z.object({ name: z.string().min(1), phone: z.string(), email: z.string(), address: z.string(), abn: z.string() }).parse(request.body);
    await putSetting(db, "shop", body);
    return { ok: true };
  });

  app.put("/api/settings/retention", async (request) => {
    const user = await actor(request);
    if (!permits(user, "backup.manage")) throw new HttpError(403, "You do not have permission to do that.");
    const body = z.object({ photoDays: z.number().int().positive(), jobDays: z.number().int().positive(), financialDays: z.number().int().positive() }).parse(request.body);
    await putSetting(db, "retention", body);
    await audit(db, user.id, "retention.update", "settings", "retention", body);
    return { ok: true };
  });

  app.put("/api/settings/notices", async (request) => {
    const user = await actor(request);
    const body = z.object({ refurbishedPractice: z.boolean() }).parse(request.body);
    await setRefurbishedPractice(db, user, body.refurbishedPractice);
    return { ok: true };
  });

  app.get("/api/settings/notice-templates", async (request) => {
    await actor(request);
    const { getNoticeTemplates } = await import("./techbench-nq.js");
    return getNoticeTemplates(db);
  });

  app.put("/api/settings/notice-templates", async (request) => {
    const user = await actor(request);
    const body = z
      .object({
        dataLossNotice: z.string().optional(),
        refurbishedPartsNotice: z.string().optional(),
        warrantyText: z.string().optional(),
        aclWarrantyNote: z.string().optional(),
        intakeExtraNotices: z
          .array(z.object({ id: z.string(), title: z.string(), body: z.string(), enabled: z.boolean() }))
          .optional(),
      })
      .parse(request.body ?? {});
    const { saveNoticeTemplates } = await import("./techbench-nq.js");
    return saveNoticeTemplates(db, user, body);
  });

  app.get("/api/settings/refurb-rules", async (request) => {
    const user = await actor(request);
    if (!permits(user, "pricing.manage")) throw new HttpError(403, "You do not have permission to do that.");
    const { getRefurbRules } = await import("./techbench-nq.js");
    return getRefurbRules(db);
  });

  app.put("/api/settings/refurb-rules", async (request) => {
    const user = await actor(request);
    const body = z
      .object({
        acquisitionHoldDays: z.number().int().nonnegative().optional(),
        requireOwnershipEvidence: z.boolean().optional(),
        requireImeiCheck: z.boolean().optional(),
        requireAccountUnlockClear: z.boolean().optional(),
        requireWipeVerified: z.boolean().optional(),
        blockSaleUntilQcPass: z.boolean().optional(),
        packagingStandardCents: z.number().int().nonnegative().optional(),
        packagingLargeCents: z.number().int().nonnegative().optional(),
        defaultLabourCostCentsPerHour: z.number().int().nonnegative().optional(),
        ownerSetupNotes: z.string().optional(),
      })
      .parse(request.body ?? {});
    const { saveRefurbRules } = await import("./techbench-nq.js");
    return saveRefurbRules(db, user, body);
  });

  app.get("/api/intake/notices", async (request) => {
    await actor(request);
    const q = z.object({ refurbished: z.string().optional() }).parse(request.query);
    const { intakeNoticesForJob } = await import("./techbench-nq.js");
    return intakeNoticesForJob(db, q.refurbished !== "0" && q.refurbished !== "false");
  });

  app.post("/api/jobs/:id/notices/deliver", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z
      .object({
        method: z.enum(["print", "email", "in_person", "shown"]),
        keys: z.array(z.string()).optional(),
      })
      .parse(request.body ?? {});
    const { recordNoticeDeliveries } = await import("./techbench-nq.js");
    return recordNoticeDeliveries(db, user, params.id, body.method, body.keys);
  });

  app.get("/api/jobs/:id/notices.pdf", async (request, reply) => {
    await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const { noticeDeliveryPdf } = await import("./techbench-nq.js");
    const bytes = await noticeDeliveryPdf(db, params.id);
    return sendPdf(reply, bytes, `notices-${params.id}.pdf`);
  });

  app.post("/api/jobs/:id/quote/version-approve", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z
      .object({
        method: z.enum(["in_person", "phone", "sms", "email", "portal", "staff"]).default("in_person"),
        customerName: z.string().optional(),
        quoteId: z.string().optional(),
      })
      .parse(request.body ?? {});
    const { recordQuoteVersionApproval } = await import("./techbench-nq.js");
    return recordQuoteVersionApproval(db, user, params.id, body);
  });

  app.put("/api/terms/draft", async (request) => {
    const user = await actor(request);
    const body = z.object({ body: z.string().min(1) }).parse(request.body);
    await saveDraftTerms(db, user, body.body);
    return { ok: true };
  });

  app.post("/api/terms/publish", async (request) => {
    const user = await actor(request);
    const body = z.object({ legalReviewConfirmed: z.boolean() }).parse(request.body);
    return publishTerms(db, user, body.legalReviewConfirmed);
  });

  app.get("/api/roles", async (request) => {
    const user = await actor(request);
    const roles = (Object.keys(ROLE_SUMMARY) as Role[]).map((role) => ({
      role,
      summary: ROLE_SUMMARY[role],
      permissions: permissionsForRole(role),
      builtin: true,
      editable: false,
    }));
    const canManage = permits(user, "users.manage") || user.role === "owner";
    if (!canManage) return { roles, customRoles: [], delegatablePermissions: [] as string[] };
    const custom = await import("./custom-roles.js");
    const { customRoles } = await custom.listCustomRoles(db, user);
    return {
      roles,
      customRoles,
      delegatablePermissions: delegatablePermissions(user.role),
      permissionCatalogue: custom.allPermissionCatalogue(),
    };
  });

  app.post("/api/roles/custom", async (request) => {
    const user = await actor(request);
    const body = z
      .object({
        name: z.string().min(2),
        summary: z.string().optional(),
        baseRole: z.enum(["admin", "manager", "counter", "technician", "inventory", "accounts", "trainee"]),
        grants: z.array(z.string()).optional(),
        denies: z.array(z.string()).optional(),
        financialLimits: z.record(z.unknown()).optional(),
      })
      .parse(request.body ?? {});
    const custom = await import("./custom-roles.js");
    return custom.createCustomRole(db, user, body);
  });

  app.put("/api/roles/custom/:id", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z
      .object({
        name: z.string().min(2).optional(),
        summary: z.string().optional(),
        baseRole: z.enum(["admin", "manager", "counter", "technician", "inventory", "accounts", "trainee"]).optional(),
        grants: z.array(z.string()).optional(),
        denies: z.array(z.string()).optional(),
        financialLimits: z.record(z.unknown()).optional(),
      })
      .parse(request.body ?? {});
    const custom = await import("./custom-roles.js");
    return custom.updateCustomRole(db, user, params.id, body);
  });

  app.post("/api/roles/custom/:id/duplicate", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const custom = await import("./custom-roles.js");
    return custom.duplicateCustomRole(db, user, params.id);
  });

  app.delete("/api/roles/custom/:id", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const custom = await import("./custom-roles.js");
    return custom.deleteCustomRole(db, user, params.id);
  });

  app.get("/api/users", async (request) => {
    const user = await actor(request);
    if (!permits(user, "users.manage") && user.role !== "owner") throw new HttpError(403, "You do not have permission to do that.");
    return {
      users: await many(
        db,
        `SELECT id, name, email, role, active, created_at, (pin_hash IS NOT NULL) AS has_pin FROM users ORDER BY name`,
      ),
    };
  });

  app.post("/api/users", async (request) => {
    const user = await actor(request);
    const body = z
      .object({
        name: z.string().min(1),
        email: z.string().email(),
        password: z.string().min(10),
        role: z.enum(["admin", "manager", "counter", "technician", "inventory", "accounts", "trainee"]),
        pin: z.string().nullish(),
      })
      .parse(request.body);
    return createUser(db, user, body);
  });

  app.post("/api/users/:id/deactivate", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    await setUserActive(db, user, params.id, false);
    return { ok: true };
  });

  app.post("/api/users/:id/activate", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    await setUserActive(db, user, params.id, true);
    return { ok: true };
  });

  app.put("/api/users/:id/role", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z
      .object({ role: z.enum(["admin", "manager", "counter", "technician", "inventory", "accounts", "trainee"]) })
      .parse(request.body);
    return setUserRole(db, user, params.id, body.role);
  });

  app.post("/api/users/:id/password", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z.object({ password: z.string().min(10) }).parse(request.body);
    await resetPassword(db, user, params.id, body.password);
    return { ok: true };
  });

  app.get("/api/quotes", async (request) => {
    await actor(request);
    const query = request.query as { status?: string; limit?: string; offset?: string };
    const status = str(query.status ?? "active");
    const page = parseListPagination(query, { defaultLimit: 200, maxLimit: 500 });
    return listQuotesDeck(db, status, page);
  });

  app.post("/api/quotes/:id/duplicate", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    return duplicateQuote(db, user, params.id);
  });

  app.get("/api/search", async (request) => {
    const user = await actor(request);
    const q = str((request.query as { q?: string }).q ?? "");
    const { globalSearch } = await import("./global-search.js");
    return globalSearch(db, user, q);
  });

  app.get("/api/customers", async (request) => {
    await actor(request);
    const query = request.query as { q?: string; limit?: string; offset?: string };
    const q = str(query.q ?? "");
    const page = parseListPagination(query, { defaultLimit: 100, maxLimit: 500 });
    const customers = q
      ? await searchCustomers(db, q, page.limit, page.offset)
      : await many(db, `SELECT * FROM customers ORDER BY name LIMIT $1 OFFSET $2`, [page.limit, page.offset]);
    return { customers, limit: page.limit, offset: page.offset };
  });

  app.post("/api/customers", async (request) => {
    await actor(request);
    const body = z.object({ name: z.string().min(1), phone: z.string().nullish(), email: z.string().nullish(), notes: z.string().nullish() }).parse(request.body);
    return { id: await createCustomer(db, body) };
  });

  app.get("/api/customers/:id", async (request) => {
    await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const customer = await one(db, `SELECT * FROM customers WHERE id = $1`, [params.id]);
    if (!customer) throw new HttpError(404, "Customer not found.");
    const jobs = await many(db, `SELECT id, number, brand, model, fault, status, created_at FROM jobs WHERE customer_id = $1 ORDER BY created_at DESC`, [params.id]);
    const payments = await many(db, `SELECT * FROM payments WHERE customer_id = $1 ORDER BY created_at DESC`, [params.id]);
    const credit = await one<{ amount: number }>(db, `SELECT COALESCE(SUM(amount_cents),0)::int AS amount FROM store_credit WHERE customer_id = $1`, [params.id]);
    const creditRows = await many(db, `SELECT * FROM store_credit WHERE customer_id = $1 ORDER BY created_at`, [params.id]);
    const signatures = await many(db, `SELECT s.id, s.document, s.signed_at, s.method, j.number FROM signatures s JOIN jobs j ON j.id = s.job_id WHERE j.customer_id = $1`, [params.id]);
    return { customer, jobs, payments, storeCreditCents: num(credit?.amount), storeCredit: creditRows, signatures };
  });

  app.get("/api/jobs", async (request) => {
    await actor(request);
    const query = request.query as { q?: string; filter?: string; limit?: string; offset?: string };
    const q = query.q?.trim() ?? "";
    const filter = query.filter ?? "";
    const page = parseListPagination(query, { defaultLimit: 200, maxLimit: 500 });
    const today = brisbaneToday();
    const params: unknown[] = [];
    let where = "WHERE 1=1";
    if (q) {
      params.push(`%${q}%`);
      where += ` AND (j.number ILIKE $${params.length} OR j.model ILIKE $${params.length} OR j.brand ILIKE $${params.length} OR j.fault ILIKE $${params.length} OR c.name ILIKE $${params.length} OR c.phone ILIKE $${params.length} OR j.imei ILIKE $${params.length} OR j.tray ILIKE $${params.length})`;
    }
    if (filter === "needs_approval") where += ` AND j.status = 'awaiting_approval'`;
    if (filter === "waiting_for_parts") where += ` AND j.status = 'awaiting_parts'`;
    if (filter === "ready_for_pickup") where += ` AND j.status = 'ready_for_pickup'`;
    if (filter === "diagnosing") where += ` AND j.status = 'diagnosing'`;
    if (filter === "in_repair") where += ` AND j.status IN ('in_repair','testing')`;
    if (filter === "checked_in") where += ` AND j.status = 'checked_in'`;
    if (filter === "collected" || filter === "completed") where += ` AND j.status = 'collected'`;
    if (filter === "testing" || filter === "qc") where += ` AND j.status = 'testing'`;
    if (filter === "awaiting_approval") where += ` AND j.status = 'awaiting_approval'`;
    if (filter === "awaiting_parts") where += ` AND j.status = 'awaiting_parts'`;
    if (filter === "urgent") where += ` AND j.priority IN ('urgent','same_day') AND j.status NOT IN ('collected','cancelled')`;
    if (filter === "overdue") {
      params.push(today);
      where += ` AND j.promised_on IS NOT NULL AND j.promised_on < $${params.length} AND j.status NOT IN ('collected','cancelled')`;
    }
    if (!filter && !q) where += ` AND j.status NOT IN ('collected','cancelled')`;
    if (filter !== "quotes") where += ` AND COALESCE(j.quote_only, 0) = 0`;
    else where += ` AND COALESCE(j.quote_only, 0) = 1`;
    params.push(page.limit, page.offset);
    const rows = await many(
      db,
      `SELECT j.*, c.name AS customer_name, c.phone AS customer_phone FROM jobs j JOIN customers c ON c.id = j.customer_id ${where}
       ORDER BY CASE j.priority WHEN 'same_day' THEN 0 WHEN 'urgent' THEN 1 ELSE 2 END, j.updated_at DESC LIMIT $${params.length - 1} OFFSET $${params.length}`,
      params,
    );
    const jobs = [];
    for (const row of rows) {
      let balanceCents: number | null = null;
      if (filter === "ready_for_pickup" || row.status === "ready_for_pickup") {
        const bundle = await jobBundle(db, str(row.id));
        balanceCents = bundle ? bundle.money.repairDueCents + bundle.money.diagnosticDueCents : null;
      }
      const status = str(row.status) as JobStatus;
      const priority = (str(row.priority || "normal") || "normal") as JobPriority;
      const promisedOn = row.promised_on ? str(row.promised_on) : null;
      const overdue = Boolean(promisedOn && promisedOn < today && !["collected", "cancelled"].includes(status));
      jobs.push({
        ...row,
        balanceCents,
        statusLabel: JOB_STATUS_LABEL[status] ?? status,
        priority,
        priorityLabel: JOB_PRIORITY_LABEL[priority] ?? "Normal",
        next_action: str(row.next_action) || suggestedNextAction(status),
        overdue,
      });
    }
    return { jobs, limit: page.limit, offset: page.offset };
  });

  app.post("/api/jobs", async (request) => {
    const user = await actor(request);
    const body = z
      .object({
        customerId: z.string().nullish(),
        customer: z.object({ name: z.string(), phone: z.string().nullish(), email: z.string().nullish() }).optional(),
        deviceType: z.enum(["phone", "tablet", "laptop", "desktop"]),
        brand: z.string(),
        model: z.string(),
        imei: z.string().nullish(),
        serialNumber: z.string().nullish(),
        fault: z.string(),
        damage: z.string().nullish(),
        accessories: z.string().nullish(),
        intakeMode: z.enum(["assessment", "repair"]),
        promisedOn: z.string().nullish(),
        estimateMinutes: z.number().int().optional(),
        priority: z.enum(["normal", "urgent", "same_day"]).optional(),
        brief: z.string().nullish(),
        leadSource: z.string().nullish(),
        shopId: z.string().nullish(),
        expressLane: z.string().nullish(),
        intakeChecks: z
          .array(
            z.object({
              label: z.string(),
              result: z.enum(["pass", "fail", "na", "unable"]).nullable().optional(),
              reason: z.string().nullish(),
            }),
          )
          .optional(),
        powersOn: z.enum(["yes", "no", "unable"]).optional(),
        unableToTestReason: z.string().nullish(),
        accessInstructions: z.string().nullish(),
        familyVisitId: z.string().nullish(),
        familyVisitLabel: z.string().nullish(),
      })
      .parse(request.body);
    return createJob(db, user, {
      ...body,
      unableToTestReason: body.unableToTestReason ?? undefined,
      accessInstructions: body.accessInstructions ?? undefined,
      familyVisitId: body.familyVisitId ?? undefined,
      familyVisitLabel: body.familyVisitLabel ?? undefined,
      intakeChecks: body.intakeChecks?.map((c) => ({
        label: c.label,
        result: c.result ?? null,
        reason: c.reason ?? undefined,
      })),
    });
  });

  app.get("/api/device-catalog", async (request) => {
    await actor(request);
    return getDeviceCatalog();
  });

  app.post("/api/jobs/:id/checkin-pack", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z
      .object({ sms: z.boolean().optional(), terms: z.boolean().optional(), label: z.boolean().optional() })
      .parse(request.body ?? {});
    return runCheckInPack(db, user, params.id, body);
  });

  app.get("/api/quote-templates", async (request) => {
    await actor(request);
    return listQuoteTemplates(db);
  });

  app.put("/api/quote-templates", async (request) => {
    const user = await actor(request);
    const body = z
      .object({
        templates: z.array(
          z.object({
            id: z.string().nullish(),
            name: z.string(),
            brand: z.string(),
            model: z.string(),
            fault: z.string(),
            sku: z.string().nullish(),
            labourCents: z.number().int().nonnegative(),
            partQty: z.number().int().positive().optional(),
            note: z.string().nullish(),
          }),
        ),
      })
      .parse(request.body);
    return saveQuoteTemplates(db, user, body.templates);
  });

  app.post("/api/jobs/:id/quote-template", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z.object({ templateId: z.string() }).parse(request.body);
    return applyQuoteTemplate(db, user, params.id, body.templateId);
  });

  app.get("/api/repair-catalogue", async (request) => {
    await actor(request);
    return getRepairCatalogue(db);
  });

  app.put("/api/repair-catalogue/services", async (request) => {
    const user = await actor(request);
    const body = z
      .object({
        id: z.string().nullish(),
        name: z.string().min(1),
        description: z.string().nullish(),
        deviceCategories: z.array(z.string()).optional(),
        labourCents: z.number().int().nonnegative().optional(),
        estimatedMinutes: z.number().int().nonnegative().optional(),
        warrantyDays: z.number().int().nonnegative().optional(),
        enabled: z.boolean().optional(),
        sortOrder: z.number().int().optional(),
        requiresAssessment: z.boolean().optional(),
        publicQuote: z.boolean().optional(),
      })
      .parse(request.body);
    return saveRepairService(db, user, {
      ...body,
      id: body.id ?? undefined,
      description: body.description ?? "",
    });
  });

  app.put("/api/repair-catalogue/qualities", async (request) => {
    const user = await actor(request);
    const body = z
      .object({
        id: z.string().nullish(),
        name: z.string().min(1),
        code: z.string().min(1),
        description: z.string().nullish(),
        warrantyDays: z.number().int().nonnegative().optional(),
        recommended: z.boolean().optional(),
        enabled: z.boolean().optional(),
        sortOrder: z.number().int().optional(),
        applicableParts: z.array(z.string()).optional(),
      })
      .parse(request.body);
    return savePartQuality(db, user, {
      ...body,
      id: body.id ?? undefined,
      description: body.description ?? "",
    });
  });

  app.put("/api/repair-catalogue/labour-overrides", async (request) => {
    const user = await actor(request);
    const body = z
      .object({
        id: z.string().nullish(),
        serviceId: z.string().min(1),
        brand: z.string(),
        model: z.string(),
        labourCents: z.number().int().nonnegative(),
      })
      .parse(request.body);
    return saveLabourOverride(db, user, {
      id: body.id ?? undefined,
      serviceId: body.serviceId,
      brand: body.brand,
      model: body.model,
      labourCents: body.labourCents,
    });
  });

  app.post("/api/quotes/preview", async (request) => {
    await actor(request);
    const body = z
      .object({
        partCostCents: z.number().int().nonnegative().optional(),
        partMarkupBps: z.number().int().nullish(),
        partSellCents: z.number().int().nonnegative().nullish(),
        labourCents: z.number().int().nonnegative().optional(),
        discountCents: z.number().int().nonnegative().optional(),
        depositCents: z.number().int().nonnegative().optional(),
        diagnosticCreditCents: z.number().int().nonnegative().optional(),
        applyGst: z.boolean().optional(),
      })
      .parse(request.body ?? {});
    return quotePreview(db, {
      ...body,
      partMarkupBps: body.partMarkupBps ?? null,
      partSellCents: body.partSellCents ?? null,
    });
  });

  app.post("/api/quotes/quick", async (request) => {
    await actor(request);
    const body = z
      .object({
        deviceCategory: z.string().default("phone"),
        brand: z.string().min(1),
        model: z.string().min(1),
        serviceId: z.string().min(1),
        qualityId: z.string().nullish(),
        partId: z.string().nullish(),
        markupBps: z.number().int().nullish(),
      })
      .parse(request.body);
    return calculateQuickQuote(db, {
      deviceCategory: body.deviceCategory,
      brand: body.brand,
      model: body.model,
      serviceId: body.serviceId,
      qualityId: body.qualityId ?? undefined,
      partId: body.partId ?? undefined,
      markupBps: body.markupBps ?? null,
    });
  });

  app.get("/api/quotes/stats", async (request) => {
    await actor(request);
    return quoteDeckStats(db);
  });

  /** Public website catalogue — no stock costs, suppliers, or staff data. */
  app.get("/api/public/repair-catalogue", async () => {
    const catalogue = await getRepairCatalogue(db);
    return {
      services: catalogue.services
        .filter((s) => s.enabled && s.publicQuote)
        .map((s) => ({
          id: s.id,
          name: s.name,
          description: s.description,
          deviceCategories: s.deviceCategories,
          labourCents: s.labourCents,
          estimatedMinutes: s.estimatedMinutes,
          warrantyDays: s.warrantyDays,
        })),
      qualities: catalogue.qualities
        .filter((q) => q.enabled)
        .map((q) => ({
          id: q.id,
          name: q.name,
          code: q.code,
          description: q.description,
          warrantyDays: q.warrantyDays,
          recommended: q.recommended,
          applicableParts: q.applicableParts,
        })),
      quoteValidityDays: catalogue.quoteValidityDays,
    };
  });

  app.post("/api/public/quote-enquiries", async (request) => {
    const body = z
      .object({
        name: z.string().min(1),
        phone: z.string().nullish(),
        email: z.string().nullish(),
        brand: z.string().min(1),
        model: z.string().min(1),
        serviceId: z.string().nullish(),
        qualityId: z.string().nullish(),
        notes: z.string().nullish(),
      })
      .parse(request.body);
    return createPublicEnquiry(db, {
      name: body.name,
      phone: body.phone ?? undefined,
      email: body.email ?? undefined,
      brand: body.brand,
      model: body.model,
      serviceId: body.serviceId ?? undefined,
      qualityId: body.qualityId ?? undefined,
      notes: body.notes ?? undefined,
    });
  });

  app.get("/api/quote-document", async (request) => {
    await actor(request);
    return getQuoteDocumentSettings(db);
  });

  app.put("/api/quote-document", async (request) => {
    const user = await actor(request);
    const body = z
      .object({
        validityDays: z.number().int().positive().optional(),
        showPartQuality: z.boolean().optional(),
        showDuration: z.boolean().optional(),
        showItemised: z.boolean().optional(),
        accentColor: z.string().optional(),
        footerText: z.string().optional(),
        warrantyText: z.string().optional(),
        termsText: z.string().optional(),
        requireSignature: z.boolean().optional(),
        logoDataUrl: z.string().optional(),
      })
      .parse(request.body ?? {});
    return saveQuoteDocumentSettings(db, user, body);
  });

  app.get("/api/email-templates", async (request) => {
    await actor(request);
    return getEmailTemplates(db);
  });

  app.put("/api/email-templates", async (request) => {
    const user = await actor(request);
    const body = z
      .object({
        quote: z.string().optional(),
        revision: z.string().optional(),
        expiry: z.string().optional(),
        deposit: z.string().optional(),
        accepted: z.string().optional(),
      })
      .parse(request.body ?? {});
    return saveEmailTemplates(db, user, body);
  });

  app.get("/api/repair-bundles", async (request) => {
    await actor(request);
    return listBundles(db);
  });

  app.put("/api/repair-bundles", async (request) => {
    const user = await actor(request);
    const body = z
      .object({
        id: z.string().nullish(),
        name: z.string().min(1),
        description: z.string().nullish(),
        serviceIds: z.array(z.string()),
        discountCents: z.number().int().nonnegative().optional(),
        discountBps: z.number().int().nonnegative().optional(),
        enabled: z.boolean().optional(),
        sortOrder: z.number().int().optional(),
      })
      .parse(request.body);
    return saveBundle(db, user, {
      id: body.id ?? undefined,
      name: body.name,
      description: body.description ?? undefined,
      serviceIds: body.serviceIds,
      discountCents: body.discountCents,
      discountBps: body.discountBps,
      enabled: body.enabled,
      sortOrder: body.sortOrder,
    });
  });

  app.get("/api/quotes/:quoteId/options", async (request) => {
    await actor(request);
    const params = z.object({ quoteId: z.string() }).parse(request.params);
    return listQuoteOptions(db, params.quoteId);
  });

  app.put("/api/quotes/:quoteId/options", async (request) => {
    const user = await actor(request);
    const params = z.object({ quoteId: z.string() }).parse(request.params);
    const body = z
      .object({
        id: z.string().nullish(),
        label: z.string().min(1),
        description: z.string().nullish(),
        qualityName: z.string().nullish(),
        recommended: z.boolean().optional(),
        partSellCents: z.number().int().nonnegative().optional(),
        labourCents: z.number().int().nonnegative().optional(),
        estimatedMinutes: z.number().int().nonnegative().optional(),
        partId: z.string().nullish(),
        warrantyDays: z.number().int().nonnegative().optional(),
        sortOrder: z.number().int().optional(),
      })
      .parse(request.body);
    return saveQuoteOption(db, user, params.quoteId, {
      ...body,
      id: body.id ?? undefined,
      description: body.description ?? undefined,
      qualityName: body.qualityName ?? undefined,
      partId: body.partId ?? null,
    });
  });

  app.delete("/api/quote-options/:id", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    return deleteQuoteOption(db, user, params.id);
  });

  app.post("/api/jobs/:id/quote/options/seed", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z.object({ serviceId: z.string(), brand: z.string(), model: z.string() }).parse(request.body);
    return seedQuoteOptionsFromCatalogue(db, user, params.id, body);
  });

  app.post("/api/quote-options/:id/select", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    return selectQuoteOption(db, user, params.id);
  });

  app.post("/api/jobs/:id/quote/accept-record", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z
      .object({
        method: z.enum(["staff", "signature", "portal", "verbal", "written"]),
        customerName: z.string().nullish(),
        signatureData: z.string().nullish(),
        optionId: z.string().nullish(),
      })
      .parse(request.body ?? {});
    return recordQuoteAcceptance(db, user, params.id, {
      method: body.method,
      customerName: body.customerName ?? undefined,
      signatureData: body.signatureData ?? undefined,
      optionId: body.optionId ?? undefined,
    });
  });

  app.post("/api/jobs/:id/quote/email", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z.object({ template: z.enum(["quote", "revision", "expiry", "deposit", "accepted"]).optional() }).parse(request.body ?? {});
    return sendQuoteEmail(db, user, params.id, body.template ?? "quote");
  });

  app.get("/api/jobs/:id/quote/payment-summary", async (request) => {
    await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    return quotePaymentSummary(db, params.id);
  });

  app.get("/api/reports/quotes", async (request) => {
    const user = await actor(request);
    if (!permits(user, "reports.view") && !permits(user, "pricing.manage")) {
      throw new HttpError(403, "You do not have permission to do that.");
    }
    const q = request.query as { from?: string; to?: string };
    const to = q.to || nowIso().slice(0, 10);
    const from = q.from || new Date(Date.now() - 30 * 86400000).toISOString().slice(0, 10);
    return quoteAnalytics(db, from, to);
  });

  app.get("/api/reports/quotes.csv", async (request, reply) => {
    const user = await actor(request);
    if (!permits(user, "reports.view") && !permits(user, "pricing.manage")) {
      throw new HttpError(403, "You do not have permission to do that.");
    }
    const q = request.query as { from?: string; to?: string };
    const to = q.to || nowIso().slice(0, 10);
    const from = q.from || new Date(Date.now() - 30 * 86400000).toISOString().slice(0, 10);
    const report = await quoteAnalytics(db, from, to);
    const csv = quoteAnalyticsCsv(report);
    return reply.header("content-type", "text/csv; charset=utf-8").header("content-disposition", 'attachment; filename="quote-analytics.csv"').send(csv);
  });

  app.get("/api/print-queue/history", async (request) => {
    await actor(request);
    const limit = num((request.query as { limit?: string }).limit) || 50;
    return listPrintHistory(db, limit);
  });

  app.get("/api/quote-enquiries", async (request) => {
    const user = await actor(request);
    return listPublicEnquiries(db, user);
  });

  app.get("/api/pickup-desk", async (request) => {
    const user = await actor(request);
    const q = str((request.query as { q?: string }).q);
    return pickupDeskLookup(db, user, q);
  });

  app.get("/api/pickup-queue", async (request) => {
    await actor(request);
    try {
      const { collectionQueue } = await import("./techbench-nq.js");
      const queue = await collectionQueue(db);
      return {
        ...queue,
        jobs: queue.jobs.map((j) => ({
          ...j,
          daysWaiting: j.ageDays,
          tray: null as string | null,
          readyAt: j.readyOn,
        })),
      };
    } catch {
      return pickupQueue(db);
    }
  });

  app.get("/api/collection-queue", async (request) => {
    await actor(request);
    const { collectionQueue } = await import("./techbench-nq.js");
    return collectionQueue(db);
  });

  app.post("/api/jobs/:id/collection/owner-decision", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z.object({ decision: z.string().min(1) }).parse(request.body);
    const { ownerCollectionDecision } = await import("./techbench-nq.js");
    return ownerCollectionDecision(db, user, params.id, body.decision);
  });

  app.post("/api/jobs/:id/pickup-contact", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z
      .object({ kind: z.enum(["sms", "call", "voicemail", "email", "in_person", "other"]), note: z.string().nullish() })
      .parse(request.body);
    const nq = await import("./techbench-nq.js");
    if (body.kind === "sms" || body.kind === "call" || body.kind === "voicemail") {
      const result = await recordPickupContact(db, user, params.id, body.kind, body.note);
      const follow = await nq.syncCollectionContactMeta(db, params.id, body.kind);
      return { ...result, ...follow, ok: true };
    }
    return nq.recordCollectionContact(db, user, params.id, body.kind, body.note ?? undefined);
  });

  app.get("/api/jobs/:id/warranty", async (request) => {
    await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    return warrantyForJob(db, params.id);
  });

  app.post("/api/jobs/:id/warranty-days", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z.object({ warrantyDays: z.number().int().positive().max(3650) }).parse(request.body);
    return setJobWarrantyDays(db, user, params.id, body.warrantyDays);
  });

  app.post("/api/reports/cash-up/count", async (request) => {
    const user = await actor(request);
    const body = z
      .object({
        day: z.string().nullish(),
        countedCashCents: z.number().int().nonnegative(),
        countedCardCents: z.number().int().nonnegative().optional(),
        note: z.string().nullish(),
      })
      .parse(request.body);
    return cashUpCount(db, user, body);
  });

  app.get("/api/lost-found", async (request) => {
    await actor(request);
    return lostAndFound(db);
  });

  app.post("/api/lost-found/notes", async (request) => {
    const user = await actor(request);
    const body = z.object({ body: z.string().min(1) }).parse(request.body);
    return addLostFoundNote(db, user, body.body);
  });

  app.post("/api/jobs/:id/bench-sticky", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z.object({ sticky: z.string() }).parse(request.body);
    return setBenchSticky(db, user, params.id, body.sticky);
  });

  app.get("/api/customers/:id/history", async (request) => {
    await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    return customerHistory(db, params.id);
  });

  app.get("/api/promise-nudges", async (request) => {
    await actor(request);
    return promiseNudges(db);
  });

  app.get("/api/express-lanes", async (request) => {
    await actor(request);
    return listExpressLanes(db);
  });

  app.get("/api/parts-eta-board", async (request) => {
    await actor(request);
    return partsEtaBoard(db);
  });

  app.get("/api/handoffs", async (request) => {
    await actor(request);
    const includeAcked = str((request.query as { all?: string }).all ?? "") === "1";
    return listHandoffNotes(db, includeAcked);
  });

  app.post("/api/handoffs", async (request) => {
    const user = await actor(request);
    const body = z.object({ body: z.string().min(1), jobId: z.string().nullish() }).parse(request.body);
    return createHandoffNote(db, user, body.body, body.jobId);
  });

  app.post("/api/handoffs/:id/ack", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    return ackHandoffNote(db, user, params.id);
  });

  app.get("/api/uncollected/ladder", async (request) => {
    await actor(request);
    return uncollectedLadder(db);
  });

  app.post("/api/uncollected/ladder/:id/send", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    return runUncollectedStep(db, user, params.id);
  });

  app.post("/api/jobs/:id/storage-fee", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z.object({ enabled: z.boolean() }).parse(request.body);
    return setStorageFee(db, user, params.id, body.enabled);
  });

  app.get("/api/counter-scripts", async (request) => {
    await actor(request);
    return listCounterScripts(db);
  });

  app.put("/api/counter-scripts", async (request) => {
    const user = await actor(request);
    const body = z
      .object({ scripts: z.array(z.object({ id: z.string().nullish(), title: z.string(), body: z.string() })) })
      .parse(request.body);
    return saveCounterScripts(db, user, body.scripts);
  });

  app.get("/api/jobs/:id/photo-compare", async (request) => {
    await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    return photoCompare(db, params.id);
  });

  app.get("/api/referral-sources", async (request) => {
    await actor(request);
    return listReferralSources(db);
  });

  app.get("/api/reports/referrals", async (request) => {
    const user = await actor(request);
    const days = Number((request.query as { days?: string }).days ?? "7") || 7;
    return referralReport(db, user, days);
  });

  app.get("/api/shops", async (request) => {
    await actor(request);
    return listShopSites(db);
  });

  app.put("/api/shops", async (request) => {
    const user = await actor(request);
    const body = z
      .object({
        shops: z.array(
          z.object({
            id: z.string().nullish(),
            name: z.string(),
            code: z.string().nullish(),
            active: z.boolean().optional(),
          }),
        ),
      })
      .parse(request.body);
    return saveShopSites(
      db,
      user,
      body.shops.map((s) => ({
        id: s.id ?? "",
        name: s.name,
        code: s.code ?? s.name,
        active: s.active !== false,
      })),
    );
  });

  app.get("/api/day-sheet", async (request) => {
    await actor(request);
    const day = str((request.query as { day?: string }).day ?? "");
    return multiShopDaySheet(db, day || undefined);
  });

  app.get("/api/jobs/:id", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const bundle = await jobBundle(db, params.id);
    if (!bundle) throw new HttpError(404, "Job not found.");
    const seconds = await benchReport(db, str(bundle.job.id));
    const margin = redactInventoryCosts(user, await enrichJobMoney(db, str(bundle.job.id)));
    const workflow = buildJobWorkflow(bundle.job as { status: string; next_action?: string; priority?: string; terms_delivered_at?: string | null });
    return { ...bundle, benchSeconds: seconds, margin, workflow };
  });

  app.get("/api/jobs/:id/workflow", async (request) => {
    await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const job = await one(db, `SELECT * FROM jobs WHERE id = $1 OR number = $1`, [params.id]);
    if (!job) throw new HttpError(404, "Job not found.");
    return buildJobWorkflow(job as { status: string; next_action?: string; priority?: string; terms_delivered_at?: string | null });
  });

  app.post("/api/jobs/:id/priority", async (request) => {
    await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z.object({ priority: z.enum(["normal", "urgent", "same_day"]) }).parse(request.body);
    const job = await one(db, `SELECT id FROM jobs WHERE id = $1 OR number = $1`, [params.id]);
    if (!job) throw new HttpError(404, "Job not found.");
    await db.query(`UPDATE jobs SET priority = $2, updated_at = $3 WHERE id = $1`, [str(job.id), body.priority, nowIso()]);
    return { ok: true, priority: body.priority, priorityLabel: JOB_PRIORITY_LABEL[body.priority] };
  });

  app.post("/api/jobs/:id/status", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z.object({ status: z.string(), note: z.string().nullish() }).parse(request.body);
    return changeStatus(db, user, params.id, body.status as JobStatus, body.note);
  });

  app.post("/api/jobs/:id/notes", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z.object({ body: z.string().min(1) }).parse(request.body);
    await addNote(db, user, params.id, body.body);
    return { ok: true };
  });

  app.post("/api/jobs/:id/tray", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z.object({ location: z.string().min(1) }).parse(request.body);
    return moveTray(db, user, params.id, body.location);
  });

  app.post("/api/jobs/:id/promise", async (request) => {
    await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z.object({ date: z.string().regex(/^\d{4}-\d{2}-\d{2}$/) }).parse(request.body);
    await db.query(`UPDATE jobs SET promised_on = $2, updated_at = $3 WHERE id = $1 OR number = $1`, [params.id, body.date, nowIso()]);
    return { ok: true };
  });

  app.post("/api/jobs/:id/assign", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z
      .object({
        assigneeId: z.string().nullable().optional(),
        userId: z.string().nullable().optional(),
      })
      .parse(request.body);
    const assigneeId = body.assigneeId !== undefined ? body.assigneeId : (body.userId ?? null);
    return assignJob(db, user, params.id, assigneeId);
  });

  app.post("/api/jobs/:id/terms", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z.object({ method: z.enum(["print", "email", "in_person"]) }).parse(request.body);
    return deliverTerms(db, user, params.id, body.method);
  });

  app.post("/api/jobs/:id/quote/scan", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z
      .object({ barcode: z.string().min(1), presetId: z.string().nullish(), authorisedLabourCents: z.number().int().nonnegative().optional(), qty: z.number().int().positive().optional() })
      .parse(request.body);
    return scanQuotePart(db, user, params.id, body);
  });

  app.post("/api/jobs/:id/quote/discount", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z
      .object({
        description: z.string(),
        amountCents: z.number().int().positive(),
        discountType: z.enum(["fixed", "percent", "promo"]).optional(),
      })
      .parse(request.body);
    return addDiscount(db, user, params.id, body.description, body.amountCents, body.discountType);
  });

  app.delete("/api/jobs/:id/quote/lines/:lineId", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string(), lineId: z.string() }).parse(request.params);
    return removeQuoteLine(db, user, params.id, params.lineId);
  });

  app.patch("/api/jobs/:id/quote/lines/:lineId", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string(), lineId: z.string() }).parse(request.params);
    const body = z.object({ qty: z.number().int().positive() }).parse(request.body);
    return setQuoteLineQty(db, user, params.id, params.lineId, body.qty);
  });

  app.post("/api/jobs/:id/quote/issue", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    return issueQuote(db, user, params.id);
  });

  app.post("/api/jobs/:id/quote/approve", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    return approveQuote(db, user, params.id, keyOf(request));
  });

  app.post("/api/jobs/:id/quote/decline", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    return declineQuote(db, user, params.id);
  });

  app.post("/api/jobs/:id/fit", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z.object({ partId: z.string(), qty: z.number().int().positive() }).parse(request.body);
    return fitPart(db, user, params.id, body.partId, body.qty);
  });

  app.post("/api/jobs/:id/payments/diagnostic", async (request) => {
    const user = await actor(request);
    if (!permits(user, "payments.take")) throw new HttpError(403, "You do not have permission to do that.");
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z.object({ amountCents: z.number().int().positive(), method: z.enum(["cash", "manual_terminal", "bank"]) }).parse(request.body);
    return takeDiagnostic(db, user, params.id, body.amountCents, body.method, keyOf(request));
  });

  app.post("/api/invoices/:id/terminal", async (request) => {
    const user = await actor(request);
    if (!permits(user, "payments.take")) throw new HttpError(403, "You do not have permission to do that.");
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z.object({ deviceId: z.string().nullish() }).parse(request.body ?? {});
    return createTerminalCheckout(db, user, { invoiceId: params.id, kind: "repair", deviceId: body.deviceId }, keyOf(request));
  });

  app.post("/api/payments/manual", async (request) => {
    const user = await actor(request);
    const body = z
      .object({ invoiceId: z.string().nullish(), jobId: z.string().nullish(), amountCents: z.number().int().positive(), method: z.enum(["cash", "manual_terminal", "bank"]) })
      .parse(request.body);
    return manualPayment(db, user, body, keyOf(request));
  });

  app.post("/api/payments/:id/recheck", async (request) => {
    await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    return recheckPayment(db, params.id);
  });

  app.post("/api/payments/:id/cancel", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    return cancelCheckout(db, user, params.id);
  });

  app.post("/api/payments/:id/refund", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z.object({ amountCents: z.number().int().positive() }).parse(request.body);
    return refundPayment(db, user, params.id, body.amountCents, keyOf(request));
  });

  app.post("/api/square/sandbox/confirm", async (request) => {
    const user = await actor(request);
    const body = z.object({ checkoutId: z.string() }).parse(request.body);
    return confirmSandboxCheckout(db, user, body.checkoutId);
  });

  app.post("/api/webhooks/square", async (request, reply) => {
    const secret = process.env.SQUARE_WEBHOOK_SECRET;
    const raw = (request as FastifyRequest & { rawBody?: string }).rawBody ?? "";
    const signature = str(request.headers["x-workshop-signature"]);
    if (!secret || !signature) throw new HttpError(401, "Webhook signature missing.");
    const expected = createHmac("sha256", secret).update(raw).digest("hex");
    const left = Buffer.from(signature);
    const right = Buffer.from(expected);
    if (left.length !== right.length || !timingSafeEqual(left, right)) throw new HttpError(401, "Webhook signature does not match.");
    const body = z
      .object({ checkoutId: z.string(), paymentId: z.string(), amountCents: z.number().int(), currency: z.string(), status: z.string() })
      .parse(request.body);
    const result = await applyWebhook(db, body);
    return reply.send(result);
  });

  app.get("/api/square/status", async (request) => {
    await actor(request);
    return squarePublicStatus(db);
  });

  app.put("/api/settings/integrations/square", async (request) => {
    const user = await actor(request);
    const body = z
      .object({
        accessToken: z.string().nullish(),
        locationId: z.string().nullish(),
        environment: z.enum(["sandbox", "production"]).optional(),
        clearToken: z.boolean().optional(),
      })
      .parse(request.body ?? {});
    return updateSquareCredentials(db, user, body);
  });

  app.post("/api/square/pair", async (request) => {
    const user = await actor(request);
    const body = z.object({ name: z.string().min(1).default("Front counter") }).parse(request.body ?? {});
    return pairSquareTerminal(db, user, body.name);
  });

  app.post("/api/square/pair/refresh", async (request) => {
    const user = await actor(request);
    const body = z.object({ codeId: z.string().nullish() }).parse(request.body ?? {});
    return refreshSquarePairing(db, user, body.codeId);
  });

  app.post("/api/square/verify", async (request) => {
    const user = await actor(request);
    return verifySquareAccount(db, user);
  });

  app.post("/api/square/terminal-tested", async (request) => {
    const user = await actor(request);
    return recordTerminalTested(db, user);
  });

  app.post("/api/jobs/:id/signing-links", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z.object({ document: z.enum(["intake", "quote", "pickup"]) }).parse(request.body);
    const created = await (await import("./commands.js")).createSigningLink(db, user, params.id, body.document);
    const { resolveCustomerPublicBase } = await import("./customer-public-url.js");
    const publicBase = resolveCustomerPublicBase();
    const url = `${publicBase.baseUrl}/c/${created.token}`;
    const qrDataUrl = await QRCode.toDataURL(url, { margin: 1, width: 240 });
    return {
      url,
      qrDataUrl,
      brief: created.brief,
      smsAllowed: url.startsWith("https://"),
      localOnly: publicBase.localOnly,
      publicConfigured: publicBase.publicConfigured,
    };
  });

  app.post("/api/jobs/:id/signatures/terminal", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z.object({ document: z.enum(["intake", "quote", "pickup"]), signerName: z.string().min(1) }).parse(request.body);
    return startTerminalSignature(db, user, params.id, body.document as DocKind, body.signerName);
  });

  app.post("/api/jobs/:id/signatures", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z
      .object({
        document: z.enum(["intake", "quote", "pickup"]),
        signerName: z.string().min(1),
        imageBase64: z.string().regex(PNG),
      })
      .parse(request.body);
    return captureJobSignature(db, user, params.id, body.document as DocKind, body.signerName, body.imageBase64);
  });

  app.post("/api/square/sandbox/signature", async (request) => {
    const user = await actor(request);
    const body = z.object({ actionId: z.string(), signerName: z.string().min(1), imageBase64: z.string().regex(PNG) }).parse(request.body);
    return completeSandboxSignature(db, user, body.actionId, body.signerName, body.imageBase64);
  });

  app.get("/c/:token", async (request, reply) => {
    const params = z.object({ token: z.string() }).parse(request.params);
    const opened = await openSigningLink(db, params.token);
    if (opened.state !== "open") return reply.type("text/html").send(customerPage({ state: opened.state }));
    const snapshot = opened.snapshot as {
      terms?: string;
      dataLossNotice?: string;
      refurbishedNotice?: string | null;
      diagnosticFeeCents?: number;
      diagnosticPolicyText?: string;
      fault?: string;
      damage?: string;
      accessories?: string;
    } | null;
    const lines = opened.lines.map((line) => ({ description: line.description, qty: line.qty, amountCents: line.unitCents * line.qty, kind: line.kind }));
    return reply.type("text/html").send(
      customerPage({
        state: "open",
        token: params.token,
        shopName: (await setting(db, "shop", DEFAULT_SHOP)).name,
        jobNumber: str(opened.job.number),
        device: `${str(opened.job.brand)} ${str(opened.job.model)}`,
        statusLabel: JOB_STATUS_LABEL[str(opened.job.status) as JobStatus] ?? str(opened.job.status),
        fault: snapshot?.fault ?? str(opened.job.fault),
        damage: snapshot?.damage,
        accessories: snapshot?.accessories,
        document: str(opened.link.document),
        shownOn: brisbaneToday(),
        brief: opened.brief,
        terms: snapshot?.terms,
        dataLoss: snapshot?.dataLossNotice,
        refurbished: snapshot?.refurbishedNotice,
        policy: snapshot?.diagnosticPolicyText,
        diagnostic: snapshot ? `Diagnostic fee shown: ${formatAud(num(snapshot.diagnosticFeeCents))}` : undefined,
        lines,
        total: opened.quote ? formatAud(num(opened.quote.total_cents)) : undefined,
      }),
    );
  });

  app.post("/c/:token", async (request, reply) => {
    const params = z.object({ token: z.string() }).parse(request.params);
    const contentType = str(request.headers["content-type"]);
    let signerName = "";
    let image = "";
    let decision: "approve" | "decline" | undefined;
    if (contentType.includes("application/json")) {
      const body = z.object({ signerName: z.string(), imageBase64: z.string(), decision: z.enum(["approve", "decline"]).optional() }).parse(request.body);
      signerName = body.signerName;
      image = body.imageBase64;
      decision = body.decision;
    } else {
      const text = typeof request.body === "string" ? request.body : "";
      const form = new URLSearchParams(text);
      signerName = form.get("signerName") ?? "";
      image = form.get("image") ?? "";
      const picked = form.get("decision");
      decision = picked === "approve" || picked === "decline" ? picked : undefined;
    }
    if (decision !== "decline" && !PNG.test(image)) throw new HttpError(400, "Sign in the box before submitting.");
    await consumeSigningLink(db, params.token, { signerName, imageBase64: image || "data:image/png;base64,iVBORw0KGgo=", decision });
    return reply.type("text/html").send(customerPage({ state: "done" }));
  });

  app.post("/api/jobs/:id/messages", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z
      .object({
        template: z.enum([
          "quote",
          "parts_delay",
          "ready",
          "eta_update",
          "checkin",
          "pickup_nudge",
          "parts_arrived",
          "uncollected_d3",
          "uncollected_d7",
          "uncollected_d14",
        ]),
      })
      .parse(request.body);
    return sendJobSms(db, user, params.id, body.template);
  });

  app.get("/api/schedule", async (request) => {
    await actor(request);
    const day = str((request.query as { date?: string }).date ?? brisbaneToday());
    return scheduleFor(db, day);
  });

  app.post("/api/appointments", async (request) => {
    const user = await actor(request);
    const body = z
      .object({
        customerId: z.string().nullish(),
        customerName: z.string().min(1),
        customerPhone: z.string().nullish(),
        deviceType: z.enum(["phone", "tablet", "laptop", "desktop"]),
        brand: z.string(),
        model: z.string(),
        fault: z.string(),
        startsAt: z.string(),
        durationMinutes: z.number().int().positive(),
      })
      .parse(request.body);
    return createAppointment(db, user, body);
  });

  app.post("/api/appointments/:id/reschedule", async (request) => {
    await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z.object({ startsAt: z.string(), durationMinutes: z.number().int().positive() }).parse(request.body);
    await db.query(`UPDATE appointments SET starts_at = $2, duration_minutes = $3 WHERE id = $1 AND status = 'booked'`, [params.id, body.startsAt, body.durationMinutes]);
    return { ok: true };
  });

  app.post("/api/appointments/:id/cancel", async (request) => {
    await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    await db.query(`UPDATE appointments SET status = 'cancelled' WHERE id = $1`, [params.id]);
    return { ok: true };
  });

  app.post("/api/appointments/:id/convert", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z.object({ intakeMode: z.enum(["assessment", "repair"]) }).parse(request.body);
    return convertAppointment(db, user, params.id, body.intakeMode);
  });

  app.get("/api/parts", async (request) => {
    const user = await actor(request);
    const query = request.query as { q?: string; limit?: string; offset?: string };
    const q = str(query.q ?? "");
    const page = parseListPagination(query, { defaultLimit: 200, maxLimit: 500 });
    const rows = q
      ? await many(
          db,
          `SELECT p.*, sl.code AS location_code
           FROM parts p
           LEFT JOIN storage_locations sl ON sl.id = p.location_id
           WHERE p.active = 1 AND (
             p.sku ILIKE $1 OR p.name ILIKE $1 OR p.barcode ILIKE $1 OR p.models ILIKE $1
             OR p.supplier ILIKE $1 OR p.bin ILIKE $1 OR sl.code ILIKE $1
           ) ORDER BY p.name LIMIT $2 OFFSET $3`,
          [`%${q}%`, page.limit, page.offset],
        )
      : await many(
          db,
          `SELECT p.*, sl.code AS location_code
           FROM parts p
           LEFT JOIN storage_locations sl ON sl.id = p.location_id
           WHERE p.active = 1 ORDER BY p.name LIMIT $1 OFFSET $2`,
          [page.limit, page.offset],
        );
    const parts = [];
    for (const row of rows) {
      const priced = await pricePart(db, row as PartRow);
      const onHand = num(row.on_hand);
      const reserved = num(row.reserved);
      const available = onHand - reserved;
      const reorder = num(row.reorder_point);
      parts.push(
        redactInventoryCosts(user, {
          id: str(row.id),
          sku: str(row.sku),
          barcode: str(row.barcode),
          name: str(row.name),
          models: str(row.models),
          supplier: str(row.supplier),
          bin: str(row.bin),
          locationId: row.location_id == null ? null : str(row.location_id),
          locationCode: row.location_code == null ? null : str(row.location_code),
          costCents: num(row.cost_cents),
          sellCents: priced.sellCents,
          priceSource: priced.source,
          onHand,
          reserved,
          available,
          reorderPoint: reorder,
          low: available <= reorder,
          // keep snake aliases for older clients
          cost_cents: num(row.cost_cents),
          sell_cents: priced.sellCents,
          on_hand: onHand,
          reorder_point: reorder,
        }),
      );
    }
    return { parts, limit: page.limit, offset: page.offset };
  });

  app.post("/api/parts/preview", async (request) => {
    const user = await actor(request);
    const body = z
      .object({
        costCents: z.number().int().nonnegative(),
        manualSellCents: z.number().int().nonnegative().nullable().optional(),
        partMarkupBps: z.number().int().nullable().optional(),
        categoryId: z.string().nullable().optional(),
      })
      .parse(request.body);
    const fake = {
      id: "preview",
      sku: "",
      barcode: "",
      name: "",
      models: "",
      grade: "",
      supplier: "",
      category_id: body.categoryId ?? null,
      cost_cents: body.costCents,
      manual_sell_cents: body.manualSellCents ?? null,
      part_markup_bps: body.partMarkupBps ?? null,
      bin: "",
      reorder_point: 0,
      on_hand: 0,
      reserved: 0,
      gst_treatment: "inclusive" as const,
      active: 1,
    };
    const priced = await pricePart(db, fake);
    return redactInventoryCosts(user, {
      sellCents: priced.sellCents,
      source: priced.source,
      costCents: body.costCents,
      gstTreatment: "inclusive",
    });
  });

  app.post("/api/parts", async (request) => {
    const user = await actor(request);
    if (!permits(user, "stock.adjust")) throw new HttpError(403, "You do not have permission to do that.");
    const body = z
      .object({
        sku: z.string().nullish(),
        barcode: z.string().nullish(),
        name: z.string().min(1),
        models: z.string().nullish(),
        grade: z.string().nullish(),
        supplier: z.string().nullish(),
        categoryId: z.string().nullable().optional(),
        costCents: z.number().int().nonnegative(),
        manualSellCents: z.number().int().nonnegative().nullable().optional(),
        partMarkupBps: z.number().int().nullable().optional(),
        bin: z.string().nullish(),
        reorderPoint: z.number().int().nonnegative().optional(),
        gstTreatment: z.enum(["inclusive", "free", "out_of_scope"]).optional(),
      })
      .parse(request.body);
    if (body.manualSellCents != null && !permits(user, "manualSell.authorise")) throw new HttpError(403, "An owner or admin has to authorise a manual selling price.");
    let sku = (body.sku ?? "").trim().toUpperCase().replace(/[^A-Z0-9-]/g, "");
    if (!sku) {
      try {
        sku = await allocateSkuFromName(
          async (candidate) => Boolean(await one(db, `SELECT id FROM parts WHERE sku = $1 OR barcode = $1`, [candidate])),
          { name: body.name, models: body.models, grade: body.grade },
        );
      } catch {
        throw new HttpError(500, "Could not allocate a unique SKU. Try again.");
      }
    } else {
      const taken = await one(db, `SELECT id FROM parts WHERE sku = $1`, [sku]);
      if (taken) throw new HttpError(409, `SKU ${sku} is already in use.`);
    }
    const barcode = (body.barcode ?? "").trim() || sku;
    const barcodeTaken = await one(db, `SELECT id FROM parts WHERE barcode = $1`, [barcode]);
    if (barcodeTaken) throw new HttpError(409, `Barcode ${barcode} is already in use.`);
    const partId = id();
    await db.query(
      `INSERT INTO parts(id, sku, barcode, name, models, grade, supplier, category_id, cost_cents, manual_sell_cents, part_markup_bps, bin, reorder_point, gst_treatment)
       VALUES ($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,$12,$13,$14)`,
      [partId, sku, barcode, body.name, body.models ?? "", body.grade ?? "", body.supplier ?? "", body.categoryId ?? null, body.costCents, body.manualSellCents ?? null, body.partMarkupBps ?? null, body.bin ?? "", body.reorderPoint ?? 0, body.gstTreatment ?? "inclusive"],
    );
    const created = await one(db, `SELECT * FROM parts WHERE id = $1`, [partId]);
    const priced = created ? await pricePart(db, created as PartRow) : null;
    return redactInventoryCosts(user, {
      id: partId,
      sku,
      barcode,
      costCents: body.costCents,
      sellCents: priced?.sellCents ?? null,
      priceSource: priced?.source ?? null,
      partMarkupBps: body.partMarkupBps ?? null,
    });
  });

  app.patch("/api/parts/:id", async (request) => {
    const user = await actor(request);
    if (!permits(user, "stock.adjust")) throw new HttpError(403, "You do not have permission to do that.");
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z
      .object({
        costCents: z.number().int().nonnegative().optional(),
        manualSellCents: z.number().int().nonnegative().nullable().optional(),
        partMarkupBps: z.number().int().nullable().optional(),
        reorderPoint: z.number().int().nonnegative().optional(),
        bin: z.string().nullish(),
        supplier: z.string().nullish(),
        gstTreatment: z.enum(["inclusive", "free", "out_of_scope"]).optional(),
      })
      .parse(request.body);
    if (body.manualSellCents != null && !permits(user, "manualSell.authorise")) throw new HttpError(403, "An owner or admin has to authorise a manual selling price.");
    const part = await one<PartRow>(db, `SELECT * FROM parts WHERE id = $1`, [params.id]);
    if (!part) throw new HttpError(404, "Part not found.");
    await db.query(
      `UPDATE parts SET cost_cents = $2, manual_sell_cents = $3, part_markup_bps = $4, reorder_point = $5, bin = $6, supplier = $7, gst_treatment = $8 WHERE id = $1`,
      [
        params.id,
        body.costCents ?? num(part.cost_cents),
        body.manualSellCents === undefined ? part.manual_sell_cents : body.manualSellCents,
        body.partMarkupBps === undefined ? part.part_markup_bps : body.partMarkupBps,
        body.reorderPoint ?? num(part.reorder_point),
        body.bin ?? str(part.bin),
        body.supplier ?? str(part.supplier),
        body.gstTreatment ?? str(part.gst_treatment),
      ],
    );
    const updated = await one<PartRow>(db, `SELECT * FROM parts WHERE id = $1`, [params.id]);
    const priced = await pricePart(db, updated!);
    return redactInventoryCosts(user, {
      sellCents: priced.sellCents,
      source: priced.source,
      costCents: num(updated?.cost_cents),
      gstTreatment: updated?.gst_treatment,
    });
  });

  app.post("/api/parts/:id/stock", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z.object({ kind: z.enum(["receive", "count", "adjust", "return"]), qty: z.number().int(), note: z.string().nullish() }).parse(request.body);
    return adjustStock(db, user, params.id, body.kind, body.qty, body.note ?? "");
  });

  app.get("/api/stock/low", async (request) => {
    await actor(request);
    return { parts: await many(db, `SELECT * FROM parts WHERE active = 1 AND (on_hand - reserved) <= reorder_point`) };
  });

  app.get("/api/stock/movements", async (request) => {
    await actor(request);
    const partId = str((request.query as { partId?: string }).partId ?? "");
    return { movements: await many(db, partId ? `SELECT * FROM stock_movements WHERE part_id = $1 ORDER BY at DESC LIMIT 200` : `SELECT * FROM stock_movements ORDER BY at DESC LIMIT 200`, partId ? [partId] : []) };
  });

  app.get("/api/supplier-orders", async (request) => {
    await actor(request);
    try {
      const floor = await import("./shop-floor-pack.js");
      return floor.supplierOrdersBoard(db);
    } catch {
      return {
        orders: await many(db, `SELECT o.*, p.name AS part_name, j.number AS job_number FROM supplier_orders o JOIN parts p ON p.id = o.part_id LEFT JOIN jobs j ON j.id = o.job_id ORDER BY o.created_at DESC`),
      };
    }
  });

  app.post("/api/supplier-orders", async (request) => {
    const user = await actor(request);
    const body = z.object({ jobId: z.string().nullish(), partId: z.string(), supplier: z.string().min(1), qty: z.number().int().positive(), eta: z.string().nullish() }).parse(request.body);
    return createSupplierOrder(db, user, body);
  });

  app.post("/api/supplier-orders/:id/receive", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z.object({ qty: z.number().int().positive() }).parse(request.body);
    return receiveSupplier(db, user, params.id, body.qty, keyOf(request));
  });

  app.get("/api/pos/:id", async (request) => {
    await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const sale = await one(db, `SELECT * FROM pos_sales WHERE id = $1`, [params.id]);
    if (!sale) throw new HttpError(404, "Sale not found.");
    const lines = await linesFor(db, "pos_lines", "sale_id", params.id);
    return { sale, lines, totalCents: num(sale.total_cents), gstCents: num(sale.gst_cents), status: str(sale.status) };
  });

  app.post("/api/pos/scan", async (request) => {
    const user = await actor(request);
    const body = z.object({ saleId: z.string().nullish(), barcode: z.string(), presetId: z.string().nullish() }).parse(request.body);
    return posScan(db, user, body);
  });

  app.post("/api/pos/:id/pay", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z.object({ method: z.enum(["cash", "manual_terminal", "bank", "square"]) }).parse(request.body);
    return posPay(db, user, params.id, body.method, keyOf(request));
  });

  app.post("/api/store-credit", async (request) => {
    const user = await actor(request);
    const body = z.object({ customerId: z.string(), amountCents: z.number().int().positive(), note: z.string().nullish() }).parse(request.body);
    return issueStoreCredit(db, user, body.customerId, body.amountCents, body.note ?? "", keyOf(request));
  });

  app.post("/api/store-credit/redeem", async (request) => {
    const user = await actor(request);
    const body = z.object({ customerId: z.string(), amountCents: z.number().int().positive(), invoiceId: z.string().nullable().optional() }).parse(request.body);
    return redeemStoreCredit(db, user, body.customerId, body.amountCents, body.invoiceId ?? null, keyOf(request));
  });

  app.post("/api/jobs/:id/checks", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z.object({ itemId: z.string(), result: z.enum(["pass", "fail", "na"]), notes: z.string().nullish() }).parse(request.body);
    await recordCheck(db, user, params.id, body.itemId, body.result, body.notes ?? "");
    return { ok: true };
  });

  app.post("/api/jobs/:id/ready", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z.object({ exceptionReason: z.string().nullish() }).parse(request.body ?? {});
    const result = await markReady(db, user, params.id, body.exceptionReason);
    await pushNotification(db, {
      kind: "ready",
      title: `Ready · ${result.number}`,
      body: `${result.brand} ${result.model}`.trim(),
      href: `job:${result.jobId}`,
      dedupeKey: `ready:${result.jobId}:${result.number}`,
    });
    return result;
  });

  app.post("/api/jobs/:id/timers", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    return startTimer(db, user, params.id);
  });

  app.post("/api/timers/:id/:action", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string(), action: z.enum(["pause", "resume", "stop", "correct"]) }).parse(request.params);
    if (params.action === "pause") await pauseTimer(db, user, params.id);
    if (params.action === "resume") await resumeTimer(db, user, params.id);
    if (params.action === "stop") await stopTimer(db, user, params.id);
    if (params.action === "correct") {
      const body = z.object({ startedAt: z.string(), endedAt: z.string(), reason: z.string().min(1) }).parse(request.body);
      await correctTimer(db, user, params.id, body.startedAt, body.endedAt, body.reason);
    }
    return { ok: true };
  });

  app.post("/api/jobs/:id/handover", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z
      .object({ collectorName: z.string().min(1), accessories: z.string().nullish(), discrepancies: z.string().nullish(), balanceAcknowledged: z.boolean() })
      .parse(request.body);
    return handover(db, user, params.id, { collectorName: body.collectorName, accessories: body.accessories ?? "", discrepancies: body.discrepancies ?? "", balanceAcknowledged: body.balanceAcknowledged });
  });

  app.post("/api/warranty", async (request) => {
    const user = await actor(request);
    const body = z.object({ jobId: z.string(), invoiceId: z.string().nullish(), partId: z.string().nullish(), issue: z.string().min(1), assessment: z.string().nullish(), resolution: z.string().nullish() }).parse(request.body);
    const claimId = id();
    await db.query(`INSERT INTO warranty_claims(id, job_id, invoice_id, part_id, issue, assessment, resolution, created_at) VALUES ($1,$2,$3,$4,$5,$6,$7,$8)`, [
      claimId,
      body.jobId,
      body.invoiceId ?? null,
      body.partId ?? null,
      body.issue,
      body.assessment ?? "",
      body.resolution ?? "",
      nowIso(),
    ]);
    await audit(db, user.id, "warranty.create", "warranty", claimId, {});
    return { id: claimId };
  });

  app.post("/api/jobs/:id/uncollected", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z.object({ kind: z.string(), onDate: z.string().nullish(), note: z.string().nullish() }).parse(request.body);
    return recordQld(db, user, params.id, body);
  });

  app.get("/api/uncollected/reviews", async (request) => {
    const user = await actor(request);
    if (!permits(user, "reports.view")) throw new HttpError(403, "You do not have permission to do that.");
    await refreshQldTasks(db);
    return { tasks: await many(db, `SELECT t.*, j.number, j.tray, j.status FROM qld_tasks t JOIN jobs j ON j.id = t.job_id ORDER BY t.review_on`) };
  });

  app.get("/api/reports/profit", async (request) => {
    const user = await actor(request);
    if (!permits(user, "reports.view")) throw new HttpError(403, "You do not have permission to do that.");
    const query = request.query as { from?: string; to?: string };
    return profitReport(db, query.from ?? "2000-01-01T00:00:00.000Z", query.to ?? "2100-01-01T00:00:00.000Z");
  });

  app.post("/api/expenses", async (request) => {
    const user = await actor(request);
    if (!permits(user, "expenses.manage")) throw new HttpError(403, "You do not have permission to do that.");
    const body = z.object({ category: z.string().min(1), spentOn: z.string(), amountCents: z.number().int(), note: z.string().nullish() }).parse(request.body);
    const expenseId = id();
    await db.query(`INSERT INTO expenses(id, category, spent_on, amount_cents, note, created_at) VALUES ($1,$2,$3,$4,$5,$6)`, [expenseId, body.category, body.spentOn, body.amountCents, body.note ?? "", nowIso()]);
    return { id: expenseId };
  });

  app.get("/api/expenses", async (request) => {
    const user = await actor(request);
    if (!permits(user, "expenses.manage") && !permits(user, "reports.view")) throw new HttpError(403, "You do not have permission to do that.");
    return { expenses: await many(db, `SELECT * FROM expenses ORDER BY spent_on DESC`) };
  });

  app.post("/api/refurbished", async (request) => {
    const user = await actor(request);
    const nq = await import("./techbench-nq.js");
    const body = z
      .object({
        brand: z.string().nullish(),
        model: z.string(),
        storage: z.string().nullish(),
        colour: z.string().nullish(),
        condition: z.string().nullish(),
        purchaseCents: z.number().int().nonnegative(),
        imei: z.string().nullish(),
        serialNumber: z.string().nullish(),
        acquisitionSource: z.string().nullish(),
        acquiredOn: z.string().nullish(),
        proofOfPurchase: z.string().nullish(),
        sellerName: z.string().nullish(),
        sellerPhone: z.string().nullish(),
        sellerNotes: z.string().nullish(),
      })
      .parse(request.body);
    return nq.createRefurbUnit(db, user, {
      brand: body.brand ?? undefined,
      model: body.model,
      storage: body.storage ?? undefined,
      colour: body.colour ?? undefined,
      condition: body.condition ?? undefined,
      purchaseCents: body.purchaseCents,
      imei: body.imei ?? undefined,
      serialNumber: body.serialNumber ?? undefined,
      acquisitionSource: body.acquisitionSource ?? undefined,
      acquiredOn: body.acquiredOn ?? undefined,
      proofOfPurchase: body.proofOfPurchase ?? undefined,
      sellerName: body.sellerName ?? undefined,
      sellerPhone: body.sellerPhone ?? undefined,
      sellerNotes: body.sellerNotes ?? undefined,
    });
  });

  app.get("/api/refurbished", async (request) => {
    const user = await actor(request);
    const nq = await import("./techbench-nq.js");
    const q = z.object({ status: z.string().optional() }).parse(request.query);
    return nq.listRefurbUnits(db, user, q.status);
  });

  app.get("/api/refurbished/:id", async (request) => {
    const user = await actor(request);
    const nq = await import("./techbench-nq.js");
    const params = z.object({ id: z.string() }).parse(request.params);
    return nq.getRefurbUnit(db, user, params.id);
  });

  app.post("/api/refurbished/:id", async (request) => {
    const user = await actor(request);
    const nq = await import("./techbench-nq.js");
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z.record(z.unknown()).parse(request.body ?? {});
    return nq.patchRefurbUnit(db, user, params.id, body);
  });

  app.post("/api/refurbished/:id/list-for-sale", async (request) => {
    const user = await actor(request);
    const nq = await import("./techbench-nq.js");
    const params = z.object({ id: z.string() }).parse(request.params);
    await nq.transitionRefurbStatus(db, user, params.id, "ready_for_sale", "Listed for sale");
    return nq.ensureRefurbPartForSale(db, user, params.id);
  });

  app.post("/api/refurbished/:id/return", async (request) => {
    const user = await actor(request);
    const nq = await import("./techbench-nq.js");
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z.object({ reason: z.string(), faultNotes: z.string().nullish(), refundCents: z.number().int().nonnegative().optional() }).parse(request.body);
    return nq.createRefurbReturn(db, user, params.id, {
      reason: body.reason,
      faultNotes: body.faultNotes ?? undefined,
      refundCents: body.refundCents,
    });
  });

  app.get("/api/refurbished/:id/card.pdf", async (request, reply) => {
    const user = await actor(request);
    const nq = await import("./techbench-nq.js");
    const params = z.object({ id: z.string() }).parse(request.params);
    const bytes = await nq.deviceCardPdf(db, user, params.id);
    return sendPdf(reply, bytes, `device-card-${params.id}.pdf`);
  });

  app.get("/api/refurb/dashboard", async (request) => {
    const user = await actor(request);
    const nq = await import("./techbench-nq.js");
    return nq.refurbDashboard(db, user);
  });

  app.post("/api/admin/backup", async (request) => {
    const user = await actor(request);
    return createBackup(db, user, path.join(options.dataDir, "backups"));
  });

  app.post("/api/admin/restore-test", async (request) => {
    const user = await actor(request);
    const body = z.object({ backupId: z.string() }).parse(request.body);
    return restoreTest(db, user, body.backupId);
  });

  app.post("/api/jobs/:id/attachments", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const file = await request.file();
    if (!file) throw new HttpError(400, "Choose a file.");
    const allowed = new Set(["image/jpeg", "image/png", "image/webp", "application/pdf"]);
    if (!allowed.has(file.mimetype)) throw new HttpError(400, "Use a JPEG, PNG, WebP, or PDF.");
    const bytes = await file.toBuffer();
    const storageName = `${id()}${path.extname(file.filename || "").slice(0, 8) || ".bin"}`;
    const dir = path.join(options.dataDir, "files");
    await mkdir(dir, { recursive: true });
    await writeFile(path.join(dir, storageName), bytes);
    const attachmentId = id();
    const kind = str((request.query as { kind?: string }).kind ?? "photo");
    await db.query(`INSERT INTO attachments(id, job_id, kind, filename, mime, bytes, storage_name, created_at, actor_id) VALUES ($1,$2,$3,$4,$5,$6,$7,$8,$9)`, [
      attachmentId,
      params.id,
      kind,
      file.filename || "upload",
      file.mimetype,
      bytes.length,
      storageName,
      nowIso(),
      user.id,
    ]);
    return { id: attachmentId };
  });

  app.get("/api/attachments/:id", async (request, reply) => {
    await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const row = await one(db, `SELECT * FROM attachments WHERE id = $1`, [params.id]);
    if (!row) throw new HttpError(404, "File not found.");
    const bytes = await readFile(path.join(options.dataDir, "files", str(row.storage_name)));
    return reply.header("content-type", str(row.mime)).header("cache-control", "private, no-store").send(bytes);
  });

  async function sendPdf(reply: FastifyReply, bytes: Buffer, filename: string) {
    return reply.header("content-type", "application/pdf").header("content-disposition", `inline; filename="${filename}"`).send(bytes);
  }

  app.get("/api/jobs/:id/quote.pdf", async (request, reply) => {
    await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const bundle = await jobBundle(db, params.id);
    if (!bundle?.quote) throw new HttpError(404, "Quote not found.");
    const snapshot = bundle.job.terms_snapshot ? JSON.parse(str(bundle.job.terms_snapshot)) : null;
    const docSettings = await getQuoteDocumentSettings(db);
    const options = bundle.quote.id ? (await listQuoteOptions(db, str(bundle.quote.id))).options : [];
    const bytes = await documentPdf({
      shopName: str(bundle.shop.name),
      title: `Quote ${str(bundle.job.number)}`,
      subtitle: `${str(bundle.job.brand)} ${str(bundle.job.model)}`,
      meta: [
        `Promised ${bundle.job.promised_on ? str(bundle.job.promised_on) : "not set"}`,
        bundle.quote.expires_on ? `Expires ${str(bundle.quote.expires_on)}` : "",
      ].filter(Boolean),
      lines: (bundle.quote.lines as { description: string; qty: number; unitCents: number; kind?: string }[]).map((line) => ({
        description: line.description,
        qty: line.qty,
        amountCents: line.unitCents * line.qty,
        quality: docSettings.showPartQuality && /oled|lcd|genuine|aftermarket/i.test(line.description)
          ? line.description.match(/(soft oled|hard oled|lcd|genuine[^·]*|premium aftermarket|standard aftermarket)/i)?.[0]
          : undefined,
      })),
      totals: [
        { label: "Quote total", cents: bundle.quote.summary.totalCents },
        { label: "GST included", cents: bundle.quote.summary.gstCents },
        { label: "Diagnostic applied", cents: bundle.money.creditCents },
        { label: "Balance due", cents: bundle.money.squareRepairCents },
      ],
      notice: [snapshot?.dataLossNotice, snapshot?.refurbishedNotice].filter(Boolean).join("\n\n"),
      terms: snapshot?.terms || docSettings.termsText || undefined,
      shop: {
        phone: str(bundle.shop.phone ?? ""),
        email: str(bundle.shop.email ?? ""),
        address: str(bundle.shop.address ?? ""),
        abn: str(bundle.shop.abn ?? ""),
      },
      accentColor: docSettings.accentColor,
      footerText: docSettings.footerText,
      warrantyText: docSettings.warrantyText,
      options: options.map((o) => ({
        label: o.label,
        description: o.description,
        totalCents: o.totalCents,
        recommended: o.recommended,
        selected: o.selected,
      })),
      customer: {
        name: bundle.customer ? str(bundle.customer.name) : "",
        phone: bundle.customer ? str(bundle.customer.phone ?? "") : "",
        email: bundle.customer ? str(bundle.customer.email ?? "") : "",
      },
      device: {
        brand: str(bundle.job.brand),
        model: str(bundle.job.model),
        fault: str(bundle.job.fault || bundle.job.brief || ""),
      },
      revision: num(bundle.quote.version),
      issueDate: bundle.quote.issued_at ? str(bundle.quote.issued_at).slice(0, 10) : undefined,
      expiryDate: bundle.quote.expires_on ? str(bundle.quote.expires_on) : undefined,
      estimatedMinutes: docSettings.showDuration ? options.find((o) => o.selected)?.estimatedMinutes : undefined,
      acceptance: true,
    });
    return sendPdf(reply, bytes, `${str(bundle.job.number)}-quote.pdf`);
  });

  app.get("/api/jobs/:id/invoice.pdf", async (request, reply) => {
    await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const bundle = await jobBundle(db, params.id);
    if (!bundle?.invoice) throw new HttpError(404, "Invoice not found.");
    const bytes = await documentPdf({
      shopName: str(bundle.shop.name),
      title: `Invoice ${str(bundle.job.number)}`,
      subtitle: `${str(bundle.job.brand)} ${str(bundle.job.model)}`,
      meta: [],
      lines: (bundle.invoice.lines as { description: string; qty: number; unitCents: number }[]).map((line) => ({
        description: line.description,
        qty: line.qty,
        amountCents: line.unitCents * line.qty,
      })),
      totals: [
        { label: "Total", cents: num(bundle.invoice.total_cents) },
        { label: "GST included", cents: num(bundle.invoice.gst_cents) },
        { label: "Balance due", cents: bundle.money.squareRepairCents },
      ],
    });
    return sendPdf(reply, bytes, `${str(bundle.job.number)}-invoice.pdf`);
  });

  app.get("/api/jobs/:id/receipt.pdf", async (request, reply) => {
    await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const bundle = await jobBundle(db, params.id);
    if (!bundle) throw new HttpError(404, "Job not found.");
    const payments = (bundle.payments as { kind: string; amount_cents: number; status: string; method: string; created_at?: string }[]).filter(
      (row) => row.status === "confirmed",
    );
    const paid = payments.reduce((sum, row) => sum + num(row.amount_cents), 0);
    const linesSource =
      (bundle.invoice?.lines as { description: string; qty: number; unitCents: number }[] | undefined) ??
      (bundle.quote?.summary?.lines as { description: string; qty: number; unitCents: number }[] | undefined) ??
      (bundle.quote?.lines as { description: string; qty: number; unitCents: number }[] | undefined) ??
      [];
    const bytes = await documentPdf({
      shopName: str(bundle.shop.name),
      title: `Receipt ${str(bundle.job.number)}`,
      subtitle: `${str(bundle.customer?.name ?? "Customer")} · ${str(bundle.job.brand)} ${str(bundle.job.model)}`,
      meta: [
        `Status: ${str(bundle.job.status)}`,
        ...payments.map(
          (row) =>
            `Paid ${formatAud(num(row.amount_cents))} · ${row.kind} · ${row.method}${row.created_at ? ` · ${String(row.created_at).slice(0, 16).replace("T", " ")}` : ""}`,
        ),
      ],
      lines: linesSource.map((line) => ({
        description: line.description,
        qty: line.qty,
        amountCents: line.unitCents * line.qty,
      })),
      totals: [
        { label: "Paid", cents: paid },
        { label: "Balance due", cents: Math.max(0, (bundle.money.repairDueCents ?? 0) + (bundle.money.diagnosticDueCents ?? 0)) },
      ],
      notice: "Thank you. Keep this receipt with your device.",
    });
    return sendPdf(reply, bytes, `${str(bundle.job.number)}-receipt.pdf`);
  });

  app.get("/api/jobs/:id/label.pdf", async (request, reply) => {
    await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const bundle = await jobBundle(db, params.id);
    if (!bundle) throw new HttpError(404, "Job not found.");
    const code = jobBarcodePayload(str(bundle.job.number));
    if (!isJobBarcode(code)) throw new HttpError(500, "Job number is not a barcode.");
    const shop = await setting(db, "shop", DEFAULT_SHOP);
    const bytes = await labelPdf({ ...LABEL_JOB, title: (shop.name || "").trim() || "Workshop", code, lines: [`${str(bundle.job.brand)} ${str(bundle.job.model)}`, bundle.job.tray ? `Tray ${str(bundle.job.tray)}` : "No tray"] });
    return sendPdf(reply, bytes, `${code}.pdf`);
  });

  app.get("/api/jobs/:id/test-label.pdf", async (request, reply) => {
    await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const bundle = await jobBundle(db, params.id);
    if (!bundle) throw new HttpError(404, "Job not found.");
    const checks = (bundle.checks as { label: string; result: string | null }[]).filter((item) => item.result).map((item) => `${item.label}: ${item.result}`);
    const bytes = await labelPdf({ ...LABEL_TEST, title: "Device test", code: str(bundle.job.number), lines: checks.slice(0, 3) });
    return sendPdf(reply, bytes, `${str(bundle.job.number)}-test.pdf`);
  });

  app.get("/api/parts/:id/label.pdf", async (request, reply) => {
    await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const part = await one(db, `SELECT * FROM parts WHERE id = $1`, [params.id]);
    if (!part) throw new HttpError(404, "Part not found.");
    const bytes = await labelPdf({ ...LABEL_JOB, title: str(part.name), code: str(part.sku), lines: [str(part.bin)] });
    return sendPdf(reply, bytes, `${str(part.sku)}.pdf`);
  });

  app.get("/api/labels/bin/:code.pdf", async (request, reply) => {
    await actor(request);
    const params = z.object({ code: z.string() }).parse(request.params);
    const bytes = await labelPdf({ ...LABEL_JOB, title: "Bin", code: params.code, lines: [] });
    return sendPdf(reply, bytes, `bin-${params.code}.pdf`);
  });

  app.get("/api/refurbished/:id/label.pdf", async (request, reply) => {
    await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    try {
      const { refurbLabelPdf } = await import("./techbench-nq.js");
      const bytes = await refurbLabelPdf(db, params.id);
      return sendPdf(reply, bytes, `refurb.pdf`);
    } catch {
      const unit = await one(db, `SELECT * FROM refurbished_units WHERE id = $1`, [params.id]);
      if (!unit) throw new HttpError(404, "Handset not found.");
      const bytes = await labelPdf({
        ...LABEL_REFURB,
        title: str(unit.model),
        code: str(unit.stock_code || unit.id).slice(0, 12),
        lines: [str(unit.storage), str(unit.condition)],
      });
      return sendPdf(reply, bytes, `refurb.pdf`);
    }
  });

  app.get("/board", async (request, reply) => {
    const existing = cookieValue(request.headers.cookie, BOARD_COOKIE);
    const claim = await claimBoardDisplay(db, existing);
    reply.header(
      "Set-Cookie",
      `${BOARD_COOKIE}=${encodeURIComponent(claim.cookie)}; Path=/; HttpOnly; SameSite=Lax; Max-Age=31536000`,
    );
    if (!claim.display.paired) {
      const shop = await setting(db, "shop", DEFAULT_SHOP);
      return reply
        .type("text/html")
        .send(waitingBoardPairHtml({ shopName: (shop.name || "").trim() || "Workshop", code: claim.display.code }));
    }
    const layout = str((request.query as { layout?: string }).layout ?? "full");
    const host = request.headers.host ? `${request.protocol}://${request.headers.host}` : `http://127.0.0.1:${process.env.PORT ?? 4781}`;
    const board = await boardPublicPayload(db, layout, host);
    return reply.type("text/html").send(waitingBoardHtml(board));
  });

  app.get("/w/:number", async (request, reply) => {
    const params = z.object({ number: z.string() }).parse(request.params);
    const snap = await publicWaitPage(db, decodeURIComponent(params.number));
    if (!snap) return reply.code(404).type("text/html").send("<!doctype html><p>Job not found.</p>");
    return reply.type("text/html").send(`<!doctype html><html><head><meta charset="utf-8"/><meta name="viewport" content="width=device-width,initial-scale=1"/>
<title>${snap.number} · wait</title>
<style>body{font-family:Segoe UI,system-ui,sans-serif;background:#0b1016;color:#f4f6f8;margin:0;padding:32px}
main{max-width:28rem;margin:auto}.wait{font-size:2.4rem;font-weight:700;color:#9ed0ff;margin:16px 0}
.meta{opacity:.7}</style></head><body><main>
<p class="meta">${snap.shopName}</p>
<h1>${snap.number}</h1>
<p>${snap.device}</p>
<div class="wait">${snap.waitLabel}</div>
<p class="meta">${snap.promisedOn ? `Promise ${snap.promisedOn}` : ""}${snap.partsEta ? ` · Parts ${snap.partsEta}` : ""}${snap.tray ? ` · Tray ${snap.tray}` : ""}</p>
</main></body></html>`);
  });

  app.get("/api/board/session", async (request) => {
    const session = await boardSessionFromCookie(db, cookieValue(request.headers.cookie, BOARD_COOKIE));
    if (!session) return { paired: false, code: null };
    return { paired: session.paired, code: session.code, name: session.name, id: session.id };
  });

  app.get("/api/board", async (request) => {
    await actor(request);
    return waitingBoard(db);
  });

  app.get("/api/board/displays", async (request) => {
    await actor(request);
    return listBoardDisplays(db);
  });

  app.post("/api/board/pair", async (request) => {
    const user = await actor(request);
    const body = z.object({ code: z.string().min(4), name: z.string().nullish() }).parse(request.body);
    return pairBoardDisplay(db, user, body.code, body.name);
  });

  app.post("/api/board/displays/:id/revoke", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    return revokeBoardDisplay(db, user, params.id);
  });

  app.get("/api/appointments", async (request) => {
    await actor(request);
    const day = str((request.query as { day?: string }).day ?? "");
    return listAppointments(db, day || undefined);
  });

  app.get("/api/agenda", async (request) => {
    await actor(request);
    const day = str((request.query as { day?: string }).day ?? "");
    return dayAgenda(db, day || undefined);
  });

  app.get("/api/tech-board", async (request) => {
    await actor(request);
    return techWorkload(db);
  });

  app.post("/api/payments/:id/confirm-deposit", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    return confirmPendingDeposit(db, user, params.id);
  });

  app.post("/api/jobs/:id/deposit", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z.object({ amountCents: z.number().int().positive(), method: z.string().default("cash") }).parse(request.body);
    return takeDeposit(db, user, params.id, body.amountCents, body.method, keyOf(request));
  });

  app.post("/api/jobs/:id/parts-order", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z
      .object({
        sku: z.string().nullish(),
        description: z.string().min(1),
        qty: z.number().int().positive().optional(),
        supplier: z.string().nullish(),
        eta: z.string().nullish(),
      })
      .parse(request.body);
    return requestPartReorder(db, user, params.id, body);
  });

  app.post("/api/jobs/:id/warranty/reopen", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z.object({ issue: z.string().min(1) }).parse(request.body);
    return reopenWarrantyJob(db, user, params.id, body.issue);
  });

  app.get("/api/customers/duplicates", async (request) => {
    const user = await actor(request);
    const q = z.object({ customerId: z.string().optional() }).parse(request.query ?? {});
    return findDuplicateCustomers(db, user, q.customerId);
  });

  app.post("/api/customers/merge", async (request) => {
    const user = await actor(request);
    const body = z.object({ keepId: z.string(), mergeId: z.string() }).parse(request.body);
    return mergeCustomers(db, user, body.keepId, body.mergeId);
  });

  app.get("/api/fault-chips", async (request) => {
    await actor(request);
    return getFaultChips(db);
  });

  app.put("/api/fault-chips", async (request) => {
    const user = await actor(request);
    const body = z.object({ chips: z.array(z.string()) }).parse(request.body);
    return saveFaultChips(db, user, body.chips);
  });

  app.get("/api/board/quiet-hours", async (request) => {
    await actor(request);
    return getBoardQuietHours(db);
  });

  app.put("/api/board/quiet-hours", async (request) => {
    const user = await actor(request);
    const body = z
      .object({
        enabled: z.boolean(),
        start: z.string().nullish(),
        end: z.string().nullish(),
        message: z.string().nullish(),
      })
      .parse(request.body);
    return saveBoardQuietHours(db, user, body);
  });

  app.get("/api/reports/accounting.csv", async (request, reply) => {
    const user = await actor(request);
    const q = request.query as { from?: string; to?: string };
    const result = await accountingExport(db, user, q.from, q.to);
    return reply
      .header("content-type", "text/csv; charset=utf-8")
      .header("content-disposition", `attachment; filename="workshop-accounting-${result.from}.csv"`)
      .send(result.csv);
  });

  app.get("/api/reports/accounting", async (request) => {
    const user = await actor(request);
    const q = request.query as { from?: string; to?: string };
    return accountingExport(db, user, q.from, q.to);
  });

  app.get("/api/experience/brief", async (request) => {
    await actor(request);
    return experienceBrief(db);
  });

  app.get("/api/home", async (request) => {
    await actor(request);
    const day = str((request.query as { day?: string }).day ?? "");
    return homeDashboard(db, day || undefined);
  });

  app.get("/api/home/calendar", async (request) => {
    await actor(request);
    const start = str((request.query as { start?: string }).start ?? "");
    return homeWeekCalendar(db, start || undefined);
  });

  app.post("/api/quotes/soft", async (request) => {
    const user = await actor(request);
    const body = z
      .object({
        customerId: z.string().nullish(),
        customer: z.object({ name: z.string(), phone: z.string().nullish(), email: z.string().nullish() }).optional(),
        deviceType: z.enum(["phone", "tablet", "laptop", "desktop"]),
        brand: z.string(),
        model: z.string(),
        imei: z.string().nullish(),
        serialNumber: z.string().nullish(),
        fault: z.string(),
        damage: z.string().nullish(),
        accessories: z.string().nullish(),
        expiresInDays: z.number().int().positive().optional(),
      })
      .parse(request.body);
    return createSoftQuote(db, user, body);
  });

  app.post("/api/jobs/:id/convert-ticket", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z
      .object({
        depositCents: z.number().int().nonnegative().optional(),
        depositMethod: z.string().nullish(),
      })
      .parse(request.body ?? {});
    return convertQuoteToTicket(db, user, params.id, body);
  });

  app.get("/api/checklist-templates", async (request) => {
    await actor(request);
    return listChecklistTemplates(db);
  });

  app.put("/api/checklist-templates", async (request) => {
    const user = await actor(request);
    const body = z.record(z.array(z.object({ phase: z.string(), label: z.string() }))).parse(request.body);
    return saveChecklistTemplates(db, user, body);
  });

  app.post("/api/jobs/:id/checks/seed", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z.object({ templateKey: z.string().default("general") }).parse(request.body ?? {});
    return seedJobChecklist(db, user, params.id, body.templateKey);
  });

  app.post("/api/jobs/:id/checks/add", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z.object({ label: z.string().min(1), phase: z.string().nullish() }).parse(request.body);
    return addChecklistItem(db, user, params.id, body.label, body.phase);
  });

  app.get("/api/photo-prompts", async (request) => {
    await actor(request);
    return photoPrompts();
  });

  app.get("/api/inventory", async (request) => {
    const user = await actor(request);
    const q = request.query as { q?: string; model?: string; lowOnly?: string; limit?: string; offset?: string };
    const page = parseListPagination(q, { defaultLimit: 300, maxLimit: 500 });
    return inventoryBrowse(db, user, {
      q: q.q,
      model: q.model,
      lowOnly: q.lowOnly === "1" || q.lowOnly === "true",
      limit: page.limit,
      offset: page.offset,
    });
  });

  app.get("/api/inventory/reorder-suggestions", async (request) => {
    const user = await actor(request);
    if (!permits(user, "inventory.view") && !permits(user, "stock.adjust")) {
      throw new HttpError(403, "You do not have permission to view reorder suggestions.");
    }
    const q = request.query as { days?: string; limit?: string };
    const { reorderSuggestions } = await import("./reorder-suggestions.js");
    return reorderSuggestions(db, {
      days: q.days ? Number(q.days) : undefined,
      limit: q.limit ? Number(q.limit) : undefined,
    });
  });

  app.get("/api/storage-locations", async (request) => {
    await actor(request);
    const locs = await import("./inventory-locations.js");
    const q = request.query as { all?: string };
    return locs.listLocations(db, { activeOnly: !(q.all === "1" || q.all === "true") });
  });

  app.post("/api/storage-locations", async (request) => {
    const user = await actor(request);
    if (!permits(user, "stock.adjust")) throw new HttpError(403, "You do not have permission to do that.");
    const locs = await import("./inventory-locations.js");
    const body = z
      .object({
        code: z.string().min(1),
        name: z.string().min(1),
        kind: z.enum(["store", "room", "cabinet", "shelf", "drawer", "bin"]),
        parentId: z.string().nullish(),
        active: z.boolean().optional(),
      })
      .parse(request.body);
    return locs.upsertLocation(db, {
      code: body.code,
      name: body.name,
      kind: body.kind,
      parentId: body.parentId ?? null,
      active: body.active,
    });
  });

  app.patch("/api/storage-locations/:id", async (request) => {
    const user = await actor(request);
    if (!permits(user, "stock.adjust")) throw new HttpError(403, "You do not have permission to do that.");
    const locs = await import("./inventory-locations.js");
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z
      .object({
        code: z.string().min(1),
        name: z.string().min(1),
        kind: z.enum(["store", "room", "cabinet", "shelf", "drawer", "bin"]),
        parentId: z.string().nullish(),
        active: z.boolean().optional(),
      })
      .parse(request.body);
    return locs.upsertLocation(db, {
      id: params.id,
      code: body.code,
      name: body.name,
      kind: body.kind,
      parentId: body.parentId ?? null,
      active: body.active,
    });
  });

  app.post("/api/parts/:id/location", async (request) => {
    const user = await actor(request);
    if (!permits(user, "stock.adjust")) throw new HttpError(403, "You do not have permission to do that.");
    const locs = await import("./inventory-locations.js");
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z.object({ locationId: z.string().nullable() }).parse(request.body);
    return locs.assignPartLocation(db, params.id, body.locationId);
  });

  app.get("/api/suppliers", async (request) => {
    await actor(request);
    return listSuppliers(db);
  });

  app.post("/api/suppliers", async (request) => {
    const user = await actor(request);
    const body = z
      .object({ name: z.string().min(1), phone: z.string().nullish(), email: z.string().nullish(), notes: z.string().nullish() })
      .parse(request.body);
    return saveSupplier(db, user, body);
  });

  app.post("/api/stocktake/start", async (request) => {
    const user = await actor(request);
    return startStocktake(db, user);
  });

  app.get("/api/stocktake/active", async (request) => {
    await actor(request);
    return getActiveStocktake(db);
  });

  app.post("/api/stocktake/:id/count", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z.object({ partId: z.string(), countedQty: z.number().int().nonnegative() }).parse(request.body);
    return recordStocktakeCount(db, user, params.id, body.partId, body.countedQty);
  });

  app.post("/api/stocktake/:id/apply", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    return applyStocktake(db, user, params.id);
  });

  app.get("/api/inbox", async (request) => {
    await actor(request);
    return snapshotInbox(db);
  });

  app.get("/api/notifications", async (request) => {
    const user = await actor(request);
    const since = str((request.query as { since?: string }).since ?? "");
    return listNotifications(db, user.id, since || undefined);
  });

  app.post("/api/notifications/:id/read", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const { markNotificationRead } = await import("./shop-features.js");
    return markNotificationRead(db, user.id, params.id);
  });

  app.post("/api/notifications/read-all", async (request) => {
    const user = await actor(request);
    const { markAllNotificationsRead } = await import("./shop-features.js");
    return markAllNotificationsRead(db, user.id);
  });

  app.get("/api/walk-ins", async (request) => {
    await actor(request);
    return listWalkIns(db);
  });

  app.post("/api/walk-ins", async (request) => {
    const user = await actor(request);
    const body = z.object({ name: z.string().min(1), phone: z.string().nullish(), device: z.string().nullish(), note: z.string().nullish() }).parse(request.body);
    return createWalkIn(db, user, body);
  });

  app.post("/api/walk-ins/:id/convert", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const walkIn = await getWalkIn(db, params.id);
    const job = await createJob(db, user, {
      customer: { name: str(walkIn.name), phone: str(walkIn.phone) },
      deviceType: "phone",
      brand: "Unknown",
      model: str(walkIn.device) || "Device",
      fault: str(walkIn.note) || "Walk-in",
      intakeMode: "assessment",
    });
    await markWalkInConverted(db, params.id, job.id);
    return job;
  });

  app.post("/api/walk-ins/:id/dismiss", async (request) => {
    await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    return dismissWalkIn(db, params.id);
  });

  app.get("/api/trade-ins", async (request) => {
    await actor(request);
    return listTradeIns(db);
  });

  app.post("/api/trade-ins", async (request) => {
    const user = await actor(request);
    const body = z
      .object({
        customerName: z.string().min(1),
        customerPhone: z.string().nullish(),
        model: z.string().min(1),
        imei: z.string().nullish(),
        grade: z.string().min(1),
        payoutCents: z.number().int(),
        note: z.string().nullish(),
      })
      .parse(request.body);
    return createTradeIn(db, user, body);
  });

  app.post("/api/trade-ins/:id/to-part", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z
      .object({ sku: z.string().nullish(), costCents: z.number().int().nonnegative().optional(), bin: z.string().nullish() })
      .parse(request.body ?? {});
    return convertTradeInToPart(db, user, params.id, body);
  });

  app.put("/api/jobs/:id/parts-eta", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z.object({ eta: z.string().min(1), note: z.string().nullish() }).parse(request.body);
    return setPartsEta(db, user, params.id, body.eta, body.note);
  });

  app.get("/api/presets", async (request) => {
    await actor(request);
    const model = str((request.query as { model?: string }).model ?? "");
    return listPresets(db, model || undefined);
  });

  app.post("/api/presets", async (request) => {
    const user = await actor(request);
    const body = z
      .object({
        id: z.string().nullish(),
        deviceModel: z.string().min(1),
        repairType: z.string().min(1),
        partGrade: z.string().nullish(),
        labourCents: z.number().int().nonnegative(),
        estimatedMinutes: z.number().int().nonnegative(),
      })
      .parse(request.body);
    return upsertPreset(db, user, body);
  });

  app.delete("/api/presets/:id", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    return deletePreset(db, user, params.id);
  });

  app.get("/api/reports/cash-up", async (request) => {
    const user = await actor(request);
    const day = str((request.query as { day?: string }).day ?? brisbaneToday());
    return cashUp(db, user, day);
  });

  app.get("/api/reports/dead-stock", async (request) => {
    const user = await actor(request);
    const days = Number((request.query as { days?: string }).days ?? "90");
    return deadStock(db, user, Number.isFinite(days) ? days : 90);
  });

  app.get("/api/reports/tech-throughput", async (request) => {
    const user = await actor(request);
    const days = Number((request.query as { days?: string }).days ?? "7");
    return techThroughput(db, user, Number.isFinite(days) ? days : 7);
  });

  app.post("/api/parts/import", async (request) => {
    const user = await actor(request);
    const body = z.object({ csv: z.string().min(1) }).parse(request.body);
    return importPartsCsv(db, user, body.csv);
  });

  app.get("/api/trays", async (request) => {
    await actor(request);
    return trayMap(db);
  });

  app.get("/api/uncollected/calendar", async (request) => {
    const user = await actor(request);
    await refreshQldTasks(db);
    return uncollectedCalendar(db, user);
  });

  app.post("/api/jobs/:id/warranty", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z.object({ issue: z.string().min(1) }).parse(request.body);
    return createWarrantyFromJob(db, user, params.id, body.issue);
  });

  app.get("/api/whos-next", async (request) => {
    await actor(request);
    return whosNext(db);
  });

  app.get("/api/promise-load", async (request) => {
    await actor(request);
    const date = str((request.query as { date?: string }).date ?? brisbaneToday());
    return promiseLoad(db, date);
  });

  app.post("/api/intake/lookup", async (request) => {
    await actor(request);
    const body = z.object({ raw: z.string().min(1) }).parse(request.body);
    return lookupIntake(db, body.raw);
  });

  app.post("/api/jobs/:id/status-link", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const proto = str(request.headers["x-forwarded-proto"] ?? "http");
    const host = str(request.headers.host ?? "127.0.0.1:4781");
    const base = process.env.CUSTOMER_PUBLIC_URL ?? `${proto}://${host}`;
    return createStatusLink(db, user, params.id, base);
  });

  app.get("/s/:token", async (request, reply) => {
    const params = z.object({ token: z.string() }).parse(request.params);
    const snap = await statusSnapshot(db, params.token);
    if (!snap) return reply.code(404).type("text/html").send(statusPageHtml({ state: "missing" }));
    return reply.type("text/html").send(statusPageHtml(snap));
  });

  app.get("/api/public-attachments/:id", async (request, reply) => {
    const params = z.object({ id: z.string() }).parse(request.params);
    const row = await publicAttachmentMeta(db, params.id);
    if (!row) throw new HttpError(404, "Photo not found.");
    const file = path.join(options.dataDir, "attachments", str(row.storage_name));
    const bytes = await readFile(file);
    return reply.type(str(row.mime)).send(bytes);
  });

  app.get("/api/models/knowledge", async (request) => {
    await actor(request);
    const model = str((request.query as { model?: string }).model ?? "");
    if (!model) throw new HttpError(400, "Pass a model.");
    return getKnowledge(db, model);
  });

  app.put("/api/models/knowledge", async (request) => {
    const user = await actor(request);
    const body = z
      .object({ deviceModel: z.string().min(1), body: z.string().min(1), gotchas: z.string().nullish(), torqueNotes: z.string().nullish() })
      .parse(request.body);
    return saveKnowledge(db, user, body);
  });

  app.get("/api/parts/:id/conflicts", async (request) => {
    await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const model = str((request.query as { model?: string }).model ?? "");
    return partConflicts(db, params.id, model || undefined);
  });

  app.post("/api/jobs/:id/quote/reissue", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    return reissueQuote(db, user, params.id);
  });

  app.get("/api/jobs/:id/quote/explain", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    return redactInventoryCosts(user, await enrichJobMoney(db, params.id));
  });

  app.get("/api/reports/cash-drift", async (request) => {
    const user = await actor(request);
    const day = str((request.query as { day?: string }).day ?? brisbaneToday());
    return cashDrift(db, user, day);
  });

  app.get("/api/health/detail", async (request) => {
    await actor(request);
    return healthDetail(db, options.dataDir);
  });

  app.get("/api/health/export", async (request) => {
    const user = await actor(request);
    return exportHealthDiagnostics(db, user, options.dataDir);
  });

  app.post("/api/failover/export", async (request) => {
    const user = await actor(request);
    return exportFailover(db, user, path.join(options.dataDir, "failover"));
  });

  app.get("/api/print-queue", async (request) => {
    await actor(request);
    return listPrintQueue(db);
  });

  app.post("/api/print-queue", async (request) => {
    const user = await actor(request);
    const body = z.object({ kind: z.string(), jobId: z.string().nullish(), path: z.string(), label: z.string() }).parse(request.body);
    return enqueuePrint(db, user, body);
  });

  app.post("/api/print-queue/:id/:action", async (request) => {
    await actor(request);
    const params = z.object({ id: z.string(), action: z.enum(["done", "failed", "queued", "cancelled"]) }).parse(request.params);
    return markPrint(db, params.id, params.action);
  });

  app.post("/api/print-queue/clear-pending", async (request) => {
    const user = await actor(request);
    return clearPendingPrints(db, user);
  });

  app.get("/api/sms-templates", async (request) => {
    await actor(request);
    return getSmsTemplates(db);
  });

  app.put("/api/sms-templates", async (request) => {
    const user = await actor(request);
    const body = z
      .object({
        quote: z.string(),
        parts_delay: z.string(),
        ready: z.string(),
        eta_update: z.string().nullish(),
      })
      .parse(request.body);
    const current = await getSmsTemplates(db);
    return saveSmsTemplates(db, user, {
      quote: body.quote,
      parts_delay: body.parts_delay,
      ready: body.ready,
      eta_update: body.eta_update ?? current.eta_update,
    });
  });

  app.get("/api/handover-script", async (request) => {
    await actor(request);
    return getHandoverScript(db);
  });

  app.get("/api/shift/:kind", async (request) => {
    await actor(request);
    const params = z.object({ kind: z.enum(["open", "close"]) }).parse(request.params);
    const checklist = await shiftChecklist(db, params.kind);
    const latest = await latestShift(db);
    return { ...checklist, ...latest };
  });

  app.post("/api/shift/:kind", async (request) => {
    const user = await actor(request);
    const params = z.object({ kind: z.enum(["open", "close"]) }).parse(request.params);
    const body = z.object({ checked: z.array(z.string()), note: z.string().nullish() }).parse(request.body);
    return completeShift(db, user, params.kind, body.checked, body.note);
  });

  // ── Ops Complete 2.0.16 ──────────────────────────────────────────────
  app.get("/api/sms/health", async (request) => {
    await actor(request);
    return smsHealth(db);
  });

  app.get("/api/jobs/:id/sms", async (request) => {
    await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    return recentJobSms(db, params.id);
  });

  app.get("/api/ladder-auto", async (request) => {
    await actor(request);
    return getLadderAuto(db);
  });

  app.put("/api/ladder-auto", async (request) => {
    const user = await actor(request);
    const body = z.object({ enabled: z.boolean() }).parse(request.body);
    return setLadderAuto(db, user, body.enabled);
  });

  app.post("/api/ladder-auto/run", async (request) => {
    const user = await actor(request);
    return runDueLadderAutos(db, user);
  });

  app.post("/api/jobs/:id/ladder-opt-out", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z.object({ optOut: z.boolean() }).parse(request.body);
    return setJobLadderOptOut(db, user, params.id, body.optOut);
  });

  app.get("/api/supplier-orders/:id/po.pdf", async (request, reply) => {
    await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const po = await supplierPoPdf(db, params.id);
    return reply
      .header("content-type", "application/pdf")
      .header("content-disposition", `inline; filename="${po.filename}"`)
      .send(po.bytes);
  });

  app.get("/api/parts-eta/digest", async (request) => {
    await actor(request);
    return partsExpectedDigest(db);
  });

  app.get("/api/reports/commission", async (request) => {
    const user = await actor(request);
    const q = request.query as { from?: string; to?: string };
    const to = str(q.to ?? brisbaneToday());
    const from = str(q.from ?? brisbaneToday());
    return commissionReport(db, user, from, to);
  });

  app.post("/api/users/:id/commission", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z.object({ commissionBps: z.number().int().nonnegative().max(5000) }).parse(request.body);
    return setUserCommission(db, user, params.id, body.commissionBps);
  });

  app.post("/api/jobs/:id/customer-portal", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const proto = str(request.headers["x-forwarded-proto"] ?? "http");
    const host = str(request.headers["x-forwarded-host"] ?? request.headers.host ?? `127.0.0.1:${process.env.PORT ?? 4781}`);
    const baseUrl = `${proto}://${host}`;
    return createCustomerPortal(db, user, params.id, baseUrl);
  });

  app.post("/api/jobs/:id/customer-display", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const proto = str(request.headers["x-forwarded-proto"] ?? "http");
    const host = str(request.headers["x-forwarded-host"] ?? request.headers.host ?? `127.0.0.1:${process.env.PORT ?? 4781}`);
    const baseUrl = `${proto}://${host}`;
    const created = await createCustomerDisplay(db, user, params.id, baseUrl);
    const qrDataUrl = await QRCode.toDataURL(created.url, { margin: 1, width: 240 });
    return { ...created, qrDataUrl };
  });

  app.post("/api/jobs/:id/customer-display/clear", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    return clearCustomerDisplayForJob(db, user, params.id);
  });

  app.get("/d/:token", async (request, reply) => {
    const params = z.object({ token: z.string() }).parse(request.params);
    const snap = await displaySnapshot(db, params.token);
    return reply.type("text/html").send(displayPageHtml(snap));
  });

  app.post("/d/:token/sign", async (request, reply) => {
    const params = z.object({ token: z.string() }).parse(request.params);
    const contentType = str(request.headers["content-type"]);
    let signerName = "";
    let image = "";
    let decision: "approve" | "decline" | undefined;
    if (contentType.includes("application/json")) {
      const body = z
        .object({
          signerName: z.string(),
          imageBase64: z.string(),
          decision: z.enum(["approve", "decline"]).optional(),
        })
        .parse(request.body);
      signerName = body.signerName;
      image = body.imageBase64;
      decision = body.decision;
    } else {
      const body =
        typeof request.body === "object" && request.body
          ? (request.body as Record<string, string>)
          : Object.fromEntries(new URLSearchParams(String(request.body ?? "")));
      signerName = str(body.signerName ?? "");
      image = str(body.image ?? body.imageBase64 ?? "");
      const picked = str(body.decision ?? "");
      decision = picked === "approve" || picked === "decline" ? picked : undefined;
    }
    if (decision !== "decline" && !PNG.test(image)) throw new HttpError(400, "Sign in the box before submitting.");
    await consumeCustomerDisplay(db, params.token, {
      signerName,
      imageBase64: image || "data:image/png;base64,iVBORw0KGgo=",
      decision,
    });
    return reply.type("text/html").send(displayPageHtml(await displaySnapshot(db, params.token)));
  });

  app.get("/p/:token", async (request, reply) => {
    const params = z.object({ token: z.string() }).parse(request.params);
    const snap = await portalSnapshot(db, params.token);
    return reply.type("text/html").send(portalPageHtml(snap));
  });

  app.post("/p/:token/approve", async (request, reply) => {
    const params = z.object({ token: z.string() }).parse(request.params);
    await portalApprove(db, params.token);
    return reply.type("text/html").send(portalPageHtml(await portalSnapshot(db, params.token)));
  });

  app.post("/p/:token/decline", async (request, reply) => {
    const params = z.object({ token: z.string() }).parse(request.params);
    await portalDecline(db, params.token);
    return reply.type("text/html").send(portalPageHtml(await portalSnapshot(db, params.token)));
  });

  app.post("/p/:token/deposit", async (request, reply) => {
    const params = z.object({ token: z.string() }).parse(request.params);
    const body =
      typeof request.body === "object" && request.body
        ? (request.body as Record<string, string>)
        : Object.fromEntries(new URLSearchParams(String(request.body ?? "")));
    await portalDeposit(db, params.token, {
      amountDollars: Number(body.amountDollars ?? 0),
      method: str(body.method ?? "transfer"),
      payerName: str(body.payerName ?? "Customer"),
    });
    return reply.type("text/html").send(portalPageHtml(await portalSnapshot(db, params.token)));
  });

  app.get("/api/approvals", async (request) => {
    const user = await actor(request);
    const { listPendingApprovals } = await import("./approvals.js");
    return listPendingApprovals(db, user);
  });

  app.post("/api/approvals", async (request) => {
    const user = await actor(request);
    const { createApprovalRequest } = await import("./approvals.js");
    const body = z
      .object({
        kind: z.string().min(1),
        recordType: z.string().min(1),
        recordId: z.string().min(1),
        recordVersion: z.string().optional(),
        payload: z.record(z.unknown()).optional(),
        reason: z.string().optional(),
        impactCents: z.number().int().optional(),
        expiresMinutes: z.number().int().positive().optional(),
      })
      .parse(request.body ?? {});
    return createApprovalRequest(db, user, body);
  });

  app.post("/api/approvals/:id/decide", async (request) => {
    const user = await actor(request);
    const { decideApproval } = await import("./approvals.js");
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z.object({ decision: z.enum(["approved", "denied"]) }).parse(request.body ?? {});
    return decideApproval(db, user, params.id, body.decision);
  });

  app.get("/api/consent/terms", async (request) => {
    const user = await actor(request);
    const { listConsentTerms } = await import("./consent.js");
    return listConsentTerms(db, user);
  });

  app.get("/api/consent/warnings", async (request) => {
    const user = await actor(request);
    const query = z
      .object({ includeInactive: z.union([z.literal("1"), z.literal("true"), z.literal("0"), z.literal("false")]).optional() })
      .parse(request.query ?? {});
    const { listConsentWarnings } = await import("./consent.js");
    return listConsentWarnings(db, user, {
      includeInactive: query.includeInactive === "1" || query.includeInactive === "true",
    });
  });

  app.post("/api/consent/warnings", async (request) => {
    const user = await actor(request);
    const body = z
      .object({
        id: z.string().optional(),
        title: z.string().min(1),
        description: z.string().min(1),
        shortDescription: z.string().optional(),
        deviceCategories: z.array(z.string()).optional(),
        repairServices: z.array(z.string()).optional(),
        conditionFlags: z.array(z.string()).optional(),
        mandatory: z.boolean().optional(),
        requireAck: z.boolean().optional(),
        displayOrder: z.number().int().optional(),
        active: z.boolean().optional(),
      })
      .parse(request.body ?? {});
    const { upsertConsentWarning } = await import("./consent.js");
    return upsertConsentWarning(db, user, body);
  });

  app.put("/api/consent/warnings/:id", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string().min(1) }).parse(request.params);
    const body = z
      .object({
        title: z.string().min(1),
        description: z.string().min(1),
        shortDescription: z.string().optional(),
        deviceCategories: z.array(z.string()).optional(),
        repairServices: z.array(z.string()).optional(),
        conditionFlags: z.array(z.string()).optional(),
        mandatory: z.boolean().optional(),
        requireAck: z.boolean().optional(),
        displayOrder: z.number().int().optional(),
        active: z.boolean().optional(),
      })
      .parse(request.body ?? {});
    const { upsertConsentWarning } = await import("./consent.js");
    return upsertConsentWarning(db, user, { ...body, id: params.id });
  });

  app.delete("/api/consent/warnings/:id", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string().min(1) }).parse(request.params);
    const { deactivateConsentWarning } = await import("./consent.js");
    return deactivateConsentWarning(db, user, params.id);
  });

  app.get("/api/jobs/:id/consents", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string().min(1) }).parse(request.params);
    const { listJobConsents } = await import("./consent.js");
    return listJobConsents(db, user, params.id);
  });

  app.post("/api/jobs/:id/consents", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string().min(1) }).parse(request.params);
    const body = z
      .object({
        consentType: z.enum([
          "intake",
          "diagnostic",
          "repair_authorisation",
          "revised_scope",
          "additional_charges",
          "collection",
          "custom",
        ]),
        method: z.enum(["square_terminal", "qr_web", "local_pad", "customer_display"]).optional(),
        quoteId: z.string().optional(),
        signerName: z.string().optional(),
        deviceCategory: z.string().optional(),
        conditionFlags: z.array(z.string()).optional(),
        repairServices: z.array(z.string()).optional(),
        expiresInHours: z.number().int().min(1).max(168).optional(),
      })
      .parse(request.body ?? {});
    const { createConsentRequest } = await import("./consent.js");
    const created = await createConsentRequest(db, user, { jobId: params.id, ...body });
    const { buildConsentSigningLink } = await import("./customer-public-url.js");
    const proto = str(request.headers["x-forwarded-proto"] ?? "http");
    const host = str(request.headers.host ?? `127.0.0.1:${process.env.PORT ?? "4781"}`);
    const link = await buildConsentSigningLink(created.signingToken, {
      requestProto: proto,
      requestHost: host,
    });
    return {
      ...created,
      signingUrl: link.signingUrl,
      qrDataUrl: link.qrDataUrl,
      publicConfigured: link.publicConfigured,
      localOnly: link.localOnly,
      smsAllowed: link.smsAllowed,
    };
  });

  app.get("/api/customer-portal", async (request) => {
    await actor(request);
    const { resolveCustomerPublicBase } = await import("./customer-public-url.js");
    const base = resolveCustomerPublicBase();
    return {
      publicConfigured: base.publicConfigured,
      localOnly: base.localOnly,
      baseUrl: base.publicConfigured ? base.baseUrl : null,
      hint: base.publicConfigured
        ? "Customer phones can reach consent links using CUSTOMER_PUBLIC_URL."
        : "Set CUSTOMER_PUBLIC_URL to a public HTTPS origin (tunnel or reverse proxy). Until then, QR links only work on the workshop LAN.",
    };
  });

  app.post("/api/consents/:id/cancel", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string().min(1) }).parse(request.params);
    const { cancelConsentRequest } = await import("./consent.js");
    return cancelConsentRequest(db, user, params.id);
  });

  app.post("/api/jobs/:id/consents/terminal", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string().min(1) }).parse(request.params);
    const body = z
      .object({
        consentType: z.enum([
          "intake",
          "diagnostic",
          "repair_authorisation",
          "revised_scope",
          "additional_charges",
          "collection",
          "custom",
        ]),
        deviceId: z.string().optional(),
        title: z.string().optional(),
        body: z.string().optional(),
        deviceCategory: z.string().optional(),
        conditionFlags: z.array(z.string()).optional(),
      })
      .parse(request.body ?? {});
    const { requestConsentWithTerminalFallback } = await import("./consent-terminal.js");
    return requestConsentWithTerminalFallback(db, user, { jobId: params.id, ...body });
  });

  app.post("/api/consents/:id/terminal-sync", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string().min(1) }).parse(request.params);
    const { syncTerminalConsentAction } = await import("./consent-terminal.js");
    return syncTerminalConsentAction(db, user, params.id);
  });

  app.get("/api/public/consent/:token", async (request) => {
    const params = z.object({ token: z.string().min(10) }).parse(request.params);
    const { getPublicConsentByToken } = await import("./consent.js");
    return getPublicConsentByToken(db, params.token);
  });

  app.post("/api/public/consent/:token/sign", async (request) => {
    const params = z.object({ token: z.string().min(10) }).parse(request.params);
    const body = z
      .object({
        signerName: z.string().min(2),
        signatureImage: z.string().min(32),
        acknowledgements: z.array(z.string()).optional(),
      })
      .parse(request.body ?? {});
    const { submitPublicConsentSignature } = await import("./consent.js");
    return submitPublicConsentSignature(db, params.token, { ...body, dataDir: options.dataDir });
  });

  app.get("/api/consents/:id/pdf", async (request, reply) => {
    const user = await actor(request);
    const params = z.object({ id: z.string().min(1) }).parse(request.params);
    const { getConsentPdfBuffer } = await import("./consent.js");
    const pdf = await getConsentPdfBuffer(db, user, params.id, options.dataDir);
    reply.header("content-type", "application/pdf");
    reply.header("content-disposition", `inline; filename="consent-${params.id}.pdf"`);
    return reply.send(pdf);
  });

  app.get("/consent/:token", async (request, reply) => {
    const params = z.object({ token: z.string().min(10) }).parse(request.params);
    const { getPublicConsentByToken } = await import("./consent.js");
    try {
      const payload = await getPublicConsentByToken(db, params.token);
      const doc = payload.document as {
        jobNumber?: string;
        device?: string;
        fault?: string;
        consentType?: string;
        repairScope?: string[];
        pricing?: {
          totalCents?: number;
          estimated?: boolean;
          currency?: string;
          lines?: Array<{ description?: string; qty?: number; lineCents?: number; kind?: string }>;
        } | null;
        terms?: { title?: string; body?: string; legalReviewNote?: string };
        warnings?: Array<{ id: string; title: string; description: string; requireAck?: boolean }>;
      };
      const shop = await setting(db, "shop", { name: "TechBench NQ" } as Record<string, string>);
      const shopName = str((shop as { name?: string }).name || "TechBench NQ");
      const warningsHtml = (doc.warnings ?? [])
        .map(
          (w) =>
            `<label class="ack"><input type="checkbox" name="ack" value="${escapeHtml(w.id)}" /> <strong>${escapeHtml(w.title)}</strong><br/><span>${escapeHtml(w.description)}</span></label>`,
        )
        .join("\n");
      const linesHtml = (doc.pricing?.lines ?? [])
        .map((line) => {
          const amount = ((num(line.lineCents) || 0) / 100).toFixed(2);
          return `<div class="line"><span>${escapeHtml(str(line.description))} × ${escapeHtml(String(line.qty ?? 1))}</span><span>$${amount}</span></div>`;
        })
        .join("\n");
      const totalCents = num(doc.pricing?.totalCents);
      const pricingHtml = doc.pricing
        ? `<h2>${doc.pricing.estimated ? "Estimated charges" : "Agreed charges"}</h2>
  <div class="pricebox">${linesHtml || "<p class='note'>Itemised lines unavailable.</p>"}
  <div class="total"><span>Total (AUD)</span><strong>$${(totalCents / 100).toFixed(2)}</strong></div>
  <p class="note">${doc.pricing.estimated ? "Estimate only — final charges may change after diagnosis." : "Bound to the quote version shown on this consent."}</p>
  </div>`
        : `<h2>Charges</h2><p class="note">No priced quote is attached to this ${escapeHtml(doc.consentType || "consent")} request.</p>`;
      const scopeHtml =
        (doc.repairScope ?? []).length > 0
          ? `<h2>Repair scope</h2><ul>${(doc.repairScope ?? []).map((s) => `<li>${escapeHtml(s)}</li>`).join("")}</ul>`
          : "";
      const html = `<!doctype html>
<html lang="en-AU"><head><meta charset="utf-8"/><meta name="viewport" content="width=device-width,initial-scale=1"/>
<title>Repair consent · ${escapeHtml(shopName)}</title>
<style>
body{font-family:Segoe UI,Inter,system-ui,sans-serif;background:#10151C;color:#E8EDF4;margin:0;padding:16px}
.card{background:#19212B;border:1px solid #293443;border-radius:12px;padding:16px;max-width:640px;margin:0 auto}
.brand{font-size:13px;letter-spacing:.04em;text-transform:uppercase;color:#F08460;margin:0 0 6px}
h1{font-size:22px;margin:0 0 8px}h2{font-size:16px;margin:18px 0 8px;color:#F08460}
p,li,span{font-size:14px;color:#94A3B8;line-height:1.45}
.ack{display:block;background:#222C37;border-radius:10px;padding:12px;margin:8px 0;color:#E8EDF4}
.pricebox{background:#222C37;border-radius:10px;padding:12px}
.line{display:flex;justify-content:space-between;gap:12px;padding:6px 0;border-bottom:1px solid #293443;color:#E8EDF4;font-size:14px}
.total{display:flex;justify-content:space-between;margin-top:10px;font-size:16px;color:#E8EDF4}
canvas{width:100%;height:180px;background:#fff;border-radius:8px;touch-action:none}
button{min-height:44px;border:0;border-radius:10px;padding:10px 16px;font-size:15px;margin-right:8px;margin-top:10px}
.primary{background:#F08460;color:#10151C;font-weight:600}
.secondary{background:#222C37;color:#E8EDF4}
.err{color:#EF4444;margin-top:8px}
.note{font-size:12px;color:#94A3B8}
</style></head><body>
<div class="card">
  <p class="brand">${escapeHtml(shopName)}</p>
  <h1>Repair consent</h1>
  <p>Ticket ${escapeHtml(doc.jobNumber || "")} · ${escapeHtml(doc.device || "")}</p>
  <p>${escapeHtml(doc.fault || "")}</p>
  ${scopeHtml}
  ${pricingHtml}
  <h2>${escapeHtml(doc.terms?.title || "Terms")}</h2>
  <pre style="white-space:pre-wrap;font-size:13px;color:#E8EDF4;background:#222C37;padding:12px;border-radius:8px">${escapeHtml(doc.terms?.body || payload.termsBody)}</pre>
  <p class="note">${escapeHtml(doc.terms?.legalReviewNote || "")}</p>
  <h2>Warnings</h2>
  <form id="f">${warningsHtml || "<p class='note'>No additional warnings for this repair.</p>"}
  <label class="ack"><input type="checkbox" name="ack" value="consent_statement" /> <strong>I authorise this repair consent</strong><br/><span>I have read the terms and warnings above and agree to proceed as described.</span></label>
  <h2>Your name</h2>
  <input id="name" required style="width:100%;min-height:40px;border-radius:8px;border:1px solid #293443;background:#10151C;color:#E8EDF4;padding:8px"/>
  <h2>Signature</h2>
  <canvas id="pad" width="600" height="180"></canvas>
  <div>
    <button type="button" class="secondary" id="clear">Clear signature</button>
    <button type="button" class="secondary" id="decline">Decline</button>
    <button type="submit" class="primary">Submit consent</button>
  </div>
  <p class="err" id="err"></p>
  <p class="note">Secure one-time link · expires ${escapeHtml(payload.expiresAt)}</p>
  </form>
</div>
<script>
const c=document.getElementById('pad'),x=c.getContext('2d');let drawing=false,last=null;x.strokeStyle='#111';x.lineWidth=2;x.lineCap='round';
function pos(e){const r=c.getBoundingClientRect();const t=e.touches?e.touches[0]:e;return{x:(t.clientX-r.left)*c.width/r.width,y:(t.clientY-r.top)*c.height/r.height}}
function start(e){drawing=true;last=pos(e);e.preventDefault()}
function move(e){if(!drawing)return;const p=pos(e);x.beginPath();x.moveTo(last.x,last.y);x.lineTo(p.x,p.y);x.stroke();last=p;e.preventDefault()}
function end(){drawing=false}
c.addEventListener('mousedown',start);c.addEventListener('mousemove',move);window.addEventListener('mouseup',end);
c.addEventListener('touchstart',start,{passive:false});c.addEventListener('touchmove',move,{passive:false});c.addEventListener('touchend',end);
document.getElementById('clear').onclick=()=>x.clearRect(0,0,c.width,c.height);
document.getElementById('decline').onclick=()=>{document.querySelector('.card').innerHTML='<h1>Consent declined</h1><p>No signature was submitted. Please return the device to staff.</p>';};
document.getElementById('f').onsubmit=async(e)=>{
  e.preventDefault();
  const err=document.getElementById('err');err.textContent='';
  const blank=document.createElement('canvas');blank.width=c.width;blank.height=c.height;
  if(c.toDataURL()===blank.toDataURL()){err.textContent='Please sign before submitting.';return}
  const acknowledgements=[...document.querySelectorAll('input[name=ack]:checked')].map(i=>i.value);
  const required=[...document.querySelectorAll('input[name=ack]')];
  if(required.some(i=>!i.checked)){err.textContent='Acknowledge every listed warning and the consent statement.';return}
  const res=await fetch('/api/public/consent/${params.token}/sign',{method:'POST',headers:{'content-type':'application/json'},body:JSON.stringify({signerName:document.getElementById('name').value,signatureImage:c.toDataURL('image/png'),acknowledgements})});
  const json=await res.json().catch(()=>({}));
  if(!res.ok){err.textContent=json.error||'Could not submit consent.';return}
  document.querySelector('.card').innerHTML='<h1>Consent received</h1><p>Thank you. You can hand the device back to the workshop.</p>';
};
</script></body></html>`;
      return reply.type("text/html").send(html);
    } catch (error) {
      if (error instanceof HttpError) {
        return reply.code(error.status).type("text/html").send(`<!doctype html><html><body style="font-family:sans-serif;background:#10151C;color:#E8EDF4;padding:24px"><h1>Consent link unavailable</h1><p>${escapeHtml(error.message)}</p></body></html>`);
      }
      throw error;
    }
  });

  app.get("/api/business-mode", async (request) => {
    await actor(request);
    const { getBusinessMode } = await import("./business-modes.js");
    return getBusinessMode(db);
  });

  app.put("/api/business-mode", async (request) => {
    const user = await actor(request);
    const { saveBusinessMode } = await import("./business-modes.js");
    const body = z
      .object({
        operatingMode: z.enum(["home_workshop", "small_shop", "retail", "multi_location"]).optional(),
        modules: z.record(z.boolean()).optional(),
      })
      .parse(request.body ?? {});
    return saveBusinessMode(db, user, body as any);
  });

  app.get("/api/training-mode", async (request) => {
    const user = await actor(request);
    const { getTrainingMode } = await import("./training-mode.js");
    return getTrainingMode(db, user);
  });

  app.put("/api/training-mode", async (request) => {
    const user = await actor(request);
    const { saveTrainingMode } = await import("./training-mode.js");
    const body = z
      .object({
        enabled: z.boolean().optional(),
        bannerText: z.string().optional(),
      })
      .parse(request.body ?? {});
    return saveTrainingMode(db, user, body);
  });

  app.post("/api/training-mode/reset", async (request) => {
    const user = await actor(request);
    const { resetTrainingDatabase } = await import("./training-isolation.js");
    return resetTrainingDatabase(user);
  });

  app.get("/api/cash-register/settings", async (request) => {
    await actor(request);
    const cash = await import("./cash-register.js");
    return cash.getCashRegisterSettings(db);
  });

  app.put("/api/cash-register/settings", async (request) => {
    const user = await actor(request);
    const cash = await import("./cash-register.js");
    const body = z.object({ required: z.boolean().optional() }).parse(request.body ?? {});
    return cash.saveCashRegisterSettings(db, user, body);
  });

  app.get("/api/cash-register/session", async (request) => {
    await actor(request);
    const cash = await import("./cash-register.js");
    return { session: await cash.getOpenCashSession(db) };
  });

  app.post("/api/cash-register/open", async (request) => {
    const user = await actor(request);
    const cash = await import("./cash-register.js");
    const body = z
      .object({
        openingFloatCents: z.number().int(),
        locationId: z.string().nullable().optional(),
        notes: z.string().optional(),
      })
      .parse(request.body ?? {});
    return cash.openCashSession(db, user, body);
  });

  app.post("/api/cash-register/move", async (request) => {
    const user = await actor(request);
    const cash = await import("./cash-register.js");
    const body = z
      .object({
        kind: z.enum(["sale", "refund", "add", "remove"]),
        amountCents: z.number().int().positive(),
        reason: z.string().optional(),
        paymentId: z.string().optional(),
      })
      .parse(request.body ?? {});
    return cash.recordCashMovement(db, user, body);
  });

  app.post("/api/cash-register/close", async (request) => {
    const user = await actor(request);
    const cash = await import("./cash-register.js");
    const body = z
      .object({
        countedCents: z.number().int(),
        notes: z.string().optional(),
      })
      .parse(request.body ?? {});
    return cash.closeCashSession(db, user, body);
  });

  // Public website integration (Bearer integration token — not employee sessions).
  app.post("/api/public/estimates/repair", async (request) => {
    const pub = await import("./public-api.js");
    const stored = await pub.assertWebsiteToken(db, request.headers.authorization);
    if (!stored.publishEstimates) throw new HttpError(403, "Repair estimates are not published.");
    const body = z
      .object({
        brand: z.string().min(1),
        model: z.string().min(1),
        service: z.string().min(1),
        quality: z.string().optional(),
      })
      .parse(request.body ?? {});
    return pub.publicRepairEstimate(db, body);
  });

  app.post("/api/public/contact", async (request) => {
    const pub = await import("./public-api.js");
    const stored = await pub.assertWebsiteToken(db, request.headers.authorization);
    if (!stored.publishContact) throw new HttpError(403, "Contact enquiries are not published.");
    const body = z
      .object({
        name: z.string().min(1),
        phone: z.string().optional(),
        email: z.string().optional(),
        message: z.string().min(1),
      })
      .parse(request.body ?? {});
    return pub.publicContactEnquiry(db, body);
  });

  app.get("/api/public/refurb", async (request) => {
    const pub = await import("./public-api.js");
    const stored = await pub.assertWebsiteToken(db, request.headers.authorization);
    if (!stored.publishRefurbListings) throw new HttpError(403, "Refurbished listings are not published.");
    return pub.publicRefurbListings(db);
  });

  app.get("/api/website-integration", async (request) => {
    await actor(request);
    const web = await import("./website-integration.js");
    return web.getWebsiteIntegration(db);
  });

  app.put("/api/website-integration", async (request) => {
    const user = await actor(request);
    const web = await import("./website-integration.js");
    const body = z
      .object({
        enabled: z.boolean().optional(),
        publishEstimates: z.boolean().optional(),
        publishBuybackEstimates: z.boolean().optional(),
        publishBookings: z.boolean().optional(),
        publishContact: z.boolean().optional(),
        publishRefurbListings: z.boolean().optional(),
        webhookUrl: z.string().optional(),
        rotateToken: z.boolean().optional(),
        rotateWebhookSecret: z.boolean().optional(),
      })
      .parse(request.body ?? {});
    return web.saveWebsiteIntegration(db, user, body);
  });

  app.get("/api/email-settings", async (request) => {
    await actor(request);
    const email = await import("./email-integration.js");
    return email.getEmailSettings(db);
  });

  app.put("/api/email-settings", async (request) => {
    const user = await actor(request);
    const email = await import("./email-integration.js");
    const body = z
      .object({
        enabled: z.boolean().optional(),
        provider: z.enum(["smtp", "resend", "sendgrid", "none"]).optional(),
        fromName: z.string().optional(),
        fromEmail: z.string().optional(),
        smtpHost: z.string().optional(),
        smtpPort: z.number().int().optional(),
        smtpUser: z.string().optional(),
        smtpPassword: z.string().optional(),
        apiKey: z.string().optional(),
        simulateWhenUnconfigured: z.boolean().optional(),
      })
      .parse(request.body ?? {});
    return email.saveEmailSettings(db, user, body);
  });

  app.get("/api/workstations", async (request) => {
    await actor(request);
    const ws = await import("./workstations.js");
    return ws.listWorkstations(db);
  });

  app.post("/api/workstations", async (request) => {
    const user = await actor(request);
    const ws = await import("./workstations.js");
    const body = z
      .object({
        id: z.string().optional(),
        name: z.string().min(1),
        kind: z.enum(["owner", "front_counter", "repair_bench", "inventory", "customer_kiosk"]),
        locationId: z.string().nullable().optional(),
        defaultScreen: z.string().optional(),
        inactivityLockSeconds: z.number().int().optional(),
        touchscreen: z.boolean().optional(),
        squareTerminalId: z.string().nullable().optional(),
        printerQuote: z.string().nullable().optional(),
        printerReceipt: z.string().nullable().optional(),
        printerLabel: z.string().nullable().optional(),
        active: z.boolean().optional(),
      })
      .parse(request.body ?? {});
    return ws.upsertWorkstation(db, user, body);
  });

  app.get("/api/auth/me/mfa", async (request) => {
    const user = await actor(request);
    const mfa = await import("./mfa-optional.js");
    return mfa.getMfaStatus(db, user);
  });

  app.post("/api/auth/me/mfa/begin", async (request) => {
    const user = await actor(request);
    const mfa = await import("./mfa-optional.js");
    return mfa.beginMfaEnrol(db, user);
  });

  app.post("/api/auth/me/mfa/confirm", async (request) => {
    const user = await actor(request);
    const mfa = await import("./mfa-optional.js");
    const body = z.object({ code: z.string().min(6).max(6) }).parse(request.body ?? {});
    return mfa.confirmMfaEnrol(db, user, body.code);
  });

  app.post("/api/auth/me/mfa/disable", async (request) => {
    const user = await actor(request);
    const mfa = await import("./mfa-optional.js");
    const body = z.object({ code: z.string().min(6).max(6) }).parse(request.body ?? {});
    return mfa.disableMfa(db, user, body.code);
  });

  app.get("/api/privacy/retention", async (request) => {
    await actor(request);
    const privacy = await import("./privacy-retention.js");
    return privacy.getRetentionPolicy(db);
  });

  app.put("/api/privacy/retention", async (request) => {
    const user = await actor(request);
    const privacy = await import("./privacy-retention.js");
    const body = z
      .object({
        customerInactiveYears: z.number().int().optional(),
        devicePhotosDaysAfterHandover: z.number().int().optional(),
        removeDevicePasscodesDaysAfterHandover: z.number().int().optional(),
        softDeleteCustomers: z.boolean().optional(),
      })
      .parse(request.body ?? {});
    return privacy.saveRetentionPolicy(db, user, body);
  });

  app.get("/api/break-even", async (request) => {
    const user = await actor(request);
    const be = await import("./break-even.js");
    return be.breakEvenDashboard(db, user);
  });

  app.put("/api/break-even", async (request) => {
    const user = await actor(request);
    const be = await import("./break-even.js");
    const body = z
      .object({
        monthlyFixedCostsCents: z.number().int().optional(),
        desiredPersonalIncomeCents: z.number().int().optional(),
        averageRepairSellCents: z.number().int().optional(),
        averagePartsCostCents: z.number().int().optional(),
        averageVariableCostCents: z.number().int().optional(),
        desiredContributionPerRepairCents: z.number().int().optional(),
        monthlyRevenueTargetCents: z.number().int().optional(),
        monthlyRepairVolumeTarget: z.number().int().optional(),
        scenario: z.enum(["home_workshop", "retail_store"]).optional(),
      })
      .parse(request.body ?? {});
    const assumptions = await be.saveBreakEvenAssumptions(db, user, body);
    return { assumptions, calculation: be.computeBreakEven(assumptions) };
  });

  app.get("/api/backup/schedule", async (request) => {
    await actor(request);
    return getBackupSchedule(db);
  });

  app.put("/api/backup/schedule", async (request) => {
    const user = await actor(request);
    const body = z
      .object({ enabled: z.boolean().optional(), everyHours: z.number().int().optional(), copyToPath: z.string().nullish() })
      .parse(request.body);
    return setBackupSchedule(db, user, body);
  });

  app.get("/api/backups", async (request) => {
    await actor(request);
    return listBackups(db);
  });

  app.post("/api/backups/run", async (request) => {
    const user = await actor(request);
    return runScheduledBackup(db, user, options.dataDir);
  });

  app.get("/api/backups/:id/download", async (request, reply) => {
    await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const file = await downloadBackup(db, params.id);
    return reply
      .header("content-type", "application/json")
      .header("content-disposition", `attachment; filename="${file.filename}"`)
      .send(file.body);
  });

  app.post("/api/users/:id/shop", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z.object({ shopId: z.string().nullable() }).parse(request.body);
    return assignUserShop(db, user, params.id, body.shopId);
  });

  app.post("/api/parts/:id/shop", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z.object({ shopId: z.string().nullable() }).parse(request.body);
    return setPartShop(db, user, params.id, body.shopId);
  });

  app.get("/api/shops/stock", async (request) => {
    await actor(request);
    return shopStockSummary(db);
  });

  app.get("/api/part-rmas", async (request) => {
    await actor(request);
    return listPartRmas(db);
  });

  app.post("/api/part-rmas", async (request) => {
    const user = await actor(request);
    const body = z
      .object({
        partId: z.string(),
        jobId: z.string().nullish(),
        qty: z.number().int().positive(),
        reason: z.string().min(1),
        supplier: z.string().nullish(),
      })
      .parse(request.body);
    return createPartRma(db, user, body);
  });

  app.post("/api/part-rmas/:id/resolve", async (request) => {
    const user = await actor(request);
    const params = z.object({ id: z.string() }).parse(request.params);
    const body = z.object({ resolution: z.enum(["credited", "replaced", "rejected"]) }).parse(request.body);
    return resolvePartRma(db, user, params.id, body.resolution);
  });

  app.get("/api/reports/weekly", async (request) => {
    const user = await actor(request);
    const days = Number((request.query as { days?: string }).days ?? "7") || 7;
    return weeklyRevenueReport(db, user, days);
  });

  app.get("/api/tour", async (request) => {
    await actor(request);
    return getTour(db);
  });

  app.post("/api/demo/seed", async (request) => {
    const user = await actor(request);
    return seedDemoShop(db, user);
  });

  startOpsTimers(db, options.dataDir, async () => {
    const owner = await one(db, `SELECT id, name, email, role FROM users WHERE role = 'owner' AND active = 1 LIMIT 1`);
    if (!owner) return null;
    return { id: str(owner.id), name: str(owner.name), email: str(owner.email), role: str(owner.role) as Actor["role"] };
  });

  if (staffUi) {
    app.setNotFoundHandler(async (request, reply) => {
      const url = request.url.split("?")[0] ?? "";
      if (url.startsWith("/api") || url.startsWith("/c/") || url === "/health") {
        return reply.code(404).send({ error: "Not found." });
      }
      return reply.sendFile("index.html");
    });
  }

  return app;
}
