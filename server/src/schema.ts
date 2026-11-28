export const SCHEMA = `
CREATE TABLE IF NOT EXISTS users (
  id TEXT PRIMARY KEY,
  name TEXT NOT NULL,
  email TEXT NOT NULL UNIQUE,
  password_hash TEXT NOT NULL,
  pin_hash TEXT,
  role TEXT NOT NULL,
  active INTEGER NOT NULL DEFAULT 1,
  created_at TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS sessions (
  id TEXT PRIMARY KEY,
  user_id TEXT NOT NULL REFERENCES users(id),
  token_hash TEXT NOT NULL UNIQUE,
  created_at TEXT NOT NULL,
  expires_at TEXT NOT NULL,
  revoked_at TEXT
);
CREATE TABLE IF NOT EXISTS audit_log (
  id TEXT PRIMARY KEY,
  at TEXT NOT NULL,
  actor_id TEXT,
  action TEXT NOT NULL,
  entity TEXT NOT NULL,
  entity_id TEXT,
  detail TEXT NOT NULL DEFAULT '{}'
);
CREATE TABLE IF NOT EXISTS settings (
  key TEXT PRIMARY KEY,
  value TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS sequences (
  name TEXT PRIMARY KEY,
  value INTEGER NOT NULL
);
CREATE TABLE IF NOT EXISTS customers (
  id TEXT PRIMARY KEY,
  name TEXT NOT NULL,
  phone TEXT NOT NULL DEFAULT '',
  email TEXT NOT NULL DEFAULT '',
  notes TEXT NOT NULL DEFAULT '',
  created_at TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS jobs (
  id TEXT PRIMARY KEY,
  number TEXT NOT NULL UNIQUE,
  customer_id TEXT NOT NULL REFERENCES customers(id),
  device_type TEXT NOT NULL,
  brand TEXT NOT NULL,
  model TEXT NOT NULL,
  imei TEXT NOT NULL DEFAULT '',
  serial_number TEXT NOT NULL DEFAULT '',
  fault TEXT NOT NULL,
  damage TEXT NOT NULL DEFAULT '',
  accessories TEXT NOT NULL DEFAULT '',
  intake_mode TEXT NOT NULL,
  status TEXT NOT NULL,
  assignee_id TEXT,
  promised_on TEXT,
  next_action TEXT NOT NULL DEFAULT '',
  tray TEXT,
  appointment_id TEXT,
  terms_version_id TEXT,
  terms_delivered_at TEXT,
  terms_delivery_method TEXT,
  diagnostic_cents INTEGER NOT NULL DEFAULT 0,
  diagnostic_disclosed INTEGER NOT NULL DEFAULT 0,
  estimate_minutes INTEGER NOT NULL DEFAULT 0,
  terms_snapshot TEXT,
  ready_exception TEXT,
  created_at TEXT NOT NULL,
  updated_at TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS job_events (
  id TEXT PRIMARY KEY,
  job_id TEXT NOT NULL REFERENCES jobs(id),
  at TEXT NOT NULL,
  actor_id TEXT,
  from_status TEXT,
  to_status TEXT NOT NULL,
  note TEXT NOT NULL DEFAULT ''
);
CREATE TABLE IF NOT EXISTS job_notes (
  id TEXT PRIMARY KEY,
  job_id TEXT NOT NULL REFERENCES jobs(id),
  at TEXT NOT NULL,
  actor_id TEXT,
  body TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS tray_moves (
  id TEXT PRIMARY KEY,
  job_id TEXT NOT NULL REFERENCES jobs(id),
  at TEXT NOT NULL,
  actor_id TEXT,
  from_location TEXT,
  to_location TEXT,
  note TEXT NOT NULL DEFAULT ''
);
CREATE TABLE IF NOT EXISTS attachments (
  id TEXT PRIMARY KEY,
  job_id TEXT,
  expense_id TEXT,
  kind TEXT NOT NULL,
  filename TEXT NOT NULL,
  mime TEXT NOT NULL,
  bytes INTEGER NOT NULL,
  storage_name TEXT NOT NULL,
  created_at TEXT NOT NULL,
  actor_id TEXT
);
CREATE TABLE IF NOT EXISTS appointments (
  id TEXT PRIMARY KEY,
  customer_id TEXT REFERENCES customers(id),
  customer_name TEXT NOT NULL,
  customer_phone TEXT NOT NULL DEFAULT '',
  device_type TEXT NOT NULL,
  brand TEXT NOT NULL,
  model TEXT NOT NULL,
  fault TEXT NOT NULL,
  starts_at TEXT NOT NULL,
  duration_minutes INTEGER NOT NULL,
  status TEXT NOT NULL,
  job_id TEXT,
  created_at TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS categories (
  id TEXT PRIMARY KEY,
  name TEXT NOT NULL UNIQUE,
  markup_bps INTEGER
);
CREATE TABLE IF NOT EXISTS parts (
  id TEXT PRIMARY KEY,
  sku TEXT NOT NULL UNIQUE,
  barcode TEXT NOT NULL UNIQUE,
  name TEXT NOT NULL,
  models TEXT NOT NULL DEFAULT '',
  grade TEXT NOT NULL DEFAULT '',
  supplier TEXT NOT NULL DEFAULT '',
  category_id TEXT,
  cost_cents INTEGER NOT NULL,
  manual_sell_cents INTEGER,
  part_markup_bps INTEGER,
  bin TEXT NOT NULL DEFAULT '',
  reorder_point INTEGER NOT NULL DEFAULT 0,
  on_hand INTEGER NOT NULL DEFAULT 0,
  reserved INTEGER NOT NULL DEFAULT 0,
  gst_treatment TEXT NOT NULL DEFAULT 'inclusive',
  active INTEGER NOT NULL DEFAULT 1
);
CREATE TABLE IF NOT EXISTS stock_movements (
  id TEXT PRIMARY KEY,
  part_id TEXT NOT NULL REFERENCES parts(id),
  at TEXT NOT NULL,
  actor_id TEXT,
  kind TEXT NOT NULL,
  qty INTEGER NOT NULL,
  on_hand_after INTEGER NOT NULL,
  reserved_after INTEGER NOT NULL,
  job_id TEXT,
  note TEXT NOT NULL DEFAULT ''
);
CREATE TABLE IF NOT EXISTS reservations (
  id TEXT PRIMARY KEY,
  job_id TEXT NOT NULL,
  part_id TEXT NOT NULL,
  qty INTEGER NOT NULL,
  status TEXT NOT NULL,
  idempotency_key TEXT NOT NULL UNIQUE,
  created_at TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS supplier_orders (
  id TEXT PRIMARY KEY,
  job_id TEXT,
  part_id TEXT NOT NULL,
  supplier TEXT NOT NULL,
  qty INTEGER NOT NULL,
  qty_received INTEGER NOT NULL DEFAULT 0,
  eta TEXT,
  status TEXT NOT NULL,
  created_at TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS presets (
  id TEXT PRIMARY KEY,
  device_model TEXT NOT NULL,
  repair_type TEXT NOT NULL,
  part_grade TEXT NOT NULL DEFAULT '',
  labour_mode TEXT NOT NULL,
  labour_cents INTEGER NOT NULL,
  hourly_cents INTEGER,
  estimated_minutes INTEGER NOT NULL,
  checks_json TEXT NOT NULL DEFAULT '[]'
);
CREATE TABLE IF NOT EXISTS quotes (
  id TEXT PRIMARY KEY,
  job_id TEXT NOT NULL,
  version INTEGER NOT NULL,
  status TEXT NOT NULL,
  total_cents INTEGER,
  gst_cents INTEGER,
  created_at TEXT NOT NULL,
  issued_at TEXT,
  decided_at TEXT,
  UNIQUE (job_id, version)
);
CREATE TABLE IF NOT EXISTS quote_lines (
  id TEXT PRIMARY KEY,
  quote_id TEXT NOT NULL REFERENCES quotes(id),
  kind TEXT NOT NULL,
  repair_task_id TEXT,
  part_id TEXT,
  sku TEXT,
  description TEXT NOT NULL,
  qty INTEGER NOT NULL,
  unit_cents INTEGER NOT NULL,
  cost_cents INTEGER,
  gst_treatment TEXT NOT NULL,
  position INTEGER NOT NULL
);
CREATE TABLE IF NOT EXISTS invoices (
  id TEXT PRIMARY KEY,
  job_id TEXT,
  pos_sale_id TEXT,
  quote_id TEXT,
  total_cents INTEGER NOT NULL,
  gst_cents INTEGER NOT NULL,
  status TEXT NOT NULL,
  created_at TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS invoice_lines (
  id TEXT PRIMARY KEY,
  invoice_id TEXT NOT NULL REFERENCES invoices(id),
  kind TEXT NOT NULL,
  repair_task_id TEXT,
  part_id TEXT,
  sku TEXT,
  description TEXT NOT NULL,
  qty INTEGER NOT NULL,
  unit_cents INTEGER NOT NULL,
  cost_cents INTEGER,
  gst_treatment TEXT NOT NULL,
  position INTEGER NOT NULL
);
CREATE TABLE IF NOT EXISTS payments (
  id TEXT PRIMARY KEY,
  job_id TEXT,
  invoice_id TEXT,
  pos_sale_id TEXT,
  customer_id TEXT,
  kind TEXT NOT NULL,
  amount_cents INTEGER NOT NULL,
  method TEXT NOT NULL,
  status TEXT NOT NULL,
  currency TEXT NOT NULL DEFAULT 'AUD',
  square_checkout_id TEXT,
  square_payment_id TEXT UNIQUE,
  idempotency_key TEXT NOT NULL UNIQUE,
  reconciliation TEXT NOT NULL DEFAULT 'not_required',
  sandbox INTEGER NOT NULL DEFAULT 0,
  rechecked_at TEXT,
  created_at TEXT NOT NULL,
  confirmed_at TEXT
);
CREATE TABLE IF NOT EXISTS refunds (
  id TEXT PRIMARY KEY,
  payment_id TEXT NOT NULL REFERENCES payments(id),
  amount_cents INTEGER NOT NULL,
  status TEXT NOT NULL,
  square_refund_id TEXT UNIQUE,
  idempotency_key TEXT NOT NULL UNIQUE,
  created_at TEXT NOT NULL,
  confirmed_at TEXT
);
CREATE TABLE IF NOT EXISTS payment_applications (
  id TEXT PRIMARY KEY,
  payment_id TEXT NOT NULL,
  invoice_id TEXT NOT NULL,
  amount_cents INTEGER NOT NULL,
  UNIQUE (payment_id, invoice_id)
);
CREATE TABLE IF NOT EXISTS store_credit (
  id TEXT PRIMARY KEY,
  customer_id TEXT NOT NULL,
  amount_cents INTEGER NOT NULL,
  note TEXT NOT NULL DEFAULT '',
  idempotency_key TEXT NOT NULL UNIQUE,
  invoice_id TEXT,
  actor_id TEXT,
  created_at TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS pos_sales (
  id TEXT PRIMARY KEY,
  customer_id TEXT,
  status TEXT NOT NULL,
  total_cents INTEGER NOT NULL DEFAULT 0,
  gst_cents INTEGER NOT NULL DEFAULT 0,
  invoice_id TEXT,
  created_at TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS pos_lines (
  id TEXT PRIMARY KEY,
  sale_id TEXT NOT NULL REFERENCES pos_sales(id),
  kind TEXT NOT NULL,
  repair_task_id TEXT,
  part_id TEXT,
  sku TEXT,
  description TEXT NOT NULL,
  qty INTEGER NOT NULL,
  unit_cents INTEGER NOT NULL,
  cost_cents INTEGER,
  gst_treatment TEXT NOT NULL,
  position INTEGER NOT NULL
);
CREATE TABLE IF NOT EXISTS terms_versions (
  id TEXT PRIMARY KEY,
  version INTEGER,
  status TEXT NOT NULL,
  body TEXT NOT NULL,
  legal_review_confirmed_at TEXT,
  legal_review_by TEXT,
  published_at TEXT,
  created_at TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS signatures (
  id TEXT PRIMARY KEY,
  job_id TEXT NOT NULL,
  document TEXT NOT NULL,
  terms_version_id TEXT,
  quote_id TEXT,
  snapshot_json TEXT NOT NULL,
  brief TEXT NOT NULL,
  signer_name TEXT NOT NULL,
  signed_at TEXT NOT NULL,
  method TEXT NOT NULL,
  staff_user_id TEXT,
  square_action_id TEXT UNIQUE,
  sandbox INTEGER NOT NULL DEFAULT 0,
  image_base64 TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS signing_links (
  id TEXT PRIMARY KEY,
  token_hash TEXT NOT NULL UNIQUE,
  job_id TEXT NOT NULL,
  document TEXT NOT NULL,
  quote_id TEXT,
  expires_at TEXT NOT NULL,
  used_at TEXT,
  created_by TEXT,
  created_at TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS square_devices (
  id TEXT PRIMARY KEY,
  name TEXT NOT NULL,
  sandbox INTEGER NOT NULL DEFAULT 0,
  paired_at TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS terminal_actions (
  id TEXT PRIMARY KEY,
  job_id TEXT NOT NULL,
  document TEXT NOT NULL,
  brief TEXT NOT NULL,
  status TEXT NOT NULL,
  square_action_id TEXT UNIQUE,
  sandbox INTEGER NOT NULL DEFAULT 0,
  created_at TEXT NOT NULL,
  completed_at TEXT
);
CREATE TABLE IF NOT EXISTS sms_messages (
  id TEXT PRIMARY KEY,
  job_id TEXT NOT NULL,
  template TEXT NOT NULL,
  dedupe_key TEXT NOT NULL UNIQUE,
  to_phone TEXT NOT NULL,
  body TEXT NOT NULL,
  status TEXT NOT NULL,
  provider_id TEXT,
  created_at TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS checklist_items (
  id TEXT PRIMARY KEY,
  job_id TEXT NOT NULL,
  phase TEXT NOT NULL,
  label TEXT NOT NULL,
  result TEXT,
  notes TEXT NOT NULL DEFAULT '',
  part_id TEXT,
  actor_id TEXT,
  at TEXT
);
CREATE TABLE IF NOT EXISTS timer_sessions (
  id TEXT PRIMARY KEY,
  job_id TEXT NOT NULL,
  technician_id TEXT NOT NULL,
  started_at TEXT NOT NULL,
  paused_at TEXT,
  ended_at TEXT
);
CREATE TABLE IF NOT EXISTS timer_corrections (
  id TEXT PRIMARY KEY,
  session_id TEXT NOT NULL,
  actor_id TEXT NOT NULL,
  reason TEXT NOT NULL,
  before_json TEXT NOT NULL,
  after_json TEXT NOT NULL,
  at TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS handovers (
  id TEXT PRIMARY KEY,
  job_id TEXT NOT NULL UNIQUE,
  collector_name TEXT NOT NULL,
  staff_user_id TEXT NOT NULL,
  accessories TEXT NOT NULL DEFAULT '',
  discrepancies TEXT NOT NULL DEFAULT '',
  balance_cents INTEGER NOT NULL,
  balance_acknowledged INTEGER NOT NULL,
  at TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS warranty_claims (
  id TEXT PRIMARY KEY,
  job_id TEXT NOT NULL,
  invoice_id TEXT,
  part_id TEXT,
  issue TEXT NOT NULL,
  assessment TEXT NOT NULL DEFAULT '',
  resolution TEXT NOT NULL DEFAULT '',
  created_at TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS expenses (
  id TEXT PRIMARY KEY,
  category TEXT NOT NULL,
  spent_on TEXT NOT NULL,
  amount_cents INTEGER NOT NULL,
  note TEXT NOT NULL DEFAULT '',
  attachment_id TEXT,
  created_at TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS refurbished_units (
  id TEXT PRIMARY KEY,
  model TEXT NOT NULL,
  storage TEXT NOT NULL DEFAULT '',
  condition TEXT NOT NULL DEFAULT '',
  purchase_cents INTEGER NOT NULL,
  list_cents INTEGER,
  sale_cents INTEGER,
  warranty_days INTEGER,
  status TEXT NOT NULL,
  created_at TEXT NOT NULL,
  sold_at TEXT
);
CREATE TABLE IF NOT EXISTS refurb_parts (
  id TEXT PRIMARY KEY,
  unit_id TEXT NOT NULL,
  part_id TEXT,
  description TEXT NOT NULL,
  cost_cents INTEGER NOT NULL
);
CREATE TABLE IF NOT EXISTS refurb_tests (
  id TEXT PRIMARY KEY,
  unit_id TEXT NOT NULL,
  label TEXT NOT NULL,
  result TEXT NOT NULL,
  notes TEXT NOT NULL DEFAULT '',
  at TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS qld_cases (
  id TEXT PRIMARY KEY,
  job_id TEXT NOT NULL UNIQUE,
  ready_on TEXT,
  formal_notice_on TEXT,
  dispute INTEGER NOT NULL DEFAULT 0,
  competing_claim INTEGER NOT NULL DEFAULT 0,
  evidence_incomplete INTEGER NOT NULL DEFAULT 0
);
CREATE TABLE IF NOT EXISTS qld_events (
  id TEXT PRIMARY KEY,
  case_id TEXT NOT NULL,
  kind TEXT NOT NULL,
  on_date TEXT,
  note TEXT NOT NULL DEFAULT '',
  at TEXT NOT NULL,
  actor_id TEXT
);
CREATE TABLE IF NOT EXISTS qld_tasks (
  id TEXT PRIMARY KEY,
  job_id TEXT NOT NULL,
  review_on TEXT NOT NULL,
  created_at TEXT NOT NULL,
  UNIQUE (job_id, review_on)
);
CREATE TABLE IF NOT EXISTS idempotency (
  key TEXT PRIMARY KEY,
  response TEXT NOT NULL,
  created_at TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS backups (
  id TEXT PRIMARY KEY,
  created_at TEXT NOT NULL,
  actor_id TEXT,
  bytes INTEGER NOT NULL,
  sha256 TEXT NOT NULL,
  path TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS walk_ins (
  id TEXT PRIMARY KEY,
  name TEXT NOT NULL,
  phone TEXT NOT NULL DEFAULT '',
  device TEXT NOT NULL DEFAULT '',
  note TEXT NOT NULL DEFAULT '',
  status TEXT NOT NULL,
  job_id TEXT,
  created_at TEXT NOT NULL,
  converted_at TEXT,
  created_by TEXT
);
CREATE TABLE IF NOT EXISTS trade_ins (
  id TEXT PRIMARY KEY,
  customer_name TEXT NOT NULL,
  customer_phone TEXT NOT NULL DEFAULT '',
  model TEXT NOT NULL,
  imei TEXT NOT NULL DEFAULT '',
  grade TEXT NOT NULL,
  payout_cents INTEGER NOT NULL,
  note TEXT NOT NULL DEFAULT '',
  status TEXT NOT NULL,
  created_at TEXT NOT NULL,
  actor_id TEXT
);
CREATE TABLE IF NOT EXISTS staff_notifications (
  id TEXT PRIMARY KEY,
  kind TEXT NOT NULL,
  title TEXT NOT NULL,
  body TEXT NOT NULL,
  href TEXT,
  dedupe_key TEXT UNIQUE,
  created_at TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS status_links (
  id TEXT PRIMARY KEY,
  job_id TEXT NOT NULL,
  token TEXT NOT NULL UNIQUE,
  created_at TEXT NOT NULL,
  expires_at TEXT NOT NULL,
  created_by TEXT
);
CREATE TABLE IF NOT EXISTS model_knowledge (
  id TEXT PRIMARY KEY,
  device_model TEXT NOT NULL,
  body TEXT NOT NULL,
  gotchas TEXT NOT NULL DEFAULT '',
  torque_notes TEXT NOT NULL DEFAULT '',
  updated_at TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS print_queue (
  id TEXT PRIMARY KEY,
  kind TEXT NOT NULL,
  job_id TEXT,
  path TEXT NOT NULL,
  label TEXT NOT NULL,
  status TEXT NOT NULL,
  attempts INTEGER NOT NULL DEFAULT 0,
  last_error TEXT,
  created_at TEXT NOT NULL,
  created_by TEXT
);
CREATE TABLE IF NOT EXISTS shift_logs (
  id TEXT PRIMARY KEY,
  kind TEXT NOT NULL,
  actor_id TEXT NOT NULL,
  checked_json TEXT NOT NULL,
  note TEXT NOT NULL DEFAULT '',
  at TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS board_displays (
  id TEXT PRIMARY KEY,
  code TEXT NOT NULL UNIQUE,
  secret_hash TEXT NOT NULL,
  name TEXT NOT NULL DEFAULT 'Waiting board',
  paired_at TEXT,
  paired_by TEXT,
  last_seen_at TEXT,
  created_at TEXT NOT NULL,
  revoked_at TEXT
);
`;
