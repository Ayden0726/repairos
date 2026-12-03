import { describe, expect, it } from "vitest";
import { DEFAULT_BUYBACK_GRADES } from "../src/counter-pack.js";

describe("counter-pack", () => {
  it("has A–D buy-back grades with falling payout bps", () => {
    expect(DEFAULT_BUYBACK_GRADES.map((g) => g.grade)).toEqual(["A", "B", "C", "D"]);
    for (let i = 1; i < DEFAULT_BUYBACK_GRADES.length; i++) {
      expect(DEFAULT_BUYBACK_GRADES[i].payoutBps).toBeLessThan(DEFAULT_BUYBACK_GRADES[i - 1].payoutBps);
    }
  });
});
