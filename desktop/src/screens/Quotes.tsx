import { useEffect, useMemo, useState } from "react";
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

type QuoteStats = {
  draft: { count: number; valueCents: number };
  awaitingApproval: { count: number; valueCents: number };
  accepted: { count: number; valueCents: number };
  declined: { count: number; valueCents: number };
  expired: { count: number; valueCents: number };
  outstandingValueCents: number;
  acceptanceRate: number;
};

type RepairService = { id: string; name: string; labourCents: number; estimatedMinutes: number };
type PartQuality = { id: string; name: string; description: string; recommended: boolean };
type QuickResult = {
  serviceName: string;
  labourRule: string;
  estimatedMinutes: number;
  stockAvailable: number;
  pricing: { partSellCents: number; labourCents: number; totalCents: number };
  alternatives: Array<{ qualityId: string; qualityName: string; description: string; totalCents: number; recommended: boolean }>;
};

export function Quotes() {
  const [status, setStatus] = useState("active");
  const [rows, setRows] = useState<QuoteRow[]>([]);
  const [stats, setStats] = useState<QuoteStats | null>(null);
  const [error, setError] = useState("");
  const [info, setInfo] = useState("");
  const [search, setSearch] = useState("");
  const [showQuick, setShowQuick] = useState(false);
  const [services, setServices] = useState<RepairService[]>([]);
  const [qualities, setQualities] = useState<PartQuality[]>([]);
  const [brand, setBrand] = useState("Apple");
  const [model, setModel] = useState("iPhone 15 Pro");
  const [serviceId, setServiceId] = useState("");
  const [qualityId, setQualityId] = useState("");
  const [quick, setQuick] = useState<QuickResult | null>(null);

  function load(next = status) {
    void api<{ quotes: QuoteRow[] }>(`/api/quotes?status=${encodeURIComponent(next)}`)
      .then((result) => setRows(result.quotes))
      .catch((caught: unknown) => setError(caught instanceof Error ? caught.message : "Quotes could not be loaded."));
    void api<QuoteStats>("/api/quotes/stats")
      .then(setStats)
      .catch(() => setStats(null));
  }

  useEffect(() => {
    load(status);
    void api<{ services: RepairService[]; qualities: PartQuality[] }>("/api/repair-catalogue")
      .then((catalogue) => {
        setServices(catalogue.services);
        setQualities(catalogue.qualities);
        const screen = catalogue.services.find((s) => /screen/i.test(s.name)) ?? catalogue.services[0];
        if (screen) setServiceId(screen.id);
        const soft = catalogue.qualities.find((q) => q.recommended) ?? catalogue.qualities[0];
        if (soft) setQualityId(soft.id);
      })
      .catch(() => undefined);
  }, [status]);

  const filtered = useMemo(() => {
    const q = search.trim().toLowerCase();
    if (!q) return rows;
    return rows.filter((row) =>
      `${row.number} ${row.customerName} ${row.customerPhone} ${row.device} ${row.nextAction}`.toLowerCase().includes(q),
    );
  }, [rows, search]);

  async function calculateQuick(nextQualityId = qualityId) {
    setError("");
    try {
      const result = await api<QuickResult>("/api/quotes/quick", {
        method: "POST",
        body: JSON.stringify({
          deviceCategory: "phone",
          brand,
          model,
          serviceId,
          qualityId: nextQualityId || undefined,
        }),
      });
      setQuick(result);
      setInfo("Estimate calculated — no customer or ticket was created.");
    } catch (caught: unknown) {
      setError(caught instanceof Error ? caught.message : "Quick quote failed.");
    }
  }

  return (
    <section>
      <div className="mb-4 flex flex-wrap items-start justify-between gap-3">
        <div>
          <h1 className="mb-1 text-2xl font-semibold">Quotes</h1>
          <p className="text-[#526070]">Quick estimates, formal quotes, and a live desk of every open quote.</p>
        </div>
        <div className="flex flex-wrap gap-2">
          <Button variant={showQuick ? "default" : "secondary"} onClick={() => setShowQuick((v) => !v)}>
            Quick quote
          </Button>
          <Button variant="secondary" onClick={() => load()}>Refresh</Button>
        </div>
      </div>

      {stats ? (
        <div className="mb-4 grid gap-2 sm:grid-cols-3 lg:grid-cols-7">
          {[
            ["Draft", stats.draft.count],
            ["Awaiting", stats.awaitingApproval.count],
            ["Accepted", stats.accepted.count],
            ["Declined", stats.declined.count],
            ["Expired", stats.expired.count],
            ["Outstanding", formatAud(stats.outstandingValueCents)],
            ["Accept %", stats.acceptanceRate ? `${stats.acceptanceRate}%` : "—"],
          ].map(([label, value]) => (
            <div key={String(label)} className="card py-3">
              <div className="text-xs text-[#526070]">{label}</div>
              <div className="text-xl font-semibold">{value}</div>
            </div>
          ))}
        </div>
      ) : null}

      {showQuick ? (
        <div className="card mb-4 grid gap-4 lg:grid-cols-[1.4fr_1fr]">
          <div className="grid gap-3">
            <div className="font-semibold">Quick quote · no customer</div>
            <div className="grid gap-2 sm:grid-cols-2">
              <label className="text-sm">
                Brand
                <input className="mt-1 w-full rounded border px-2 py-1" value={brand} onChange={(e) => setBrand(e.target.value)} />
              </label>
              <label className="text-sm">
                Model
                <input className="mt-1 w-full rounded border px-2 py-1" value={model} onChange={(e) => setModel(e.target.value)} />
              </label>
              <label className="text-sm">
                Repair
                <select className="mt-1 w-full rounded border px-2 py-1" value={serviceId} onChange={(e) => setServiceId(e.target.value)}>
                  {services.map((s) => (
                    <option key={s.id} value={s.id}>{s.name}</option>
                  ))}
                </select>
              </label>
              <label className="text-sm">
                Quality
                <select className="mt-1 w-full rounded border px-2 py-1" value={qualityId} onChange={(e) => setQualityId(e.target.value)}>
                  {qualities.map((q) => (
                    <option key={q.id} value={q.id}>{q.name}</option>
                  ))}
                </select>
              </label>
            </div>
            <div className="flex flex-wrap gap-2">
              <Button onClick={() => void calculateQuick()}>Calculate estimate</Button>
              <Button variant="secondary" onClick={() => { setQuick(null); setInfo(""); }}>Reset</Button>
            </div>
            {quick?.alternatives?.length ? (
              <div className="grid gap-1">
                {quick.alternatives.map((alt) => (
                  <button
                    key={alt.qualityId}
                    type="button"
                    className="flex items-center justify-between rounded border px-3 py-2 text-left hover:border-[#2a5f9e]"
                    onClick={() => {
                      setQualityId(alt.qualityId);
                      void calculateQuick(alt.qualityId);
                    }}
                  >
                    <span>
                      <span className="font-medium">{alt.qualityName}</span>
                      <span className="ml-2 text-sm text-[#526070]">{alt.description}</span>
                    </span>
                    <span className="font-semibold">{formatAud(alt.totalCents)}</span>
                  </button>
                ))}
              </div>
            ) : null}
          </div>
          <div className="rounded border bg-[#f7f9fb] p-4">
            <div className="text-sm text-[#526070]">Selected quote total</div>
            <div className="text-3xl font-bold text-[#c45c16]">{quick ? formatAud(quick.pricing.totalCents) : "—"}</div>
            {quick ? (
              <p className="mt-2 text-sm text-[#526070]">
                Part {formatAud(quick.pricing.partSellCents)} · Labour {formatAud(quick.pricing.labourCents)}
                <br />
                {quick.serviceName} · {quick.labourRule} · ~{quick.estimatedMinutes} min · stock {quick.stockAvailable}
              </p>
            ) : (
              <p className="mt-2 text-sm text-[#526070]">Pick device, repair and quality, then calculate.</p>
            )}
          </div>
        </div>
      ) : null}

      {error ? <p className="mb-3 text-[#9b2c2c]">{error}</p> : null}
      {info ? <p className="mb-3 text-[#2a5f9e]">{info}</p> : null}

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
        <input
          className="min-w-[220px] flex-1 rounded border px-2 py-1"
          placeholder="Search customer, phone, device…"
          value={search}
          onChange={(e) => setSearch(e.target.value)}
        />
      </div>
      {filtered.length === 0 ? <p className="text-[#526070]">No quotes in this view.</p> : null}
      <div className="grid gap-2">
        {filtered.map((row) => (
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
