import dgram from "node:dgram";
import { networkInterfaces } from "node:os";
import { APP_VERSION, BUILD_COMMIT, versionLabel } from "./version.js";

const DISCOVER_PREFIX = "WOS-DISCOVER";
const OFFER_PREFIX = "WOS-OFFER";
const RATE_WINDOW_MS = 10_000;
const RATE_LIMIT = 20;

export type UdpDiscoveryOffer = {
  service: "workshop-os";
  product: string;
  version: string;
  versionLabel: string;
  apiCompatibility: string;
  shopName: string;
  setupNeeded: boolean;
  pairingCode?: string;
  apiPort: number;
  urls: string[];
  discoveryPort: number;
  buildCommit?: string;
};

export type StartUdpDiscoveryOpts = {
  apiPort: number;
  shopName: string;
  setupNeeded: boolean;
  /** Short pairing code (e.g. WOS-ABCD). Omitted from the offer when empty. */
  pairingCode?: string;
  /** UDP listen port; defaults to DISCOVERY_PORT env or 4782. Use 0 for an ephemeral port (tests). */
  discoveryPort?: number;
  /** Override advertised hostnames/IPs. Defaults to ADVERTISE_HOSTS or LAN interfaces. */
  advertiseHosts?: string[];
};

let socket: dgram.Socket | null = null;
let boundPort = 0;
const hitsByIp = new Map<string, number[]>();

function parseAdvertiseHosts(raw: string | undefined): string[] {
  if (!raw?.trim()) return [];
  return [
    ...new Set(
      raw
        .split(",")
        .map((part) => part.trim())
        .filter(Boolean),
    ),
  ];
}

/** Hostnames/IPs clients should try — never secrets, never docker bridge noise by default. */
export function resolveAdvertiseHosts(override?: string[]): string[] {
  if (override && override.length > 0) {
    return [...new Set(override.map((h) => h.trim()).filter(Boolean))];
  }
  const fromEnv = parseAdvertiseHosts(process.env.ADVERTISE_HOSTS);
  if (fromEnv.length > 0) return fromEnv;

  const hosts: string[] = [];
  const nets = networkInterfaces();
  for (const [name, entries] of Object.entries(nets)) {
    if (!entries) continue;
    const lower = name.toLowerCase();
    if (lower === "docker0" || lower.startsWith("br-") || lower.startsWith("veth")) continue;
    for (const entry of entries) {
      if (entry.internal) continue;
      const family = entry.family as string | number;
      if (family !== "IPv4" && family !== 4) continue;
      hosts.push(entry.address);
    }
  }
  return [...new Set(hosts)];
}

export function buildDiscoveryOffer(
  opts: StartUdpDiscoveryOpts & { discoveryPort: number },
): UdpDiscoveryOffer {
  const hosts = resolveAdvertiseHosts(opts.advertiseHosts);
  const urls =
    hosts.length > 0
      ? hosts.map((host) => `http://${host}:${opts.apiPort}`)
      : [`http://127.0.0.1:${opts.apiPort}`];

  const offer: UdpDiscoveryOffer = {
    service: "workshop-os",
    product: APP_VERSION.product,
    version: APP_VERSION.version,
    versionLabel: versionLabel(),
    apiCompatibility: APP_VERSION.apiCompatibility,
    shopName: (opts.shopName || "").trim() || "Workshop",
    setupNeeded: Boolean(opts.setupNeeded),
    apiPort: opts.apiPort,
    urls,
    discoveryPort: opts.discoveryPort,
  };

  const code = (opts.pairingCode || "").trim();
  if (code) offer.pairingCode = code;

  if (BUILD_COMMIT) offer.buildCommit = BUILD_COMMIT;

  return offer;
}

function allowRequest(ip: string, now = Date.now()): boolean {
  const cutoff = now - RATE_WINDOW_MS;
  const prev = hitsByIp.get(ip) ?? [];
  const recent = prev.filter((t) => t > cutoff);
  if (recent.length >= RATE_LIMIT) {
    hitsByIp.set(ip, recent);
    return false;
  }
  recent.push(now);
  hitsByIp.set(ip, recent);
  return true;
}

function isDiscoverProbe(text: string): boolean {
  const trimmed = text.trim();
  if (trimmed === DISCOVER_PREFIX) return true;
  return trimmed.startsWith(`${DISCOVER_PREFIX} `);
}

function encodeOffer(offer: UdpDiscoveryOffer): Buffer {
  return Buffer.from(`${OFFER_PREFIX} ${JSON.stringify(offer)}`, "utf8");
}

/** Parse a discovery reply body into an offer object (JSON or WOS-OFFER + JSON). */
export function parseDiscoveryOffer(text: string): UdpDiscoveryOffer {
  const trimmed = text.trim();
  const jsonText = trimmed.startsWith(OFFER_PREFIX)
    ? trimmed.slice(OFFER_PREFIX.length).trim()
    : trimmed;
  return JSON.parse(jsonText) as UdpDiscoveryOffer;
}

/**
 * Start UDP LAN discovery. Listens for datagrams beginning with WOS-DISCOVER
 * and replies with a single-line WOS-OFFER JSON payload (no secrets).
 * @returns the bound UDP port
 */
export async function startUdpDiscovery(opts: StartUdpDiscoveryOpts): Promise<number> {
  await stopUdpDiscovery();

  const requested =
    opts.discoveryPort !== undefined
      ? opts.discoveryPort
      : Number(process.env.DISCOVERY_PORT ?? 4782);

  if (!Number.isFinite(requested) || requested < 0 || requested > 65535) {
    throw new Error(`Invalid discovery port: ${requested}`);
  }

  const sock = dgram.createSocket({ type: "udp4", reuseAddr: true });

  sock.on("message", (msg, rinfo) => {
    let text: string;
    try {
      text = msg.toString("utf8");
    } catch {
      return;
    }
    if (!isDiscoverProbe(text)) return;
    if (!allowRequest(rinfo.address)) return;

    const offer = buildDiscoveryOffer({ ...opts, discoveryPort: boundPort || requested });
    const reply = encodeOffer(offer);
    sock.send(reply, rinfo.port, rinfo.address, (err) => {
      if (err) {
        console.warn(`[udp-discovery] reply failed to ${rinfo.address}:${rinfo.port}:`, err.message);
      }
    });
  });

  sock.on("error", (err) => {
    console.warn("[udp-discovery] socket error:", err.message);
  });

  await new Promise<void>((resolve, reject) => {
    const onError = (err: Error) => {
      sock.off("listening", onListening);
      reject(err);
    };
    const onListening = () => {
      sock.off("error", onError);
      resolve();
    };
    sock.once("error", onError);
    sock.once("listening", onListening);
    sock.bind(requested);
  });

  socket = sock;
  boundPort = sock.address().port;
  hitsByIp.clear();
  console.log(`[udp-discovery] listening on UDP ${boundPort}`);
  return boundPort;
}

export async function stopUdpDiscovery(): Promise<void> {
  const sock = socket;
  socket = null;
  boundPort = 0;
  hitsByIp.clear();
  if (!sock) return;
  await new Promise<void>((resolve) => {
    try {
      sock.close(() => resolve());
    } catch {
      resolve();
    }
  });
}
