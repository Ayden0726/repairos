import { formatAud } from "@workshop/domain";
import { useEffect, useState } from "react";
import { api } from "@/api";
import { Input } from "@/components/ui/input";
import { formatWhen } from "@/format";
import { Status } from "@/screens/Jobs";

type Customer = { id: string; name: string; phone: string; email: string };

export function Customers({ path }: { path: string }) {
  const id = path.split("/")[2];
  if (id) return <CustomerDetail id={decodeURIComponent(id)} />;
  return <CustomerSearch />;
}

function CustomerSearch() {
  const [q, setQ] = useState("");
  const [customers, setCustomers] = useState<Customer[]>([]);
  const [error, setError] = useState("");
  useEffect(() => {
    const handle = window.setTimeout(() => {
      void api<{ customers: Customer[] }>(`/api/customers?q=${encodeURIComponent(q)}`)
        .then((result) => setCustomers(result.customers))
        .catch((caught: unknown) => setError(caught instanceof Error ? caught.message : "Search failed."));
    }, 200);
    return () => window.clearTimeout(handle);
  }, [q]);
  return (
    <section>
      <h1 className="text-2xl font-semibold">Customers</h1>
      <p className="mb-3 text-[#526070]">Search by name, phone, or a job number.</p>
      <Input className="mb-3 max-w-md" value={q} onChange={(event) => setQ(event.target.value)} placeholder="Name, phone, or job number" />
      {error ? <p className="text-[#9b2c2c]">{error}</p> : null}
      {customers.length === 0 ? <p>No customers match.</p> : null}
      <div className="grid gap-2">
        {customers.map((customer) => (
          <a key={customer.id} className="card" href={`#/customers/${customer.id}`}>{customer.name}<div className="text-sm text-[#526070]">{customer.phone} {customer.email}</div></a>
        ))}
      </div>
    </section>
  );
}

function CustomerDetail({ id }: { id: string }) {
  const [data, setData] = useState<{
    customer: Customer;
    jobs: { id: string; number: string; brand: string; model: string; fault: string; status: string }[];
    payments: { id: string; kind: string; amount_cents: number; status: string; method: string }[];
    storeCreditCents: number;
    storeCredit: { id: string; amount_cents: number; note: string; created_at: string }[];
    signatures: { id: string; document: string; signed_at: string; number: string }[];
  } | null>(null);
  const [error, setError] = useState("");
  useEffect(() => {
    void api<NonNullable<typeof data>>(`/api/customers/${id}`).then(setData).catch((caught: unknown) => setError(caught instanceof Error ? caught.message : "Customer not found."));
  }, [id]);
  if (!data) return <p>{error || "Loading customer…"}</p>;
  return (
    <section className="grid gap-3">
      <h1 className="text-2xl font-semibold">{data.customer.name}</h1>
      <p>{data.customer.phone} · {data.customer.email}</p>
      <p>Store credit {formatAud(data.storeCreditCents)}</p>
      <section className="card">
        <h2 className="font-semibold">Repairs</h2>
        {data.jobs.map((job) => <p key={job.id}><a href={`#/jobs/${job.id}`}>{job.number}</a> · {job.brand} {job.model} · {job.fault} · <Status status={job.status} /></p>)}
      </section>
      <section className="card">
        <h2 className="font-semibold">Payments and refunds</h2>
        {data.payments.map((payment) => <p key={payment.id}>{payment.kind} · {formatAud(payment.amount_cents)} · {payment.status} · {payment.method}</p>)}
        {data.storeCredit.map((row) => <p key={row.id}>Store credit {formatAud(row.amount_cents)} · {row.note} · {formatWhen(row.created_at)}</p>)}
      </section>
      <section className="card">
        <h2 className="font-semibold">Signed documents</h2>
        {data.signatures.map((item) => <p key={item.id}>{item.number} · {item.document} · {formatWhen(item.signed_at)}</p>)}
      </section>
    </section>
  );
}
