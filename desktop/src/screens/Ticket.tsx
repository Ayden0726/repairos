import { formatAud } from "@workshop/domain";
import { useEffect, useState } from "react";
import { ApiError, api, apiBase, currentToken, printDocument } from "@/api";
import { Button } from "@/components/ui/button";
import { Dialog, DialogContent, DialogDescription, DialogHeader, DialogTitle } from "@/components/ui/dialog";
import { Input } from "@/components/ui/input";
import { dollarsToCents, formatDate, formatWhen } from "@/format";
import { Status } from "@/screens/Jobs";
import { useSession } from "@/session";

type Line = { id: string; kind: string; description: string; qty: number; unitCents: number; partId: string | null };
type Summary = { partsCents: number; labourCents: number; discountCents: number; gstCents: number; totalCents: number; lines: Line[] };
type Money = {
  creditCents: number;
  repairDueCents: number;
  diagnosticDueCents: number;
  squareRepairCents: number;
  squareDiagnosticCents: number;
  overpaidCents: number;
};
type Check = { id: string; phase: string; label: string; result: string | null; notes: string };
type Bundle = {
  job: Record<string, string | null>;
  customer: Record<string, string | null> | null;
  quote: { id: string; status: string; expires_on?: string | null; lines: Line[]; summary: Summary } | null;
  invoice: { id: string; total_cents: number; status: string } | null;
  money: Money;
  needsFreshApproval: boolean;
  policyText: string;
  payments: { id: string; kind: string; amount_cents: number; status: string; method: string; reconciliation: string; sandbox?: number }[];
  notes: { id: string; body: string; at: string }[];
  checks: Check[];
  timers: { id: string; started_at: string; paused_at: string | null; ended_at: string | null; technician_name: string }[];
  signatures: { id: string; document: string; signer_name: string; signed_at: string; method: string; sandbox: number }[];
  messages: { id: string; template: string; status: string; created_at: string }[];
  supplierOrders: { id: string; part_name: string; qty: number; qty_received: number; status: string; eta: string | null }[];
  reservations: { id: string; part_id: string; qty: number; status: string }[];
  handover: { collector_name: string; staff_name: string; at: string } | null;
  benchSeconds: number;
  presets?: { id: string; repair_type: string; device_model: string }[];
};

