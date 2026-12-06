import { can } from "@workshop/domain";
import type { Db } from "./db.js";
import { permits, DEFAULT_SQUARE,
  HttpError,
  audit,
  id,
  many,
  nowIso,
  one,
  putSetting,
  setting,
  str,
  type Actor,
  type SquareSettings, } from "./util.js";

export type SquareCredentials = SquareSettings & {
  accessToken: string;
  locationId: string;
  environment: "sandbox" | "production";
};

const EMPTY_CREDS = {
  accessToken: "",
  locationId: "",
  environment: "sandbox" as const,
};

function maskSecret(value: string) {
  const raw = value.trim();
  if (!raw) return { configured: false as const, hint: "" };
  if (raw.length <= 4) return { configured: true as const, hint: "****" };
  return { configured: true as const, hint: `••••${raw.slice(-4)}` };
}

function keepOrReplace(incoming: string | undefined, existing: string) {
  if (incoming == null) return existing;
  const trimmed = incoming.trim();
  if (!trimmed || trimmed.includes("•") || trimmed === "****") return existing;
  return trimmed;
}

export async function getSquareCredentials(db: Db): Promise<SquareCredentials> {
  const square = await setting(db, "square", { ...DEFAULT_SQUARE, ...EMPTY_CREDS } as SquareCredentials);
  const accessToken = square.accessToken || process.env.SQUARE_ACCESS_TOKEN || "";
  const locationId = square.locationId || process.env.SQUARE_LOCATION_ID || "";
  const environment =
    square.environment ||
    (process.env.SQUARE_ENV === "production" ? "production" : "sandbox");
  return {
    accountVerifiedAt: square.accountVerifiedAt ?? null,
    terminalTestedAt: square.terminalTestedAt ?? null,
    accessToken,
    locationId,
    environment: environment === "production" ? "production" : "sandbox",
  };
}

export function squareHost(environment: "sandbox" | "production") {
  return environment === "production"
    ? "https://connect.squareup.com"
    : "https://connect.squareupsandbox.com";
}

export async function squareLiveConfigured(db: Db) {
  const creds = await getSquareCredentials(db);
  return Boolean(creds.accessToken) && creds.environment === "production";
}

export async function liveTerminalEnabled(db: Db) {
  const creds = await getSquareCredentials(db);
  return (
    Boolean(creds.accessToken) &&
    creds.environment === "production" &&
    Boolean(creds.accountVerifiedAt) &&
    Boolean(creds.terminalTestedAt)
  );
}

export async function squarePublicStatus(db: Db) {
  const creds = await getSquareCredentials(db);
  const devices = await many(
    db,
    `SELECT id, name, sandbox, paired_at, status, device_code, code_id, location_id FROM square_devices ORDER BY paired_at DESC`,
  );
  return {
    mode: creds.accessToken ? (creds.environment === "production" ? "live" : "sandbox") : "not configured",
    liveTerminalEnabled: await liveTerminalEnabled(db),
    locationId: creds.locationId,
    environment: creds.environment,
    accountVerifiedAt: creds.accountVerifiedAt,
    terminalTestedAt: creds.terminalTestedAt,
    ...maskSecret(creds.accessToken),
    devices: devices.map((row) => ({
      id: str(row.id),
      name: str(row.name),
      sandbox: numish(row.sandbox) === 1,
      pairedAt: str(row.paired_at),
      status: str(row.status || (row.id ? "paired" : "pending")),
      deviceCode: row.device_code ? str(row.device_code) : null,
      codeId: row.code_id ? str(row.code_id) : null,
      locationId: row.location_id ? str(row.location_id) : null,
    })),
  };
}

function numish(value: unknown) {
  return typeof value === "number" ? value : Number(value ?? 0);
}

export async function updateSquareCredentials(
  db: Db,
  actor: Actor,
  input: {
    accessToken?: string;
    locationId?: string;
    environment?: "sandbox" | "production";
    clearToken?: boolean;
  },
) {
  if (!permits(actor, "square.manage")) throw new HttpError(403, "You do not have permission to manage Square.");
  const current = await getSquareCredentials(db);
  const next: SquareCredentials = {
    accountVerifiedAt: current.accountVerifiedAt,
    terminalTestedAt: current.terminalTestedAt,
    accessToken: input.clearToken ? "" : keepOrReplace(input.accessToken, current.accessToken),
    locationId: input.locationId != null ? input.locationId.trim() : current.locationId,
    environment: input.environment === "production" || input.environment === "sandbox" ? input.environment : current.environment,
  };
  await putSetting(db, "square", next);
  await audit(db, actor.id, "integrations.square", "settings", "square", {
    configured: Boolean(next.accessToken),
    environment: next.environment,
    locationId: next.locationId,
  });
  return squarePublicStatus(db);
}

