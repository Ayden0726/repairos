import { formatAud } from "@workshop/domain";
import { FormEvent, useEffect, useState } from "react";
import { api, printDocument } from "@/api";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { dollarsToCents, formatDate } from "@/format";
import { useSession } from "@/session";

type Part = {
  id: string;
  sku: string;
  barcode: string;
  name: string;
  models: string;
  grade: string;
  supplier: string;
  cost_cents: number;
  on_hand: number;
  reserved: number;
  available: number;
  sellCents: number;
  bin: string;
  reorder_point: number;
  priceSource: string;
};

export function Inventory({ path }: { path: string }) {
  const tab = path.includes("/orders") ? "orders" : path.includes("/refurb") ? "refurb" : "parts";
  return (
    <section>
      <div className="mb-4 flex flex-wrap gap-2">
        <Button variant={tab === "parts" ? "default" : "secondary"} onClick={() => (window.location.hash = "#/inventory")}>Parts</Button>
        <Button variant={tab === "orders" ? "default" : "secondary"} onClick={() => (window.location.hash = "#/inventory/orders")}>Supplier orders</Button>
        <Button variant={tab === "refurb" ? "default" : "secondary"} onClick={() => (window.location.hash = "#/inventory/refurb")}>Refurbished stock</Button>
      </div>
      {tab === "parts" ? <Parts /> : null}
      {tab === "orders" ? <Orders /> : null}
      {tab === "refurb" ? <Refurb /> : null}
    </section>
  );
}

function Parts() {
  const session = useSession();
  const [q, setQ] = useState("");
  const [parts, setParts] = useState<Part[]>([]);
  const [low, setLow] = useState<Part[]>([]);
  const [preview, setPreview] = useState("");
  const [error, setError] = useState("");

  function load() {
    void api<{ parts: Part[] }>(`/api/parts?q=${encodeURIComponent(q)}`).then((result) => setParts(result.parts));
    void api<{ parts: Part[] }>("/api/stock/low").then((result) => setLow(result.parts));
  }
  useEffect(() => { load(); }, [q]);

  async function previewPrice(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const cost = dollarsToCents(String(new FormData(event.currentTarget).get("cost")));
    const result = await api<{ sellCents: number; source: string }>("/api/parts/preview", { method: "POST", body: JSON.stringify({ costCents: cost }) });
    setPreview(`Supplier cost ${formatAud(cost)} previews a selling price of ${formatAud(result.sellCents)} (${result.source}). GST treatment stays separate.`);
  }

  return (
    <div>
      <h1 className="text-2xl font-semibold">Inventory</h1>
      <p className="mb-3 text-[#526070]">On-hand, reserved, and available are kept separate. A draft quote does not consume stock.</p>
      <Input className="mb-3 max-w-md" value={q} onChange={(event) => setQ(event.target.value)} placeholder="SKU, name, or barcode" />
      {low.length > 0 ? <p className="mb-3 rounded-md bg-[#fff4e5] p-3">Low stock: {low.map((part) => part.sku || part.name).join(", ")}</p> : null}
      {error ? <p className="text-[#9b2c2c]">{error}</p> : null}
      <table className="data mb-4">
        <thead><tr><th>Part</th><th>On hand</th><th>Reserved</th><th>Available</th><th>Sell</th><th>Bin</th><th></th></tr></thead>
        <tbody>
          {parts.map((part) => (
            <tr key={part.id}>
              <td>{part.name}<div className="text-sm text-[#526070]">{part.sku} · {part.grade || "No grade"} · {part.models}</div></td>
              <td>{part.on_hand}</td>
              <td>{part.reserved}</td>
              <td>{part.available}</td>
              <td>{formatAud(part.sellCents)}<div className="text-sm text-[#526070]">Cost {formatAud(part.cost_cents)} · {part.priceSource}</div></td>
              <td>{part.bin || "—"}</td>
              <td><Button size="sm" variant="secondary" onClick={() => void printDocument(`/api/parts/${part.id}/label.pdf`, "label")}>Label</Button></td>
            </tr>
          ))}
        </tbody>
      </table>
      <form className="card mb-3 grid gap-2" onSubmit={(event) => void previewPrice(event).catch((caught: unknown) => setError(caught instanceof Error ? caught.message : "Preview failed."))}>
        <h2 className="font-semibold">Selling price preview</h2>
        <Input name="cost" placeholder="Supplier cost, e.g. 80.00" required />
        <Button type="submit" variant="secondary">Preview</Button>
        {preview ? <p>{preview}</p> : null}
      </form>
      <form className="card grid gap-2 md:grid-cols-2" onSubmit={(event) => {
        event.preventDefault();
        const data = new FormData(event.currentTarget);
        void api("/api/parts", {
          method: "POST",
          body: JSON.stringify({
            sku: String(data.get("sku")),
            barcode: String(data.get("barcode")),
            name: String(data.get("name")),
            models: String(data.get("models") || ""),
            grade: String(data.get("grade") || ""),
            supplier: String(data.get("supplier") || ""),
            costCents: dollarsToCents(String(data.get("cost"))),
            bin: String(data.get("bin") || ""),
            reorderPoint: Number(data.get("reorder") || 0),
          }),
        }).then(() => { event.currentTarget.reset(); load(); }).catch((caught: unknown) => setError(caught instanceof Error ? caught.message : "Part was not saved."));
      }}>
        <h2 className="md:col-span-2 font-semibold">New part</h2>
        <Input name="sku" placeholder="SKU" required />
        <Input name="barcode" placeholder="Barcode" required />
        <Input name="name" placeholder="Part name" required />
        <Input name="models" placeholder="Compatible models" />
        <Input name="grade" placeholder="Grade" />
        <Input name="supplier" placeholder="Supplier" />
        <Input name="cost" placeholder="Supplier cost" required />
        <Input name="bin" placeholder="Bin" />
        <Input name="reorder" type="number" min={0} placeholder="Reorder at" />
        <Button type="submit" disabled={!session.online}>Save part</Button>
      </form>
    </div>
  );
}