export function Ticket({ id }: { id: string }) {
  const session = useSession();
  const [bundle, setBundle] = useState<Bundle | null>(null);
  const [error, setError] = useState("");
  const [info, setInfo] = useState("");
  const [link, setLink] = useState<{ url: string; qrDataUrl: string; localOnly: boolean } | null>(null);
  const [checkout, setCheckout] = useState<{ checkoutId: string; paymentId: string; amountCents: number; status: string; mode: string } | null>(null);
  const [labourChoice, setLabourChoice] = useState<{
    barcode: string;
    presets: { id: string; repair_type: string; device_model: string; labour_cents?: number }[];
  } | null>(null);

  function load() {
    void api<Bundle>(`/api/jobs/${id}`)
      .then((result) => {
        setBundle(result);
        setError("");
      })
      .catch((caught: unknown) => setError(caught instanceof Error ? caught.message : "This job could not be opened."));
  }

  useEffect(() => { load(); }, [id]);

  useEffect(() => {
    const onScan = (event: Event) => {
      const barcode = (event as CustomEvent<string>).detail;
      void scan(barcode);
    };
    window.addEventListener("workshop-scan", onScan);
    return () => window.removeEventListener("workshop-scan", onScan);
  });

  async function run(action: () => Promise<unknown>, done: string) {
    if (!session.online) {
      setError("The server has not confirmed this. Nothing was saved.");
      return;
    }
    setError("");
    setInfo("");
    try {
      await action();
      setInfo(done);
      load();
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : "That was not saved.");
    }
  }

  async function scan(barcode: string, presetId?: string, authorisedLabourCents?: number) {
    setError("");
    setInfo("");
    try {
      await api(`/api/jobs/${id}/quote/scan`, { method: "POST", body: JSON.stringify({ barcode, presetId, authorisedLabourCents }) });
      setLabourChoice(null);
      setInfo(authorisedLabourCents != null ? "Part added with authorised labour." : "Part added. Labour is grouped after the parts.");
      load();
    } catch (caught) {
      const message = caught instanceof Error ? caught.message : "The part was not added.";
      const detail = caught instanceof ApiError
        ? (caught.detail as { choices?: { id: string; repair_type: string; device_model: string; labour_cents?: number }[]; barcode?: string })
        : undefined;
      if (message.includes("repair service") || message.includes("authorised labour") || detail?.choices) {
        if (detail?.choices?.length) {
          setLabourChoice({ barcode: detail.barcode || barcode, presets: detail.choices });
          return;
        }
        const settings = await api<{ presets: { id: string; repair_type: string; device_model: string }[] }>("/api/settings");
        setLabourChoice({ barcode, presets: settings.presets });
        return;
      }
      setError(message);
    }
  }

  if (!bundle) return <p>{error || "Opening the job…"}</p>;
  const job = bundle.job;
  const due = bundle.money.squareRepairCents + bundle.money.squareDiagnosticCents;
  const closed = job.status === "collected" || job.status === "cancelled";

  return (
    <section>
      <div className="mb-3 flex flex-wrap items-start justify-between gap-3">
        <div>
          <p className="text-sm text-[#526070]">{job.number}</p>
          <h1 className="text-2xl font-semibold">{job.brand} {job.model}</h1>
          <Status status={String(job.status)} />
        </div>
        <div className="flex flex-wrap gap-2">
          <Button variant="secondary" disabled={!session.online} onClick={() => void printDocument(`/api/jobs/${id}/label.pdf`, "label")}>Print job label</Button>
          <Button variant="secondary" onClick={() => void printDocument(`/api/jobs/${id}/quote.pdf`, "a4")}>Quote PDF</Button>
          <Button variant="secondary" onClick={() => void printDocument(`/api/jobs/${id}/invoice.pdf`, "a4")}>Invoice PDF</Button>
        </div>
      </div>
      <div className="card mb-3">
        <strong>Next: {job.next_action}</strong>
        {bundle.needsFreshApproval ? <p>The quote changed. It needs a fresh approval before another charge.</p> : null}
        <div className="mt-2 flex flex-wrap gap-2">
          {!job.terms_delivered_at ? <Button disabled={!session.online} onClick={() => void run(() => api(`/api/jobs/${id}/terms`, { method: "POST", body: JSON.stringify({ method: "in_person" }) }), "Terms recorded as given in person.")}>Terms given in person</Button> : null}
          {!job.terms_delivered_at ? <Button variant="secondary" disabled={!session.online} onClick={() => void run(() => api(`/api/jobs/${id}/terms`, { method: "POST", body: JSON.stringify({ method: "print" }) }), "Printed delivery recorded.")}>Record printed terms</Button> : null}
          {job.status === "ready_for_pickup" ? <span>Tray {job.tray || "cleared"} · Balance {formatAud(due)}</span> : null}
        </div>
      </div>
      {error ? <p className="mb-3 text-[#9b2c2c]">{error}</p> : null}
      {info ? <p className="mb-3 text-[#0f7b4c]">{info}</p> : null}
      <div className="ticket">
        <div className="grid gap-3">
          <section className="card">
            <h2 className="font-semibold">Customer</h2>
            <p>{bundle.customer?.name}</p>
            <p>{bundle.customer?.phone}</p>
            <p>{bundle.customer?.email}</p>
            {bundle.customer?.id ? <a href={`#/customers/${bundle.customer.id}`}>Open customer</a> : null}
          </section>
          <section className="card">
            <h2 className="font-semibold">Device</h2>
            <p>{job.device_type} · {job.brand} {job.model}</p>
            <p>Fault: {job.fault}</p>
            <p>Damage: {job.damage || "None recorded"}</p>
            <p>Accessories: {job.accessories || "None recorded"}</p>
            <p>IMEI: {job.imei || "Not recorded"}</p>
            <p>Serial: {job.serial_number || "Not recorded"}</p>
            <p>{job.intake_mode === "assessment" ? "Assessment only. The device is not accepted for repair until the quote is approved." : "Accepted for repair."}</p>
            <p>Promised: {formatDate(job.promised_on)}</p>
            <form className="mt-2 flex gap-2" onSubmit={(event) => { event.preventDefault(); const date = String(new FormData(event.currentTarget).get("date")); void run(() => api(`/api/jobs/${id}/promise`, { method: "POST", body: JSON.stringify({ date }) }), "Promised date saved."); }}>
              <Input name="date" type="date" required />
              <Button type="submit" variant="secondary" disabled={!session.online}>Set</Button>
            </form>
          </section>
          <section className="card">
            <h2 className="font-semibold">Tray</h2>
            <p>Current location: {job.tray || "Not assigned"}</p>
            {!closed ? (
              <form className="mt-2 flex gap-2" onSubmit={(event) => { event.preventDefault(); const location = String(new FormData(event.currentTarget).get("location")); void run(() => api(`/api/jobs/${id}/tray`, { method: "POST", body: JSON.stringify({ location }) }), `Moved to ${location}.`); }}>
                <Input name="location" placeholder="B-04" required />
                <Button type="submit" disabled={!session.online}>Move</Button>
              </form>
            ) : <p>The tray was cleared at handover. The move history stays on the job.</p>}
          </section>
          <Photo jobId={id} online={session.online} onDone={() => setInfo("Attachment saved privately.")} />
        </div>
        <div className="grid gap-3">
          <Notes jobId={id} notes={bundle.notes} online={session.online} onSaved={load} />
          <section className="card">
            <h2 className="font-semibold">Checks</h2>
            {bundle.checks.length === 0 ? <p>Checks appear after the quote is approved and a repair preset is linked.</p> : null}
            {bundle.checks.map((item) => (
              <div key={item.id} className="mb-2 flex flex-wrap items-center gap-2">
                <span className="w-16 text-sm uppercase text-[#526070]">{item.phase}</span>
                <span className="flex-1">{item.label}</span>
                <span>{item.result || "Not recorded"}</span>
                {(["pass", "fail", "na"] as const).map((result) => (
                  <Button key={result} variant="secondary" size="sm" disabled={!session.online} onClick={() => void run(() => api(`/api/jobs/${id}/checks`, { method: "POST", body: JSON.stringify({ itemId: item.id, result }) }), `${item.label}: ${result}`)}>{result}</Button>
                ))}
              </div>
            ))}
            <Button disabled={!session.online || closed} onClick={() => void run(() => api(`/api/jobs/${id}/ready`, { method: "POST", body: "{}" }), "Marked ready for pickup.")}>Ready for pickup</Button>
          </section>
          <Timer jobId={id} timers={bundle.timers} seconds={bundle.benchSeconds} online={session.online} onChange={load} />
        </div>
        <div className="grid gap-3">
          <section className="card">
            <h2 className="font-semibold">Quote</h2>
            <p className="text-sm text-[#526070]">{bundle.policyText}</p>
            <form className="my-2 flex flex-wrap gap-2" onSubmit={(event) => { event.preventDefault(); const barcode = String(new FormData(event.currentTarget).get("barcode")); void scan(barcode); event.currentTarget.reset(); }}>
              <Input name="barcode" placeholder="Scan a part" disabled={closed} />
              <Button type="submit" variant="secondary" disabled={!session.online || closed}>Add</Button>
            </form>
            <LineTable
              lines={bundle.quote?.summary.lines ?? bundle.quote?.lines ?? []}
              canEdit={!closed && session.online && bundle.quote?.status === "draft"}
              onRemove={(lineId) => void run(() => api(`/api/jobs/${id}/quote/lines/${lineId}`, { method: "DELETE" }), "Line removed.")}
            />
            {bundle.quote?.summary ? (
              <div className="mt-2 grid gap-1 text-sm">
                <p>Parts {formatAud(bundle.quote.summary.partsCents)}</p>
                <p>Labour {formatAud(bundle.quote.summary.labourCents)}</p>
                {bundle.quote.summary.discountCents !== 0 ? <p>Discount {formatAud(bundle.quote.summary.discountCents)}</p> : null}
                <p>GST included {formatAud(bundle.quote.summary.gstCents)}</p>
                <p className="font-semibold">Total {formatAud(bundle.quote.summary.totalCents)}</p>
              </div>
            ) : <p>No quote yet.</p>}
            {!closed && session.online ? (
              <form
                className="mt-2 flex flex-wrap gap-2"
                onSubmit={(event) => {
                  event.preventDefault();
                  const data = new FormData(event.currentTarget);
                  const description = String(data.get("discountLabel") || "Discount");
                  const amountCents = dollarsToCents(String(data.get("discount")));
                  void run(
                    () => api(`/api/jobs/${id}/quote/discount`, { method: "POST", body: JSON.stringify({ description, amountCents }) }),
                    "Discount added.",
                  );
                  event.currentTarget.reset();
                }}
              >
                <Input name="discountLabel" placeholder="Discount label" defaultValue="Goodwill discount" />
                <Input name="discount" placeholder="Amount, e.g. 20.00" />
                <Button type="submit" variant="secondary">Add discount</Button>
              </form>
            ) : null}
            <div className="mt-2 flex flex-wrap gap-2">
              <Button disabled={!session.online || closed} onClick={() => void run(() => api(`/api/jobs/${id}/quote/issue`, { method: "POST" }), "Quote issued.")}>Issue quote</Button>
              <Button disabled={!session.online || closed} onClick={() => void run(() => api(`/api/jobs/${id}/quote/approve`, { method: "POST", body: "{}", idempotency: true }), "Quote approved and stock reserved.")}>Approve quote</Button>
              <Button variant="secondary" disabled={!session.online || closed} onClick={() => void run(() => api(`/api/jobs/${id}/quote/decline`, { method: "POST" }), "Quote declined. The diagnostic fee stays payable.")}>Decline</Button>
            </div>
            <p className="mt-2">Repair total {bundle.invoice ? formatAud(bundle.invoice.total_cents) : "not invoiced"}</p>
            <p>Diagnostic payment applied {formatAud(bundle.money.creditCents)}</p>
            <p>Remaining balance {formatAud(due)}</p>
            <p>Send to Square {formatAud(bundle.money.squareRepairCents)}</p>
          </section>
          <Payments jobId={id} invoiceId={bundle.invoice?.id} money={bundle.money} payments={bundle.payments} online={session.online} checkout={checkout} onCheckout={setCheckout} onDone={load} setError={setError} setInfo={setInfo} />
          <section className="card">
            <h2 className="font-semibold">Signatures</h2>
            <div className="flex flex-wrap gap-2">
              {(["intake", "quote", "pickup"] as const).map((document) => (
                <Button key={document} variant="secondary" disabled={!session.online} onClick={() => void api<{ url: string; qrDataUrl: string; localOnly: boolean }>(`/api/jobs/${id}/signing-links`, { method: "POST", body: JSON.stringify({ document }) }).then(setLink).catch((caught: unknown) => setError(caught instanceof Error ? caught.message : "Link was not created."))}>{document} link</Button>
              ))}
            </div>
            {bundle.signatures.map((item) => (
              <p key={item.id}>{item.document} · {item.signer_name} · {formatWhen(item.signed_at)} · {item.method}{item.sandbox ? " · sandbox, not a physical Terminal" : ""}</p>
            ))}
            <p className="text-sm text-[#526070]">Live Terminal signing stays off until the owner verifies the Square account and records a test on the physical Terminal.</p>
          </section>
          <section className="card">
            <h2 className="font-semibold">Parts on this job</h2>
            {bundle.reservations.map((row) => (
              <div key={row.id} className="mb-2 flex items-center justify-between gap-2">
                <span>{row.status} × {row.qty}</span>
                {row.status === "reserved" ? <Button size="sm" disabled={!session.online} onClick={() => void run(() => api(`/api/jobs/${id}/fit`, { method: "POST", body: JSON.stringify({ partId: row.part_id, qty: row.qty }) }), "Part fitted and stock deducted.")}>Fit</Button> : null}
              </div>
            ))}
            {bundle.supplierOrders.map((order) => <p key={order.id}>{order.part_name} · {order.status} · received {order.qty_received}/{order.qty}{order.eta ? ` · ETA ${formatDate(order.eta)}` : ""}</p>)}
            <OrderPart jobId={id} online={session.online} onDone={load} />
          </section>
          {job.status === "ready_for_pickup" ? <Handover jobId={id} due={due} tray={job.tray} online={session.online} onDone={load} /> : null}
          {bundle.handover ? <p className="card">Collected by {bundle.handover.collector_name}. Handed over by {bundle.handover.staff_name} at {formatWhen(bundle.handover.at)}.</p> : null}
          <Messages jobId={id} messages={bundle.messages} online={session.online} onDone={load} />
        </div>
      </div>
      <Dialog open={Boolean(link)} onOpenChange={(open) => { if (!open) setLink(null); }}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>Customer signing link</DialogTitle>
            <DialogDescription>This link is only for this job and document. It expires. The page clears after the customer submits.</DialogDescription>
          </DialogHeader>
          {link?.localOnly ? <p>This address is not public HTTPS, so it is for a tablet on the counter. SMS is held until a public https address is configured.</p> : null}
          {link ? <img src={link.qrDataUrl} alt="QR code for the customer signing page" width={240} height={240} /> : null}
          <p className="break-all text-sm">{link?.url}</p>
        </DialogContent>
      </Dialog>
      <Dialog open={Boolean(labourChoice)} onOpenChange={(open) => { if (!open) setLabourChoice(null); }}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>Choose the repair service</DialogTitle>
            <DialogDescription>No single preset matched this part. Labour is added once for the service you choose.</DialogDescription>
          </DialogHeader>
          <div className="grid gap-2">
            {labourChoice?.presets.map((preset) => (
              <Button key={preset.id} variant="secondary" onClick={() => void scan(labourChoice.barcode, preset.id)}>
                {preset.device_model} · {preset.repair_type}
                {preset.labour_cents != null ? ` · ${formatAud(preset.labour_cents)}` : ""}
              </Button>
            ))}
          </div>
          {session.user?.role === "owner" || session.user?.role === "admin" ? (
            <form className="flex gap-2" onSubmit={(event) => { event.preventDefault(); if (!labourChoice) return; void scan(labourChoice.barcode, undefined, dollarsToCents(String(new FormData(event.currentTarget).get("labour")))); }}>
              <Input name="labour" placeholder="Authorised labour, e.g. 20.00" />
              <Button type="submit">Use this labour</Button>
            </form>
          ) : null}
        </DialogContent>
      </Dialog>
    </section>
  );
}

