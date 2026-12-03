import { describe, expect, it } from "vitest";
import { compareSemver } from "../src/shop-floor-pack.js";

describe("shop-floor-pack", () => {
  it("compares client versions for update checks", () => {
    expect(compareSemver("2.1.0", "2.2.0")).toBeLessThan(0);
    expect(compareSemver("2.2.0", "2.2.0")).toBe(0);
    expect(compareSemver("2.2.1", "2.2.0")).toBeGreaterThan(0);
  });
});