export async function verifySquareAccount(db: Db, actor: Actor) {
  if (!permits(actor, "square.manage")) throw new HttpError(403, "You do not have permission to manage Square.");
  const creds = await getSquareCredentials(db);
  if (!creds.accessToken) return { verified: false, reason: "Add a Square access token in Settings → Square." };
  const response = await fetch(`${squareHost(creds.environment)}/v2/locations`, {
    headers: {
      authorization: `Bearer ${creds.accessToken}`,
      "Square-Version": "2024-12-18",
    },
  });
  if (!response.ok) return { verified: false, reason: "Square did not accept the access token." };
  const payload = (await response.json()) as { locations?: { id: string; name?: string }[] };
  const locations = payload.locations ?? [];
  const next = {
    ...creds,
    accountVerifiedAt: nowIso(),
    locationId: creds.locationId || locations[0]?.id || "",
  };
  await putSetting(db, "square", next);
  await audit(db, actor.id, "square.verify", "settings", "square", { locationId: next.locationId });
  return {
    verified: true,
    locationId: next.locationId,
    locations: locations.map((row) => ({ id: row.id, name: row.name ?? row.id })),
    liveTerminalEnabled: await liveTerminalEnabled(db),
  };
}

export async function recordTerminalTested(db: Db, actor: Actor) {
  if (actor.role !== "owner") throw new HttpError(403, "Only the owner can record a physical Terminal test.");
  const creds = await getSquareCredentials(db);
  if (!creds.accountVerifiedAt) throw new HttpError(409, "Verify the Square account before recording a Terminal test.");
  await putSetting(db, "square", { ...creds, terminalTestedAt: nowIso() });
  await audit(db, actor.id, "square.terminal-tested", "settings", "square", {});
  return { liveTerminalEnabled: await liveTerminalEnabled(db) };
}

export async function pairSquareTerminal(db: Db, actor: Actor, name: string) {
  if (!permits(actor, "square.manage")) throw new HttpError(403, "You do not have permission to manage Square.");
  const creds = await getSquareCredentials(db);
  const at = nowIso();

  if (!creds.accessToken) {
    const deviceId = "sandbox-terminal";
    await db.query(
      `INSERT INTO square_devices(id, name, sandbox, paired_at, status, device_code, code_id, location_id)
       VALUES ($1,$2,1,$3,'paired','SANDBOX',NULL,NULL)
       ON CONFLICT (id) DO UPDATE SET name = EXCLUDED.name, paired_at = EXCLUDED.paired_at, status = 'paired'`,
      [deviceId, name, at],
    );
    await audit(db, actor.id, "square.pair", "square_device", deviceId, { sandbox: true });
    return {
      deviceId,
      code: "SANDBOX",
      codeId: null as string | null,
      sandbox: true,
      status: "paired",
      message: "No Square token yet — sandbox Terminal is ready for practice checkouts.",
    };
  }

  if (!creds.locationId) {
    throw new HttpError(409, "Save a Square location ID (or verify the account so one is filled in) before pairing.");
  }

  const response = await fetch(`${squareHost(creds.environment)}/v2/devices/codes`, {
    method: "POST",
    headers: {
      authorization: `Bearer ${creds.accessToken}`,
      "content-type": "application/json",
      "Square-Version": "2024-12-18",
    },
    body: JSON.stringify({
      idempotency_key: id(),
      device_code: {
        name,
        product_type: "TERMINAL_API",
        location_id: creds.locationId,
      },
    }),
  });

  if (!response.ok) {
    const text = await response.text();
    throw new HttpError(502, `Square did not create a pairing code (${response.status}). ${text.slice(0, 180)}`);
  }

  const payload = (await response.json()) as {
    device_code?: {
      id?: string;
      code?: string;
      device_id?: string;
      status?: string;
      name?: string;
    };
  };
  const deviceCode = payload.device_code;
  if (!deviceCode?.id || !deviceCode.code) {
    throw new HttpError(502, "Square returned an incomplete device code.");
  }

  const rowId = deviceCode.device_id || `code_${deviceCode.id}`;
  const status = deviceCode.device_id ? "paired" : "pending";
  await db.query(
    `INSERT INTO square_devices(id, name, sandbox, paired_at, status, device_code, code_id, location_id)
     VALUES ($1,$2,$3,$4,$5,$6,$7,$8)
     ON CONFLICT (id) DO UPDATE SET
       name = EXCLUDED.name,
       paired_at = EXCLUDED.paired_at,
       status = EXCLUDED.status,
       device_code = EXCLUDED.device_code,
       code_id = EXCLUDED.code_id,
       location_id = EXCLUDED.location_id`,
    [
      rowId,
      name,
      creds.environment === "production" ? 0 : 1,
      at,
      status,
      deviceCode.code,
      deviceCode.id,
      creds.locationId,
    ],
  );
  await audit(db, actor.id, "square.pair", "square_device", rowId, { code: deviceCode.code, status });
  return {
    deviceId: deviceCode.device_id ?? null,
    code: deviceCode.code,
    codeId: deviceCode.id,
    sandbox: creds.environment !== "production",
    status,
    message:
      status === "paired"
        ? "Terminal is paired."
        : `Enter code ${deviceCode.code} on the Square Terminal, then tap Refresh pairing.`,
  };
}