function LineTable({
  lines,
  canEdit = false,
  onRemove,
}: {
  lines: Line[];
  canEdit?: boolean;
  onRemove?: (lineId: string) => void;
}) {
  if (lines.length === 0) return <p>No lines yet. Scanning a part does not take it out of stock.</p>;
  return (
    <table className="data">
      <tbody>
        {lines.map((line) => (
          <tr key={line.id}>
            <td>{line.kind === "labour" ? "Labour · " : line.kind === "discount" ? "Discount · " : ""}{line.description}</td>
            <td className="w-12">{line.qty}</td>
            <td className="w-24">{formatAud(line.unitCents * line.qty)}</td>
            <td className="w-20">
              {canEdit && onRemove ? (
                <Button size="sm" variant="secondary" onClick={() => onRemove(line.id)}>Remove</Button>
              ) : null}
            </td>
          </tr>
        ))}
      </tbody>
    </table>
  );
}

function Notes({ jobId, notes, online, onSaved }: { jobId: string; notes: { id: string; body: string; at: string }[]; online: boolean; onSaved: () => void }) {
  return (
    <section className="card">
      <h2 className="font-semibold">Notes</h2>
      {notes.map((note) => <p key={note.id}>{formatWhen(note.at)} · {note.body}</p>)}
      <form className="mt-2 flex gap-2" onSubmit={(event) => { event.preventDefault(); const body = String(new FormData(event.currentTarget).get("body")); void api(`/api/jobs/${jobId}/notes`, { method: "POST", body: JSON.stringify({ body }) }).then(() => { event.currentTarget.reset(); onSaved(); }); }}>
        <Input name="body" required placeholder="Bench note" />
        <Button type="submit" variant="secondary" disabled={!online}>Add</Button>
      </form>
    </section>
  );
}

