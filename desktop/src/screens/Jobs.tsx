import { JOB_STATUS_LABEL, type JobStatus } from "@workshop/domain";
import { FormEvent, useEffect, useState } from "react";
import { api } from "@/api";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { brisbaneToday, formatAud, formatDate, formatWhen } from "@/format";
import { useSession } from "@/session";

type JobRow = {
  id: string;
  number: string;
  brand: string;
  model: string;
  fault: string;
  status: JobStatus;
  promised_on: string | null;
  next_action: string;
  tray: string | null;
  balanceCents: number | null;
  customer_name: string;
};

const filters = [
  { id: "", label: "All open work" },
  { id: "needs_approval", label: "Needs approval" },
  { id: "waiting_for_parts", label: "Waiting for parts" },
  { id: "ready_for_pickup", label: "Ready for pickup" },
  { id: "overdue", label: "Overdue" },
];

export function Jobs({ path }: { path: string }) {
  if (path.startsWith("/jobs/new")) return <NewRepair />;
  if (path.startsWith("/jobs/schedule")) return <Schedule />;
  return <JobTable />;
}

function JobTable() {
  const [q, setQ] = useState("");
  const [filter, setFilter] = useState("");
  const [jobs, setJobs] = useState<JobRow[]>([]);
  const [loaded, setLoaded] = useState(false);
  const [error, setError] = useState("");

  useEffect(() => {
    const handle = window.setTimeout(() => {
      const params = new URLSearchParams();
      if (q) params.set("q", q);
      if (filter) params.set("filter", filter);
      void api<{ jobs: JobRow[] }>(`/api/jobs?${params.toString()}`)
        .then((result) => {
          setJobs(result.jobs);
          setLoaded(true);
          setError("");
        })
        .catch((caught: unknown) => setError(caught instanceof Error ? caught.message : "Jobs could not be loaded."));
    }, 200);
    return () => window.clearTimeout(handle);
  }, [q, filter]);

  return (
    <section>
      <div className="mb-4 flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 className="text-2xl font-semibold">Jobs</h1>
          <p className="text-[#526070]">Search by name, phone, job number, model, or fault.</p>
        </div>
        <div className="flex gap-2">
          <Button variant="secondary" onClick={() => (window.location.hash = "#/jobs/schedule")}>Today’s schedule</Button>
          <Button onClick={() => (window.location.hash = "#/jobs/new")}>New repair</Button>
        </div>
      </div>
      <div className="mb-3 flex flex-wrap gap-2">
        <Input className="max-w-sm" value={q} onChange={(event) => setQ(event.target.value)} placeholder="Search jobs" />
        {filters.map((item) => (
          <Button key={item.id || "all"} variant={filter === item.id ? "default" : "secondary"} onClick={() => setFilter(item.id)}>{item.label}</Button>
        ))}
      </div>
      {error ? <p className="mb-3 text-[#9b2c2c]">{error}</p> : null}
      {loaded && jobs.length === 0 ? <p className="card">No jobs match that search.</p> : null}
      {jobs.length > 0 ? (
        <table className="data">
          <thead>
            <tr>
              <th>Device</th>
              <th>Fault</th>
              <th>Status</th>
              <th>Promised</th>
              <th>Next action</th>
              {filter === "ready_for_pickup" ? <th>Tray</th> : null}
              {filter === "ready_for_pickup" ? <th>Balance</th> : null}
            </tr>
          </thead>
          <tbody>
            {jobs.map((job) => (
              <tr key={job.id} onClick={() => (window.location.hash = `#/jobs/${job.id}`)} className="cursor-pointer">
                <td><a href={`#/jobs/${job.id}`}>{job.brand} {job.model}</a><div className="text-sm text-[#526070]">{job.number} · {job.customer_name}</div></td>
                <td>{job.fault}</td>
                <td><Status status={job.status} /></td>
                <td>{formatDate(job.promised_on)}</td>
                <td>{job.next_action}</td>
                {filter === "ready_for_pickup" ? <td>{job.tray || "No tray"}</td> : null}
                {filter === "ready_for_pickup" ? <td>{job.balanceCents == null ? "—" : formatAud(job.balanceCents)}</td> : null}
              </tr>
            ))}
          </tbody>
        </table>
      ) : null}
    </section>
  );
}

export function Status({ status }: { status: string }) {
  const label = JOB_STATUS_LABEL[status as JobStatus] ?? status;
  const colour = status === "ready_for_pickup" ? "#0f7b4c" : status === "cancelled" ? "#9b2c2c" : status === "awaiting_approval" || status === "overdue" ? "#8a5a00" : "#1f6feb";
  return <span className="status" style={{ color: colour }}><i />{label}</span>;
}

