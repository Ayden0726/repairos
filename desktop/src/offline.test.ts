import { describe, expect, it } from "vitest";
import { canQueueOffline } from "./offline";

describe("offline queue rules", () => {
  it("queues bench notes and tray moves", () => {
    expect(canQueueOffline("POST", "/api/jobs/abc/notes")).toBe(true);
    expect(canQueueOffline("POST", "/api/jobs/abc/tray")).toBe(true);
    expect(canQueueOffline("POST", "/api/jobs/abc/checks")).toBe(true);
    expect(canQueueOffline("POST", "/api/jobs/abc/timer/start")).toBe(true);
  });

  it("refuses payments, quotes, and POS offline", () => {
    expect(canQueueOffline("POST", "/api/jobs/abc/quote/approve")).toBe(false);
    expect(canQueueOffline("POST", "/api/invoices/1/terminal")).toBe(false);
    expect(canQueueOffline("POST", "/api/pos/pay")).toBe(false);
    expect(canQueueOffline("POST", "/api/auth/login")).toBe(false);
    expect(canQueueOffline("GET", "/api/jobs")).toBe(false);
  });
});