function Timer({ jobId, timers, seconds, online, onChange }: { jobId: string; timers: Bundle["timers"]; seconds: number; online: boolean; onChange: () => void }) {
  const active = timers.find((timer) => !timer.ended_at);
  return (
    <section className="card">
      <h2 className="font-semibold">Repair timer</h2>
      <p>Bench time {Math.floor(seconds / 60)} min {seconds % 60} sec. Waiting time is not included.</p>
      <div className="mt-2 flex gap-2">
        <Button disabled={!online} onClick={() => void api(`/api/jobs/${jobId}/timers`, { method: "POST" }).then(onChange)}>Start</Button>
        {active ? <Button variant="secondary" disabled={!online} onClick={() => void api(`/api/timers/${active.id}/${active.paused_at ? "resume" : "pause"}`, { method: "POST" }).then(onChange)}>{active.paused_at ? "Resume" : "Pause"}</Button> : null}
        {active ? <Button variant="secondary" disabled={!online} onClick={() => void api(`/api/timers/${active.id}/stop`, { method: "POST" }).then(onChange)}>Stop</Button> : null}
      </div>
    </section>
  );
}

function Payments(props: {
  jobId: string;
  invoiceId?: string;
  money: Money;
  payments: Bundle["payments"];
  online: boolean;
  checkout: { checkoutId: string; paymentId: string; amountCents: number; status: string; mode: string } | null;
  onCheckout: (value: { checkoutId: string; paymentId: string; amountCents: number; status: string; mode: string } | null) => void;
  onDone: () => void;
  setError: (value: string) => void;
  setInfo: (value: string) => void;
}) {
  return (
    <section className="card">
      <h2 className="font-semibold">Payment</h2>
      <form className="mb-2 flex gap-2" onSubmit={(event) => {
        event.preventDefault();
        const amount = dollarsToCents(String(new FormData(event.currentTarget).get("amount")));
        void api(`/api/jobs/${props.jobId}/payments/diagnostic`, { method: "POST", body: JSON.stringify({ amountCents: amount, method: "cash" }), idempotency: true })
          .then(() => { props.setInfo("Diagnostic payment saved."); props.onDone(); })
          .catch((caught: unknown) => props.setError(caught instanceof Error ? caught.message : "Payment was not saved."));
      }}>
        <Input name="amount" placeholder="Diagnostic amount, e.g. 30.00" />
        <Button type="submit" variant="secondary" disabled={!props.online}>Take diagnostic</Button>
      </form>
      {props.invoiceId ? (
        <Button disabled={!props.online} onClick={() => void api<{ checkoutId: string; paymentId: string; amountCents: number; status: string; mode: string }>(`/api/invoices/${props.invoiceId}/terminal`, { method: "POST", body: "{}", idempotency: true }).then((result) => { props.onCheckout(result); props.setInfo(`Square checkout is ${result.status}. Amount ${formatAud(result.amountCents)}.`); })}>Pay on Square Terminal</Button>
      ) : <p>Approve the quote before sending a repair balance to Square.</p>}
      {props.checkout ? (
        <div className="mt-2 rounded-md bg-[#e8f1ff] p-3">
          <p>Checkout {props.checkout.status} · {props.checkout.mode} · {formatAud(props.checkout.amountCents)}</p>
          <p>This stays here until the payment is confirmed, fails, or is cancelled.</p>
          {props.checkout.mode === "sandbox" ? <Button className="mt-2" variant="secondary" onClick={() => void api("/api/square/sandbox/confirm", { method: "POST", body: JSON.stringify({ checkoutId: props.checkout?.checkoutId }) }).then(() => { props.setInfo("Sandbox payment confirmed. This was not a live Terminal charge."); props.onCheckout(null); props.onDone(); })}>Confirm sandbox payment</Button> : null}
          <Button className="mt-2" variant="secondary" onClick={() => void api(`/api/payments/${props.checkout?.paymentId}/recheck`, { method: "POST" }).then(() => props.setInfo("Checkout rechecked."))}>Recheck</Button>
        </div>
      ) : null}
      {props.payments.map((payment) => (
        <p key={payment.id}>{payment.kind} · {formatAud(payment.amount_cents)} · {payment.status} · {payment.method}{payment.sandbox ? " · sandbox, not a live Terminal charge" : ""}{payment.reconciliation === "needs" ? " · needs reconciliation" : ""}</p>
      ))}
    </section>
  );
}