function NewRepair() {
  const [error, setError] = useState("");
  const [pending, setPending] = useState(false);
  const [brand, setBrand] = useState("");
  const [model, setModel] = useState("");
  const [imei, setImei] = useState("");
  const [imeiHint, setImeiHint] = useState("");

  async function lookupImei() {
    setError("");
    try {
      const result = await api<{
        configured: boolean;
        validChecksum: boolean;
        brand: string;
        model: string;
        message: string;
        imei: string;
      }>("/api/imei/lookup", { method: "POST", body: JSON.stringify({ imei }) });
      setImei(result.imei);
      if (result.brand) setBrand(result.brand);
      if (result.model) setModel(result.model);
      setImeiHint(`${result.message}${result.validChecksum ? " · checksum OK" : " · checksum failed"}`);
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : "IMEI lookup failed.");
    }
  }

  async function onSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const data = new FormData(event.currentTarget);
    setPending(true);
    setError("");
    try {
      const created = await api<{ id: string }>("/api/jobs", {
        method: "POST",
        body: JSON.stringify({
          customer: { name: String(data.get("name")), phone: String(data.get("phone") || ""), email: String(data.get("email") || "") },
          deviceType: String(data.get("deviceType")),
          brand: String(data.get("brand")),
          model: String(data.get("model")),
          imei: String(data.get("imei") || ""),
          serialNumber: String(data.get("serial") || ""),
          fault: String(data.get("fault")),
          damage: String(data.get("damage") || ""),
          accessories: String(data.get("accessories") || ""),
          intakeMode: String(data.get("intakeMode")),
          promisedOn: String(data.get("promisedOn") || "") || undefined,
        }),
      });
      window.location.hash = `#/jobs/${created.id}`;
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : "The job was not created.");
    } finally {
      setPending(false);
    }
  }

  return (
    <section className="mx-auto max-w-2xl">
      <h1 className="mb-1 text-2xl font-semibold">New repair</h1>
      <p className="mb-4 text-[#526070]">Find the customer by entering their details. IMEI and serial are optional. This does not accept the device for repair until the terms are given.</p>
      <form className="card grid gap-3" onSubmit={onSubmit}>
        <label>Customer name<Input name="name" required /></label>
        <label>Phone<Input name="phone" /></label>
        <label>Email<Input name="email" type="email" /></label>
        <label>Device
          <select name="deviceType" className="h-11 w-full rounded-md border border-[#c5ceda] px-3" defaultValue="phone">
            <option value="phone">Phone</option>
            <option value="tablet">Tablet</option>
            <option value="laptop">Laptop</option>
            <option value="desktop">Desktop</option>
          </select>
        </label>
        <label>Brand<Input name="brand" required value={brand} onChange={(event) => setBrand(event.target.value)} /></label>
        <label>Model<Input name="model" required placeholder="Type the model if it is not in a preset" value={model} onChange={(event) => setModel(event.target.value)} /></label>
        <label>Reported fault<Input name="fault" required /></label>
        <label>Existing damage<Input name="damage" /></label>
        <label>Accessories<Input name="accessories" /></label>
        <div className="flex flex-wrap items-end gap-2">
          <label className="min-w-[12rem] flex-1">IMEI<Input name="imei" value={imei} onChange={(event) => setImei(event.target.value)} /></label>
          <Button type="button" variant="secondary" onClick={() => void lookupImei()}>Lookup</Button>
        </div>
        {imeiHint ? <p className="text-sm text-[#526070]">{imeiHint}</p> : null}
        <label>Serial number<Input name="serial" /></label>
        <label>Promised date<Input name="promisedOn" type="date" /></label>
        <fieldset className="grid gap-2">
          <legend>Intake</legend>
          <label className="flex items-center gap-2"><input type="radio" name="intakeMode" value="assessment" defaultChecked /> Assessment only. The device is not accepted for repair yet.</label>
          <label className="flex items-center gap-2"><input type="radio" name="intakeMode" value="repair" /> Accept for repair after the terms and notice are given.</label>
        </fieldset>
        {error ? <p className="text-[#9b2c2c]">{error}</p> : null}
        <Button type="submit" disabled={pending}>{pending ? "Saving…" : "Check in"}</Button>
      </form>
    </section>
  );
}

type Appointment = {
  id: string;
  customer_name: string;
  brand: string;
  model: string;
  fault: string;
  starts_at: string;
  duration_minutes: number;
  status: string;
};

