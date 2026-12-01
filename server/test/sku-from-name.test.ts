import { describe, expect, it } from "vitest";
import { allocateSkuFromName, skuStemFromName } from "../src/sku-from-name.js";

describe("skuStemFromName", () => {
  it("builds iPhone screen soft OLED codes like IP15PSCRSO", () => {
    expect(skuStemFromName({ name: "iPhone 15 Pro soft OLED screen" })).toBe("IP15PSCRSO");
    expect(skuStemFromName({ name: "iPhone 15 Pro Max Soft OLED Display" })).toBe("IP15PMSCRSO");
    expect(skuStemFromName({ name: "iPhone 13 LCD screen" })).toBe("IP13SCRLCD");
  });

  it("handles battery and charging parts", () => {
    expect(skuStemFromName({ name: "iPhone 14 battery" })).toBe("IP14BAT");
    expect(skuStemFromName({ name: "iPhone 12 charging port" })).toBe("IP12CHG");
  });

  it("uses models / grade fields", () => {
    expect(
      skuStemFromName({
        name: "Screen assembly",
        models: "iPhone 15 Pro",
        grade: "Soft OLED",
      }),
    ).toBe("IP15PSCRSO");
  });

  it("handles Galaxy and Pixel", () => {
    expect(skuStemFromName({ name: "Galaxy S24 Ultra OLED screen" })).toBe("SGS24USCROLED");
    expect(skuStemFromName({ name: "Pixel 8 Pro battery" })).toBe("PX8PBAT");
  });
});

describe("allocateSkuFromName", () => {
  it("suffixes when stem is taken", async () => {
    const taken = new Set(["IP15PSCRSO"]);
    const sku = await allocateSkuFromName(async (s) => taken.has(s), {
      name: "iPhone 15 Pro soft OLED screen",
    });
    expect(sku).toBe("IP15PSCRSO2");
  });
});