function OrderPart({ jobId, online, onDone }: { jobId: string; online: boolean; onDone: () => void }) {
  const [parts, setParts] = useState<{ id: string; name: string; sku: string }[]>([]);
  useEffect(() => { void api<{ parts: { id: string; name: string; sku: string }[] }>("/api/parts").then((result) => setParts(result.parts)); }, []);
  return (
    <form className="mt-2 grid gap-2" onSubmit={(event) => {
      event.preventDefault();
      const data = new FormData(event.currentTarget);
      void api("/api/supplier-orders", { method: "POST", body: JSON.stringify({ jobId, partId: String(data.get("partId")), supplier: String(data.get("supplier")), qty: Number(data.get("qty")), eta: String(data.get("eta") || "") || undefined }) }).then(onDone);
    }}>
      <select name="partId" className="h-11 rounded-md border border-[#c5ceda] px-2" required>
        <option value="">Part to order</option>
        {parts.map((part) => <option key={part.id} value={part.id}>{part.sku} · {part.name}</option>)}
      </select>
      <Input name="supplier" placeholder="Supplier" required />
      <Input name="qty" type="number" min={1} defaultValue={1} required />
      <Input name="eta" type="date" />
      <Button type="submit" variant="secondary" disabled={!online}>Create supplier order</Button>
    </form>
  );
}

