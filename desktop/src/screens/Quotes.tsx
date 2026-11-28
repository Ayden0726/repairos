import { useEffect, useState } from "react";
import { formatAud } from "@workshop/domain";
import { api } from "@/api";
import { Button } from "@/components/ui/button";

type QuoteRow = {
  jobId: string;
  number: string;
  jobStatus: string;
  customerName: string;
  customerPhone: string;
  device: string;
  quoteId: string | null;
  quoteStatus: string;
  version: number | null;
  totalCents: number | null;
  expiresOn: string | null;
  promisedOn: string | null;
  partsEta: string | null;
  nextAction: string;
};

export function Quotes() {
  const [status, setStatus] = useState("active");
  const [rows, setRows] = useState<QuoteRow[]>([]);
  const [error, setError] = useState("");

  function load(next = status) {
    void api<{ quotes: QuoteRow[] }>(`/api/quotes?status=${encodeURIComponent(next)}`)
      .then((result) => setRows(result.quotes))
      .catch((caught: unknown) => setError(caught instanceof Error ? caught.message : "Quotes could not be loaded."));
  }

  useEffect(() => {
    load(status);
  }, [status]);

  return (
    <section>
      <h1 className="mb-1 text-2xl font-semibold">Quotes</h1>
      <p className="mb-4 text-[#526070]">Open a ticket to edit the quote — scan parts, issue, approve, PDF, or SMS.</p>
      {error ? <p className="mb-3 text-[#9b2c2c]">{error}</p> : null}
      <div className="mb-4 flex flex-wrap gap-2">
        {[
          ["active", "Needs attention"],
          ["draft", "Draft"],
          ["issued", "Issued"],
          ["approved", "Approved"],
          ["all", "All open jobs"],
        ].map(([id, label]) => (
          <Button key={id} variant={status === id ? "default" : "secondary"} onClick={() => setStatus(id)}>
            {label}
          </Button>
        ))}
        <Button variant="secondary" onClick={() => load()}>Refresh</Button>
      </div>
      {rows.length === 0 ? <p className="text-[#526070]">No quotes in this view.</p> : null}
      <div className="grid gap-2">
        {rows.map((row) => (
          <a
            key={row.jobId}
            href={`#/jobs/${encodeURIComponent(row.jobId)}`}
            className="card block no-underline text-inherit hover:border-[#2a5f9e]"
          >
            <div className="font-semibold">
              {row.number} · {row.customerName}
              {row.device ? ` · ${row.device}` : ""}
            </div>
            <div className="text-sm text-[#526070]">
              Quote {row.quoteStatus}
              {row.version != null ? ` v${row.version}` : ""}
              {row.totalCents != null ? ` · ${formatAud(row.totalCents)}` : ""}
              {row.expiresOn ? ` · expires ${row.expiresOn}` : ""}
              {row.promisedOn ? ` · promise ${row.promisedOn}` : ""}
              {row.partsEta ? ` · parts ${row.partsEta}` : ""}
            </div>
            {row.nextAction ? <div className="mt-1 text-sm text-[#2a5f9e]">{row.nextAction}</div> : null}
          </a>
        ))}
      </div>
    </section>
  );
}
