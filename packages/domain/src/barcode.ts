const JOB_NUMBER = /^TB-\d{4}-\d{6}$/;

/** Label payload is the job number only. No customer name, phone, or IMEI. */
export function jobBarcodePayload(jobNumber: string): string {
  if (!JOB_NUMBER.test(jobNumber)) throw new Error("job number is not a Workshop OS barcode");
  return jobNumber;
}

export function isJobBarcode(value: string): boolean {
  return JOB_NUMBER.test(value.trim());
}

export type ScanBuffer = { text: string; lastAt: number };

/** USB scanners type quickly and finish with Enter. Slow typing stays manual. */
export function pushScanKey(buffer: ScanBuffer, key: string, at: number, gapMs = 50): { buffer: ScanBuffer; complete: string | null } {
  if (key === "Enter") {
    const text = buffer.text.trim();
    return { buffer: { text: "", lastAt: at }, complete: text.length > 0 ? text : null };
  }
  if (key.length !== 1) return { buffer, complete: null };
  const stale = at - buffer.lastAt > gapMs && buffer.text.length > 0;
  const text = (stale ? "" : buffer.text) + key;
  return { buffer: { text, lastAt: at }, complete: null };
}