function Handover({ jobId, due, tray, online, onDone }: { jobId: string; due: number; tray: string | null; online: boolean; onDone: () => void }) {
  const [error, setError] = useState("");
  return (
    <form className="card grid gap-2" onSubmit={(event) => {
      event.preventDefault();
      const data = new FormData(event.currentTarget);
      void api(`/api/jobs/${jobId}/handover`, {
        method: "POST",
        body: JSON.stringify({
          collectorName: String(data.get("collector")),
          accessories: String(data.get("accessories") || ""),
          discrepancies: String(data.get("discrepancies") || ""),
          balanceAcknowledged: data.get("ack") === "on",
        }),
      }).then(onDone).catch((caught: unknown) => setError(caught instanceof Error ? caught.message : "Handover was not saved."));
    }}>
      <h2 className="font-semibold">Handover</h2>
      <p>Tray {tray || "none"} · Balance {formatAud(due)}</p>
      <Input name="collector" placeholder="Who collected the device" required />
      <Input name="accessories" placeholder="Accessories returned" />
      <Input name="discrepancies" placeholder="Discrepancies" />
      {due > 0 ? <label className="flex items-center gap-2"><input name="ack" type="checkbox" /> The customer has been told the balance is still owing.</label> : null}
      {error ? <p className="text-[#9b2c2c]">{error}</p> : null}
      <Button type="submit" disabled={!online}>Save handover and clear tray</Button>
    </form>
  );
}