export async function refreshSquarePairing(db: Db, actor: Actor, codeId?: string) {
  if (!permits(actor, "square.manage")) throw new HttpError(403, "You do not have permission to manage Square.");
  const creds = await getSquareCredentials(db);
  if (!creds.accessToken) throw new HttpError(409, "Add a Square access token first.");

  const pending = codeId
    ? await many(db, `SELECT * FROM square_devices WHERE code_id = $1`, [codeId])
    : await many(db, `SELECT * FROM square_devices WHERE status = 'pending' AND code_id IS NOT NULL ORDER BY paired_at DESC`);

  const updated: { id: string; status: string; deviceId: string | null; code: string | null }[] = [];
  for (const row of pending) {
    const idCode = str(row.code_id);
    if (!idCode) continue;
    const response = await fetch(`${squareHost(creds.environment)}/v2/devices/codes/${idCode}`, {
      headers: {
        authorization: `Bearer ${creds.accessToken}`,
        "Square-Version": "2024-12-18",
      },
    });
    if (!response.ok) continue;
    const payload = (await response.json()) as {
      device_code?: { device_id?: string; status?: string; code?: string };
    };
    const deviceId = payload.device_code?.device_id;
    if (deviceId) {
      await db.query(`DELETE FROM square_devices WHERE id = $1 AND id <> $2`, [str(row.id), deviceId]);
      await db.query(
        `INSERT INTO square_devices(id, name, sandbox, paired_at, status, device_code, code_id, location_id)
         VALUES ($1,$2,$3,$4,'paired',$5,$6,$7)
         ON CONFLICT (id) DO UPDATE SET status = 'paired', device_code = EXCLUDED.device_code, code_id = EXCLUDED.code_id, name = EXCLUDED.name`,
        [
          deviceId,
          str(row.name),
          numish(row.sandbox),
          nowIso(),
          payload.device_code?.code ?? str(row.device_code ?? ""),
          idCode,
          row.location_id ? str(row.location_id) : creds.locationId,
        ],
      );
      if (str(row.id) !== deviceId) {
        await db.query(`DELETE FROM square_devices WHERE id = $1`, [str(row.id)]);
      }
      updated.push({
        id: deviceId,
        status: "paired",
        deviceId,
        code: payload.device_code?.code ?? null,
      });
    } else {
      updated.push({
        id: str(row.id),
        status: str(row.status || "pending"),
        deviceId: null,
        code: row.device_code ? str(row.device_code) : null,
      });
    }
  }

  await audit(db, actor.id, "square.pair.refresh", "square", "devices", { count: updated.length });
  return { updated, ...await squarePublicStatus(db) };
}

export async function pickSquareDeviceId(db: Db, preferred?: string) {
  if (preferred) return preferred;
  const paired = await one(
    db,
    `SELECT id FROM square_devices WHERE status = 'paired' OR (status IS NULL AND id NOT LIKE 'code_%') ORDER BY paired_at DESC LIMIT 1`,
  );
  return paired ? str(paired.id) : undefined;
}

export async function sendSquareCheckout(db: Db, amountCents: number, checkoutId: string, deviceId?: string) {
  const creds = await getSquareCredentials(db);
  const resolvedDevice = deviceId || (await pickSquareDeviceId(db));
  if (!creds.accessToken || !resolvedDevice) {
    throw new HttpError(409, "Pair a Square Terminal before sending a live charge.");
  }
  if (resolvedDevice === "sandbox-terminal" || resolvedDevice.startsWith("code_")) {
    throw new HttpError(409, "That Terminal is not fully paired yet. Refresh pairing after entering the code.");
  }
  const response = await fetch(`${squareHost(creds.environment)}/v2/terminals/checkouts`, {
    method: "POST",
    headers: {
      authorization: `Bearer ${creds.accessToken}`,
      "content-type": "application/json",
      "Square-Version": "2024-12-18",
    },
    body: JSON.stringify({
      idempotency_key: checkoutId,
      checkout: {
        amount_money: { amount: amountCents, currency: "AUD" },
        device_id: resolvedDevice,
        reference_id: checkoutId,
        payment_type: "CARD_PRESENT",
      },
    }),
  });
  if (!response.ok) {
    const text = await response.text();
    throw new HttpError(502, `Square did not accept the checkout. ${text.slice(0, 160)}`);
  }
}
