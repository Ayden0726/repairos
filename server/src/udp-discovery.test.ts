import dgram from "node:dgram";
import { afterEach, describe, expect, it } from "vitest";
import { parseDiscoveryOffer, startUdpDiscovery, stopUdpDiscovery } from "./udp-discovery.js";

async function discoverOnce(port: number, probe = "WOS-DISCOVER"): Promise<string> {
  const client = dgram.createSocket("udp4");
  try {
    return await new Promise<string>((resolve, reject) => {
      const timer = setTimeout(() => {
        reject(new Error("UDP discovery reply timed out"));
      }, 3000);

      client.once("error", (err) => {
        clearTimeout(timer);
        reject(err);
      });

      client.once("message", (msg) => {
        clearTimeout(timer);
        resolve(msg.toString("utf8"));
      });

      client.send(Buffer.from(probe, "utf8"), port, "127.0.0.1", (err) => {
        if (err) {
          clearTimeout(timer);
          reject(err);
        }
      });
    });
  } finally {
    await new Promise<void>((resolve) => client.close(() => resolve()));
  }
}

describe("udp-discovery", () => {
  afterEach(async () => {
    await stopUdpDiscovery();
  });

  it("replies to WOS-DISCOVER with a parseable workshop-os offer", async () => {
    const port = await startUdpDiscovery({
      apiPort: 4781,
      shopName: "LAN Test Shop",
      setupNeeded: true,
      pairingCode: "WOS-ABCD",
      discoveryPort: 0,
      advertiseHosts: ["192.0.2.10"],
    });

    expect(port).toBeGreaterThan(0);

    const raw = await discoverOnce(port, "WOS-DISCOVER 3.1.1");
    const offer = parseDiscoveryOffer(raw);

    expect(offer.service).toBe("workshop-os");
    expect(offer.product).toBe("Workshop OS");
    expect(offer.shopName).toBe("LAN Test Shop");
    expect(offer.setupNeeded).toBe(true);
    expect(offer.pairingCode).toBe("WOS-ABCD");
    expect(offer.apiPort).toBe(4781);
    expect(offer.discoveryPort).toBe(port);
    expect(offer.urls).toEqual(["http://192.0.2.10:4781"]);
    expect(offer.version).toBeTruthy();
    expect(offer.versionLabel).toBeTruthy();
    expect(offer.apiCompatibility).toBeTruthy();
  });
});