function Messages({ jobId, messages, online, onDone }: { jobId: string; messages: Bundle["messages"]; online: boolean; onDone: () => void }) {
  return (
    <section className="card">
      <h2 className="font-semibold">Messages</h2>
      <div className="flex flex-wrap gap-2">
        {(["quote", "parts_delay", "ready"] as const).map((template) => (
          <Button key={template} variant="secondary" disabled={!online} onClick={() => void api(`/api/jobs/${jobId}/messages`, { method: "POST", body: JSON.stringify({ template }) }).then(onDone)}>{template === "ready" ? "Ready SMS" : template === "quote" ? "Quote SMS" : "Parts delay SMS"}</Button>
        ))}
      </div>
      {messages.map((message) => <p key={message.id}>{message.template} · {message.status} · {formatWhen(message.created_at)}</p>)}
      <p className="text-sm text-[#526070]">Without an SMS provider the status is simulated, not delivered.</p>
    </section>
  );
}

function Photo({ jobId, online, onDone }: { jobId: string; online: boolean; onDone: () => void }) {
  return (
    <form className="card" onSubmit={(event) => {
      event.preventDefault();
      const file = (event.currentTarget.elements.namedItem("file") as HTMLInputElement).files?.[0];
      if (!file) return;
      const body = new FormData();
      body.set("file", file);
      body.set("kind", "intake");
      const headers: Record<string, string> = {};
      const token = currentToken();
      if (token) headers.authorization = `Bearer ${token}`;
      void fetch(`${apiBase()}/api/jobs/${jobId}/attachments`, { method: "POST", body, headers }).then(onDone);
    }}>
      <h2 className="font-semibold">Photos and reports</h2>
      <p className="text-sm text-[#526070]">Intake photos and a 3uTools screenshot or PDF stay private to signed-in staff.</p>
      <input name="file" type="file" accept="image/jpeg,image/png,image/webp,application/pdf" className="mt-2 block" />
      <Button className="mt-2" type="submit" variant="secondary" disabled={!online}>Attach</Button>
    </form>
  );
}