function Schedule() {
  const session = useSession();
  const [date, setDate] = useState(brisbaneToday());
  const [data, setData] = useState<{ appointments: Appointment[]; walkIns: { id: string; number: string; brand: string; model: string; estimate_minutes: number }[]; workloadMinutes: number } | null>(null);
  const [error, setError] = useState("");

  function load(day: string) {
    void api<NonNullable<typeof data>>(`/api/schedule?date=${day}`).then(setData).catch((caught: unknown) => setError(caught instanceof Error ? caught.message : "Schedule failed."));
  }

  useEffect(() => { load(date); }, [date]);

  async function book(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const form = new FormData(event.currentTarget);
    const clock = String(form.get("time") || "09:00");
    try {
      await api("/api/appointments", {
        method: "POST",
        body: JSON.stringify({
          customerName: String(form.get("name")),
          customerPhone: String(form.get("phone") || ""),
          deviceType: String(form.get("deviceType")),
          brand: String(form.get("brand")),
          model: String(form.get("model")),
          fault: String(form.get("fault")),
          startsAt: `${date}T${clock}:00+10:00`,
          durationMinutes: Number(form.get("duration") || 45),
        }),
      });
      event.currentTarget.reset();
      load(date);
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : "The appointment was not booked.");
    }
  }

  return (
    <section>
      <div className="mb-4 flex flex-wrap items-end justify-between gap-3">
        <div>
          <h1 className="text-2xl font-semibold">Schedule</h1>
          <p className="text-[#526070]">Appointments and walk-ins for this Brisbane day. Converting an appointment does not count the time twice.</p>
        </div>
        <label>Date<Input type="date" value={date} onChange={(event) => setDate(event.target.value)} /></label>
      </div>
      {error ? <p className="mb-3 text-[#9b2c2c]">{error}</p> : null}
      <p className="mb-3 font-semibold">Workload {data?.workloadMinutes ?? 0} minutes</p>
      <div className="grid gap-4 lg:grid-cols-2">
        <div className="card">
          <h2 className="mb-2 font-semibold">Booked</h2>
          {(data?.appointments ?? []).length === 0 ? <p>No appointments booked.</p> : null}
          {(data?.appointments ?? []).map((item) => (
            <article key={item.id} className="mb-3 border-b border-[#e4e8ee] pb-3">
              <div>{formatWhen(item.starts_at)} · {item.duration_minutes} min</div>
              <div>{item.customer_name} · {item.brand} {item.model}</div>
              <div className="text-[#526070]">{item.fault}</div>
              <div className="mt-2 flex gap-2">
                <Button disabled={!session.online} onClick={() => void api(`/api/appointments/${item.id}/convert`, { method: "POST", body: JSON.stringify({ intakeMode: "repair" }) }).then((job) => { window.location.hash = `#/jobs/${(job as { id: string }).id}`; })}>Check in</Button>
                <Button variant="secondary" onClick={() => void api(`/api/appointments/${item.id}/cancel`, { method: "POST" }).then(() => load(date))}>Cancel</Button>
              </div>
            </article>
          ))}
        </div>
        <div className="card">
          <h2 className="mb-2 font-semibold">Walk-ins already checked in</h2>
          {(data?.walkIns ?? []).map((job) => (
            <p key={job.id}><a href={`#/jobs/${job.id}`}>{job.number}</a> · {job.brand} {job.model} · {job.estimate_minutes || 30} min</p>
          ))}
          {(data?.walkIns ?? []).length === 0 ? <p>No walk-ins on this day.</p> : null}
        </div>
      </div>
      <form className="card mt-4 grid gap-3 md:grid-cols-2" onSubmit={book}>
        <h2 className="md:col-span-2 font-semibold">Book an appointment</h2>
        <label>Name<Input name="name" required /></label>
        <label>Phone<Input name="phone" /></label>
        <label>Brand<Input name="brand" required /></label>
        <label>Model<Input name="model" required /></label>
        <label>Fault<Input name="fault" required /></label>
        <label>Time (Brisbane)<Input name="time" type="time" defaultValue="09:00" required /></label>
        <label>Minutes<Input name="duration" type="number" min={15} defaultValue={45} required /></label>
        <label>Device
          <select name="deviceType" className="h-11 w-full rounded-md border border-[#c5ceda] px-3" defaultValue="phone">
            <option value="phone">Phone</option>
            <option value="tablet">Tablet</option>
            <option value="laptop">Laptop</option>
            <option value="desktop">Desktop</option>
          </select>
        </label>
        <Button type="submit" disabled={!session.online}>Book</Button>
      </form>
    </section>
  );
}
