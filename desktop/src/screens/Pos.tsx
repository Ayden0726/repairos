import { formatAud, type QuoteLine } from "@workshop/domain";
import { FormEvent, useEffect, useState } from "react";
import { api } from "@/api";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { useSession } from "@/session";

type Sale = { saleId: string; lines: QuoteLine[]; totalCents: number; gstCents: number; partsCents: number; labourCents: number };
type Checkout = { checkoutId: string; paymentId: string; amountCents: number; status: string; mode: string };

export function Pos() {
  const session = useSession();
  const [sale, setSale] = useState<Sale | null>(null);
  const [checkout, setCheckout] = useState<Checkout | null>(null);
  const [presets, setPresets] = useState<{ id: string; device_model: string; repair_type: string }[]>([]);
  const [service, setService] = useState("");
  const [error, setError] = useState("");
  const [info, setInfo] = useState("");

  useEffect(() => {
    void api<{ presets: typeof presets }>("/api/settings").then((result) => setPresets(result.presets)).catch(() => undefined);
  }, []);

  useEffect(() => {
    const onScan = (event: Event) => { void add((event as CustomEvent<string>).detail); };
    window.addEventListener("workshop-scan", onScan);
    return () => window.removeEventListener("workshop-scan", onScan);
  });

  async function add(barcode: string) {
    if (!session.online) {
      setError("The server has not confirmed this scan. The cart was not changed.");
      return;
    }
    setError("");
    try {
      const result = await api<Sale>("/api/pos/scan", { method: "POST", body: JSON.stringify({ saleId: sale?.saleId, barcode, presetId: service || undefined }) });
      setSale(result);
      setInfo(service ? "Part added with the selected repair service." : "Part added at its selling price. No labour was added.");
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : "The scan was not added.");
    }
  }

  async function pay(method: "cash" | "bank" | "manual_terminal" | "square") {
    if (!sale || !session.online) return;
    setError("");
    try {
      if (method === "square") {
        const result = await api<Checkout>(`/api/pos/${sale.saleId}/pay`, { method: "POST", body: JSON.stringify({ method }), idempotency: true });
        setCheckout(result);
        setInfo(`Square checkout is ${result.status}. ${formatAud(result.amountCents)} is the amount the server calculated.`);
        return;
      }
      const result = await api<{ status: string }>(`/api/pos/${sale.saleId}/pay`, { method: "POST", body: JSON.stringify({ method }), idempotency: true });
      setInfo(`Payment ${result.status}${method === "manual_terminal" ? ". Flagged for reconciliation." : "."}`);
      setSale(null);
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : "The payment was not taken.");
    }
  }

  return (
    <section>
      <h1 className="mb-1 text-2xl font-semibold">POS</h1>
      <p className="mb-4 text-[#526070]">Scan a part to sell it. Labour is added only when you choose a repair service.</p>
      {error ? <p className="mb-3 text-[#9b2c2c]">{error}</p> : null}
      {info ? <p className="mb-3 text-[#0f7b4c]">{info}</p> : null}
      <div className="pos">
        <div className="card">
          <form className="flex gap-2" onSubmit={(event: FormEvent) => { event.preventDefault(); const barcode = String(new FormData(event.currentTarget as HTMLFormElement).get("barcode")); void add(barcode); (event.currentTarget as HTMLFormElement).reset(); }}>
            <Input name="barcode" placeholder="Scan or type a barcode" />
            <Button type="submit" disabled={!session.online}>Add</Button>
          </form>
          <label className="mt-3 block">Repair service, only if this sale includes labour
            <select className="mt-1 h-11 w-full rounded-md border border-[#c5ceda] px-3" value={service} onChange={(event) => setService(event.target.value)}>
              <option value="">No labour</option>
              {presets.map((preset) => <option key={preset.id} value={preset.id}>{preset.device_model} · {preset.repair_type}</option>)}
            </select>
          </label>
        </div>
        <div className="card">
          <h2 className="font-semibold">Cart</h2>
          {(sale?.lines ?? []).map((line) => <p key={line.id}>{line.description} · {formatAud(line.unitCents * line.qty)}</p>)}
          {(sale?.lines ?? []).length === 0 ? <p>The cart is empty.</p> : null}
          <p className="mt-3">Parts {formatAud(sale?.partsCents ?? 0)}</p>
          <p>Labour {formatAud(sale?.labourCents ?? 0)}</p>
          <p>GST included {formatAud(sale?.gstCents ?? 0)}</p>
          <p className="text-xl font-semibold">Total {formatAud(sale?.totalCents ?? 0)}</p>
          <div className="mt-3 flex flex-wrap gap-2">
            <Button disabled={!sale || !session.online} onClick={() => void pay("square")}>Pay on Square Terminal</Button>
            <Button variant="secondary" disabled={!sale || !session.online} onClick={() => void pay("cash")}>Cash</Button>
            <Button variant="secondary" disabled={!sale || !session.online} onClick={() => void pay("manual_terminal")}>Manual terminal</Button>
          </div>
          {checkout ? (
            <div className="mt-3 rounded-md bg-[#e8f1ff] p-3">
              <p>Checkout {checkout.status} · {checkout.mode} · {formatAud(checkout.amountCents)}</p>
              <p>Leave this visible until the payment is confirmed or cancelled.</p>
              {checkout.mode === "sandbox" ? <Button className="mt-2" variant="secondary" onClick={() => void api("/api/square/sandbox/confirm", { method: "POST", body: JSON.stringify({ checkoutId: checkout.checkoutId }) }).then(() => { setInfo("Sandbox payment confirmed. This was not a live Terminal charge."); setCheckout(null); setSale(null); })}>Confirm sandbox payment</Button> : null}
              <Button className="mt-2" variant="secondary" onClick={() => void api(`/api/payments/${checkout.paymentId}/recheck`, { method: "POST" }).then(() => setInfo("Checkout rechecked before any retry."))}>Recheck</Button>
            </div>
          ) : null}
        </div>
      </div>
    </section>
  );
}