function Orders() {
  const session = useSession();
  const [orders, setOrders] = useState<{ id: string; part_name: string; supplier: string; qty: number; qty_received: number; status: string; eta: string | null; job_number: string | null }[]>([]);
  function load() { void api<{ orders: typeof orders }>("/api/supplier-orders").then((result) => setOrders(result.orders)); }
  useEffect(() => { load(); }, []);
  return (
    <div>
      <h1 className="text-2xl font-semibold">Supplier orders</h1>
      <p className="mb-3 text-[#526070]">A partial receipt allocates stock to the approved job if it still needs the part. A cancelled job receives the part into available stock.</p>
      {orders.map((order) => (
        <article key={order.id} className="card mb-2">
          <p>{order.part_name} · {order.supplier} · {order.status} · {order.qty_received}/{order.qty}{order.job_number ? ` · ${order.job_number}` : ""}{order.eta ? ` · ETA ${formatDate(order.eta)}` : ""}</p>
          {order.status !== "received" ? (
            <form className="mt-2 flex gap-2" onSubmit={(event) => {
              event.preventDefault();
              const qty = Number(new FormData(event.currentTarget).get("qty"));
              void api(`/api/supplier-orders/${order.id}/receive`, { method: "POST", body: JSON.stringify({ qty }), idempotency: true }).then(load);
            }}>
              <Input name="qty" type="number" min={1} defaultValue={1} />
              <Button type="submit" disabled={!session.online}>Receive</Button>
            </form>
          ) : null}
        </article>
      ))}
      {orders.length === 0 ? <p>No supplier orders yet. Create one from a repair ticket.</p> : null}
    </div>
  );
}

function Refurb() {
  const session = useSession();
  const [units, setUnits] = useState<{ id: string; model: string; storage: string; condition: string; status: string; purchase_cents: number; list_cents: number | null; sale_cents: number | null; realisedProfitCents: number | null; warranty_days: number | null }[]>([]);
  function load() { void api<{ units: typeof units }>("/api/refurbished").then((result) => setUnits(result.units)); }
  useEffect(() => { load(); }, []);
  return (
    <div>
      <h1 className="text-2xl font-semibold">Refurbished handsets</h1>
      <p className="mb-3 text-[#526070]">Each handset stays its own record through purchase, repair, testing, listing, and sale. This is not a custom PC build.</p>
      {units.map((unit) => (
        <article key={unit.id} className="card mb-2">
          <p>{unit.model} {unit.storage} · {unit.condition} · {unit.status}</p>
          <p>Cost {formatAud(unit.purchase_cents)}{unit.list_cents != null ? ` · List ${formatAud(unit.list_cents)}` : ""}{unit.realisedProfitCents != null ? ` · Realised profit ${formatAud(unit.realisedProfitCents)}` : ""}{unit.warranty_days != null ? ` · Warranty ${unit.warranty_days} days` : ""}</p>
          <Button variant="secondary" onClick={() => void printDocument(`/api/refurbished/${unit.id}/label.pdf`, "label")}>29 × 90 mm label</Button>
        </article>
      ))}
      <form className="card grid gap-2 md:grid-cols-2" onSubmit={(event) => {
        event.preventDefault();
        const data = new FormData(event.currentTarget);
        void api("/api/refurbished", { method: "POST", body: JSON.stringify({ model: String(data.get("model")), storage: String(data.get("storage") || ""), condition: String(data.get("condition") || ""), purchaseCents: dollarsToCents(String(data.get("cost"))) }) }).then(() => { event.currentTarget.reset(); load(); });
      }}>
        <Input name="model" placeholder="Model" required />
        <Input name="storage" placeholder="Storage" />
        <Input name="condition" placeholder="Condition" />
        <Input name="cost" placeholder="Purchase cost" required />
        <Button type="submit" disabled={!session.online}>Add handset</Button>
      </form>
    </div>
  );
}
