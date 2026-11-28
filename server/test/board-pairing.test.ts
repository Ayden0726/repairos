import { describe, expect, it } from "vitest";
import { waitTimeLabel } from "../src/board-pairing.js";

describe("waitTimeLabel", () => {
  it("labels ready and parts jobs", () => {
    expect(waitTimeLabel({ status: "ready_for_pickup", promisedOn: null, partsEta: null })).toBe("Ready now");
    expect(waitTimeLabel({ status: "awaiting_parts", promisedOn: null, partsEta: "Fri" })).toBe("Parts Fri");
    expect(waitTimeLabel({ status: "awaiting_approval", promisedOn: null, partsEta: null })).toBe("Awaiting approval");
  });

  it("uses estimate minutes on the bench", () => {
    expect(waitTimeLabel({ status: "in_repair", promisedOn: null, partsEta: null, estimateMinutes: 45 })).toBe("~45 min");
    expect(waitTimeLabel({ status: "testing", promisedOn: null, partsEta: null, estimateMinutes: 120 })).toBe("~2 hr");
  });
});
