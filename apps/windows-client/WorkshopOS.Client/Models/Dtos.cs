using System.Text.Json.Serialization;

namespace WorkshopOS.Client.Models;

public sealed class ApiErrorDto
{
    [JsonPropertyName("error")] public string? Error { get; set; }
}

public sealed class SetupStatusDto
{
    [JsonPropertyName("needed")] public bool Needed { get; set; }
}

public sealed class DiscoveryDto
{
    [JsonPropertyName("product")] public string Product { get; set; } = "";
    [JsonPropertyName("pairingCode")] public string PairingCode { get; set; } = "";
    [JsonPropertyName("shopName")] public string ShopName { get; set; } = "";
    [JsonPropertyName("setupNeeded")] public bool SetupNeeded { get; set; }
    [JsonPropertyName("version")] public string Version { get; set; } = "";
    [JsonPropertyName("codename")] public string Codename { get; set; } = "";
    [JsonPropertyName("suggestedUrls")] public List<string> SuggestedUrls { get; set; } = new();
}

public sealed class UserDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("email")] public string Email { get; set; } = "";
    [JsonPropertyName("role")] public string Role { get; set; } = "";
    [JsonPropertyName("hasPin")] public bool HasPin { get; set; }
    [JsonPropertyName("has_pin")] public bool HasPinSnake { set => HasPin = value || HasPin; }
    [JsonPropertyName("active")] public int? Active { get; set; }
}

public sealed class StaffListDto
{
    [JsonPropertyName("staff")] public List<UserDto> Staff { get; set; } = new();
}

public sealed class UsersListDto
{
    [JsonPropertyName("users")] public List<UserDto> Users { get; set; } = new();
}

public sealed class PinStatusDto
{
    [JsonPropertyName("hasPin")] public bool HasPin { get; set; }
}

public sealed class LoginResponseDto
{
    [JsonPropertyName("token")] public string Token { get; set; } = "";
    [JsonPropertyName("user")] public UserDto User { get; set; } = new();
}

public sealed class MeResponseDto
{
    [JsonPropertyName("user")] public UserDto User { get; set; } = new();
}

public sealed class JobsResponseDto
{
    [JsonPropertyName("jobs")] public List<JobRowDto> Jobs { get; set; } = new();
}

public sealed class JobRowDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("number")] public string Number { get; set; } = "";
    [JsonPropertyName("status")] public string Status { get; set; } = "";
    [JsonPropertyName("model")] public string? Model { get; set; }
    [JsonPropertyName("fault")] public string? Fault { get; set; }
    [JsonPropertyName("tray")] public string? Tray { get; set; }
    [JsonPropertyName("next_action")] public string? NextAction { get; set; }
    [JsonPropertyName("customer_name")] public string? CustomerName { get; set; }
    [JsonPropertyName("customer_phone")] public string? CustomerPhone { get; set; }
    [JsonPropertyName("balanceCents")] public long? BalanceCents { get; set; }
}

public sealed class CustomersResponseDto
{
    [JsonPropertyName("customers")] public List<CustomerDto> Customers { get; set; } = new();
}

public sealed class CustomerDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("phone")] public string Phone { get; set; } = "";
    [JsonPropertyName("email")] public string? Email { get; set; }
}

public sealed class PartsResponseDto
{
    [JsonPropertyName("parts")] public List<PartDto> Parts { get; set; } = new();
}

public sealed class PartDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("sku")] public string Sku { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("on_hand")] public int OnHand { get; set; }
    [JsonPropertyName("reserved")] public int Reserved { get; set; }
    [JsonPropertyName("available")] public int Available { get; set; }
    [JsonPropertyName("bin")] public string? Bin { get; set; }
    [JsonPropertyName("sell_cents")] public long? SellCents { get; set; }
}

public sealed class CreateJobResponseDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("number")] public string Number { get; set; } = "";
}

public sealed class JobBundleDto
{
    [JsonPropertyName("job")] public JobDetailDto Job { get; set; } = new();
    [JsonPropertyName("customer")] public CustomerDto Customer { get; set; } = new();
    [JsonPropertyName("money")] public JobMoneyDto Money { get; set; } = new();
    [JsonPropertyName("quote")] public QuoteDto? Quote { get; set; }
    [JsonPropertyName("invoice")] public InvoiceDto? Invoice { get; set; }
    [JsonPropertyName("notes")] public List<NoteDto> Notes { get; set; } = new();
    [JsonPropertyName("checks")] public List<CheckDto> Checks { get; set; } = new();
    [JsonPropertyName("payments")] public List<PaymentDto> Payments { get; set; } = new();
    [JsonPropertyName("reservations")] public List<ReservationDto> Reservations { get; set; } = new();
    [JsonPropertyName("signatures")] public List<SignatureDto> Signatures { get; set; } = new();
    [JsonPropertyName("attachments")] public List<AttachmentDto> Attachments { get; set; } = new();
    [JsonPropertyName("margin")] public MarginDto? Margin { get; set; }
}

public sealed class JobDetailDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("number")] public string Number { get; set; } = "";
    [JsonPropertyName("status")] public string Status { get; set; } = "";
    [JsonPropertyName("model")] public string? Model { get; set; }
    [JsonPropertyName("make")] public string? Make { get; set; }
    [JsonPropertyName("fault")] public string? Fault { get; set; }
    [JsonPropertyName("damage")] public string? Damage { get; set; }
    [JsonPropertyName("accessories")] public string? Accessories { get; set; }
    [JsonPropertyName("tray")] public string? Tray { get; set; }
    [JsonPropertyName("intake_mode")] public string? IntakeMode { get; set; }
    [JsonPropertyName("next_action")] public string? NextAction { get; set; }
    [JsonPropertyName("promised_on")] public string? PromisedOn { get; set; }
    [JsonPropertyName("parts_eta")] public string? PartsEta { get; set; }
    [JsonPropertyName("parts_eta_note")] public string? PartsEtaNote { get; set; }
}

public sealed class JobMoneyDto
{
    [JsonPropertyName("partsCents")] public long PartsCents { get; set; }
    [JsonPropertyName("labourCents")] public long LabourCents { get; set; }
    [JsonPropertyName("totalCents")] public long TotalCents { get; set; }
    [JsonPropertyName("gstCents")] public long GstCents { get; set; }
    [JsonPropertyName("diagnosticAppliedCents")] public long DiagnosticAppliedCents { get; set; }
    [JsonPropertyName("repairDueCents")] public long RepairDueCents { get; set; }
    [JsonPropertyName("diagnosticDueCents")] public long DiagnosticDueCents { get; set; }
    [JsonPropertyName("squareRepairCents")] public long SquareRepairCents { get; set; }
    [JsonPropertyName("squareDiagnosticCents")] public long SquareDiagnosticCents { get; set; }
}

public sealed class QuoteDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("status")] public string Status { get; set; } = "";
    [JsonPropertyName("lines")] public List<QuoteLineDto> Lines { get; set; } = new();
}

public sealed class QuoteLineDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("description")] public string Description { get; set; } = "";
    [JsonPropertyName("qty")] public int Qty { get; set; }
    [JsonPropertyName("unitCents")] public long UnitCents { get; set; }
    [JsonPropertyName("kind")] public string Kind { get; set; } = "";
}

public sealed class InvoiceDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("status")] public string Status { get; set; } = "";
}

public sealed class NoteDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("body")] public string Body { get; set; } = "";
    [JsonPropertyName("at")] public string At { get; set; } = "";
}

public sealed class CheckDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("label")] public string Label { get; set; } = "";
    [JsonPropertyName("phase")] public string Phase { get; set; } = "";
    [JsonPropertyName("result")] public string? Result { get; set; }
}

public sealed class PaymentDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("kind")] public string Kind { get; set; } = "";
    [JsonPropertyName("amount_cents")] public long AmountCents { get; set; }
    [JsonPropertyName("status")] public string Status { get; set; } = "";
    [JsonPropertyName("method")] public string Method { get; set; } = "";
    [JsonPropertyName("sandbox")] public int Sandbox { get; set; }
}

public sealed class ReservationDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("part_id")] public string PartId { get; set; } = "";
    [JsonPropertyName("qty")] public int Qty { get; set; }
    [JsonPropertyName("status")] public string Status { get; set; } = "";
    [JsonPropertyName("name")] public string? Name { get; set; }
}

public sealed class SignatureDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("document")] public string Document { get; set; } = "";
    [JsonPropertyName("signer_name")] public string SignerName { get; set; } = "";
    [JsonPropertyName("method")] public string Method { get; set; } = "";
    [JsonPropertyName("sandbox")] public int Sandbox { get; set; }
}

public sealed class PosScanResponseDto
{
    [JsonPropertyName("saleId")] public string SaleId { get; set; } = "";
    [JsonPropertyName("totalCents")] public long TotalCents { get; set; }
    [JsonPropertyName("labourCents")] public long LabourCents { get; set; }
}

public sealed class PosSaleDto
{
    [JsonPropertyName("sale")] public PosSaleHeaderDto Sale { get; set; } = new();
    [JsonPropertyName("lines")] public List<PosLineDto> Lines { get; set; } = new();
    [JsonPropertyName("totalCents")] public long TotalCents { get; set; }
}

public sealed class PosSaleHeaderDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
}

public sealed class PosLineDto
{
    [JsonPropertyName("description")] public string Description { get; set; } = "";
    [JsonPropertyName("qty")] public int Qty { get; set; }
    [JsonPropertyName("unit_cents")] public long UnitCents { get; set; }
    [JsonPropertyName("kind")] public string Kind { get; set; } = "";
}

public sealed class TerminalCheckoutDto
{
    [JsonPropertyName("checkoutId")] public string CheckoutId { get; set; } = "";
    [JsonPropertyName("paymentId")] public string PaymentId { get; set; } = "";
    [JsonPropertyName("amountCents")] public long AmountCents { get; set; }
    [JsonPropertyName("status")] public string Status { get; set; } = "";
    [JsonPropertyName("mode")] public string Mode { get; set; } = "";
}

public sealed class SettingsPayloadDto
{
    [JsonPropertyName("shop")] public ShopDto Shop { get; set; } = new();
    [JsonPropertyName("square")] public SquareDto Square { get; set; } = new();
    [JsonPropertyName("terms")] public TermsDto Terms { get; set; } = new();
    [JsonPropertyName("user")] public UserDto User { get; set; } = new();
}

public sealed class ShopDto
{
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("address")] public string Address { get; set; } = "";
    [JsonPropertyName("phone")] public string Phone { get; set; } = "";
    [JsonPropertyName("email")] public string Email { get; set; } = "";
    [JsonPropertyName("abn")] public string Abn { get; set; } = "";
}

public sealed class SquareDto
{
    [JsonPropertyName("mode")] public string Mode { get; set; } = "sandbox";
    [JsonPropertyName("liveTerminalEnabled")] public bool LiveTerminalEnabled { get; set; }
}

public sealed class TermsDto
{
    [JsonPropertyName("draft")] public TermsDraftDto? Draft { get; set; }
    [JsonPropertyName("published")] public List<TermsPublishedDto> Published { get; set; } = new();
}

public sealed class TermsDraftDto
{
    [JsonPropertyName("body")] public string Body { get; set; } = "";
}

public sealed class TermsPublishedDto
{
    [JsonPropertyName("version")] public int Version { get; set; }
    [JsonPropertyName("published_at")] public string PublishedAt { get; set; } = "";
}

public sealed class SigningLinkDto
{
    [JsonPropertyName("url")] public string Url { get; set; } = "";
    [JsonPropertyName("localOnly")] public bool LocalOnly { get; set; }
}

public sealed class NotificationDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("kind")] public string Kind { get; set; } = "";
    [JsonPropertyName("title")] public string Title { get; set; } = "";
    [JsonPropertyName("body")] public string Body { get; set; } = "";
    [JsonPropertyName("href")] public string? Href { get; set; }
    [JsonPropertyName("createdAt")] public string CreatedAt { get; set; } = "";
}

public sealed class NotificationsResponseDto
{
    [JsonPropertyName("notifications")] public List<NotificationDto> Notifications { get; set; } = new();
}

public sealed class InboxSnapshotDto
{
    [JsonPropertyName("readyCount")] public int ReadyCount { get; set; }
    [JsonPropertyName("lowStockCount")] public int LowStockCount { get; set; }
    [JsonPropertyName("walkInCount")] public int WalkInCount { get; set; }
    [JsonPropertyName("ready")] public List<InboxReadyDto> Ready { get; set; } = new();
    [JsonPropertyName("lowStock")] public List<InboxStockDto> LowStock { get; set; } = new();
    [JsonPropertyName("walkIns")] public List<WalkInDto> WalkIns { get; set; } = new();
}

public sealed class InboxReadyDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("number")] public string Number { get; set; } = "";
    [JsonPropertyName("device")] public string Device { get; set; } = "";
    [JsonPropertyName("customerName")] public string CustomerName { get; set; } = "";
}

public sealed class InboxStockDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("sku")] public string Sku { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("available")] public int Available { get; set; }
    [JsonPropertyName("reorderPoint")] public int ReorderPoint { get; set; }
}

public sealed class WalkInDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("phone")] public string? Phone { get; set; }
    [JsonPropertyName("device")] public string? Device { get; set; }
    [JsonPropertyName("note")] public string? Note { get; set; }
    [JsonPropertyName("created_at")] public string? CreatedAt { get; set; }
    [JsonPropertyName("createdAt")] public string? CreatedAtCamel { get; set; }
}

public sealed class WalkInsResponseDto
{
    [JsonPropertyName("walkIns")] public List<WalkInDto> WalkIns { get; set; } = new();
}

public sealed class TradeInDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("customer_name")] public string CustomerName { get; set; } = "";
    [JsonPropertyName("model")] public string Model { get; set; } = "";
    [JsonPropertyName("grade")] public string Grade { get; set; } = "";
    [JsonPropertyName("payout_cents")] public long PayoutCents { get; set; }
}

public sealed class TradeInsResponseDto
{
    [JsonPropertyName("tradeIns")] public List<TradeInDto> TradeIns { get; set; } = new();
}

public sealed class PresetDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("device_model")] public string DeviceModel { get; set; } = "";
    [JsonPropertyName("repair_type")] public string RepairType { get; set; } = "";
    [JsonPropertyName("labour_cents")] public long LabourCents { get; set; }
    [JsonPropertyName("estimated_minutes")] public int EstimatedMinutes { get; set; }
}

public sealed class PresetsResponseDto
{
    [JsonPropertyName("presets")] public List<PresetDto> Presets { get; set; } = new();
}

public sealed class CashUpDto
{
    [JsonPropertyName("day")] public string Day { get; set; } = "";
    [JsonPropertyName("totalCents")] public long TotalCents { get; set; }
    [JsonPropertyName("jobsClosed")] public int JobsClosed { get; set; }
    [JsonPropertyName("storeCreditCents")] public long StoreCreditCents { get; set; }
    [JsonPropertyName("byMethod")] public Dictionary<string, long> ByMethod { get; set; } = new();
}

public sealed class DeadStockResponseDto
{
    [JsonPropertyName("parts")] public List<DeadStockPartDto> Parts { get; set; } = new();
}

public sealed class DeadStockPartDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("sku")] public string Sku { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("onHand")] public int OnHand { get; set; }
    [JsonPropertyName("lastFitted")] public string? LastFitted { get; set; }
}

public sealed class TechThroughputDto
{
    [JsonPropertyName("days")] public int Days { get; set; }
    [JsonPropertyName("completed")] public List<TechCountDto> Completed { get; set; } = new();
    [JsonPropertyName("timers")] public List<TechTimerDto> Timers { get; set; } = new();
}

public sealed class TechCountDto
{
    [JsonPropertyName("name")] public string? Name { get; set; }
    [JsonPropertyName("jobs")] public int Jobs { get; set; }
}

public sealed class TechTimerDto
{
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("seconds")] public int Seconds { get; set; }
}

public sealed class TrayMapResponseDto
{
    [JsonPropertyName("trays")] public List<TrayCellDto> Trays { get; set; } = new();
}

public sealed class TrayCellDto
{
    [JsonPropertyName("tray")] public string Tray { get; set; } = "";
    [JsonPropertyName("number")] public string Number { get; set; } = "";
    [JsonPropertyName("status")] public string Status { get; set; } = "";
    [JsonPropertyName("device")] public string Device { get; set; } = "";
    [JsonPropertyName("partsEta")] public string? PartsEta { get; set; }
}

public sealed class UncollectedCalendarDto
{
    [JsonPropertyName("reviews")] public List<UncollectedReviewDto> Reviews { get; set; } = new();
}

public sealed class UncollectedReviewDto
{
    [JsonPropertyName("jobId")] public string JobId { get; set; } = "";
    [JsonPropertyName("number")] public string Number { get; set; } = "";
    [JsonPropertyName("reviewOn")] public string ReviewOn { get; set; } = "";
    [JsonPropertyName("customerName")] public string CustomerName { get; set; } = "";
    [JsonPropertyName("customerPhone")] public string CustomerPhone { get; set; } = "";
    [JsonPropertyName("device")] public string Device { get; set; } = "";
    [JsonPropertyName("tray")] public string? Tray { get; set; }
}

public sealed class BoardResponseDto
{
    [JsonPropertyName("shopName")] public string ShopName { get; set; } = "";
    [JsonPropertyName("jobs")] public List<BoardJobDto> Jobs { get; set; } = new();
}

public sealed class BoardJobDto
{
    [JsonPropertyName("number")] public string Number { get; set; } = "";
    [JsonPropertyName("status")] public string Status { get; set; } = "";
    [JsonPropertyName("device")] public string Device { get; set; } = "";
    [JsonPropertyName("tray")] public string? Tray { get; set; }
    [JsonPropertyName("partsEta")] public string? PartsEta { get; set; }
}

public sealed class SmsResultDto
{
    [JsonPropertyName("status")] public string Status { get; set; } = "";
    [JsonPropertyName("body")] public string? Body { get; set; }
    [JsonPropertyName("duplicate")] public bool Duplicate { get; set; }
}

public sealed class WhosNextDto
{
    [JsonPropertyName("walkIn")] public WalkInDto? WalkIn { get; set; }
    [JsonPropertyName("ready")] public InboxReadyDto? Ready { get; set; }
}

public sealed class PromiseLoadDto
{
    [JsonPropertyName("date")] public string Date { get; set; } = "";
    [JsonPropertyName("jobCount")] public int JobCount { get; set; }
    [JsonPropertyName("estimateMinutes")] public int EstimateMinutes { get; set; }
    [JsonPropertyName("overloaded")] public bool Overloaded { get; set; }
    [JsonPropertyName("warning")] public string? Warning { get; set; }
}

public sealed class IntakeLookupDto
{
    [JsonPropertyName("imei")] public string? Imei { get; set; }
    [JsonPropertyName("brand")] public string? Brand { get; set; }
    [JsonPropertyName("model")] public string? Model { get; set; }
    [JsonPropertyName("faultChips")] public List<string> FaultChips { get; set; } = new();
    [JsonPropertyName("customer")] public CustomerDto? Customer { get; set; }
}

public sealed class StatusLinkDto
{
    [JsonPropertyName("url")] public string Url { get; set; } = "";
    [JsonPropertyName("expiresAt")] public string ExpiresAt { get; set; } = "";
}

public sealed class KnowledgeDto
{
    [JsonPropertyName("knowledge")] public KnowledgeBodyDto? Knowledge { get; set; }
    [JsonPropertyName("faultChips")] public List<string> FaultChips { get; set; } = new();
}

public sealed class KnowledgeBodyDto
{
    [JsonPropertyName("body")] public string Body { get; set; } = "";
    [JsonPropertyName("gotchas")] public string Gotchas { get; set; } = "";
    [JsonPropertyName("torqueNotes")] public string TorqueNotes { get; set; } = "";
}

public sealed class PartConflictsDto
{
    [JsonPropertyName("warnings")] public List<string> Warnings { get; set; } = new();
    [JsonPropertyName("suggestedKits")] public List<PartDto> SuggestedKits { get; set; } = new();
}

public sealed class MarginDto
{
    [JsonPropertyName("partCostCents")] public long PartCostCents { get; set; }
    [JsonPropertyName("partSellCents")] public long PartSellCents { get; set; }
    [JsonPropertyName("labourCents")] public long LabourCents { get; set; }
    [JsonPropertyName("contributionCents")] public long ContributionCents { get; set; }
    [JsonPropertyName("explanation")] public List<string> Explanation { get; set; } = new();
}

public sealed class HealthDetailDto
{
    [JsonPropertyName("smsStatus")] public string SmsStatus { get; set; } = "";
    [JsonPropertyName("squareMode")] public string SquareMode { get; set; } = "";
    [JsonPropertyName("lastBackupAt")] public string? LastBackupAt { get; set; }
    [JsonPropertyName("lastBackupAgeHours")] public int? LastBackupAgeHours { get; set; }
    [JsonPropertyName("backupStale")] public bool BackupStale { get; set; }
    [JsonPropertyName("diskFreeBytes")] public long? DiskFreeBytes { get; set; }
    [JsonPropertyName("printQueueDepth")] public int PrintQueueDepth { get; set; }
}

public sealed class CashDriftDto
{
    [JsonPropertyName("alert")] public string? Alert { get; set; }
    [JsonPropertyName("cashCents")] public long CashCents { get; set; }
    [JsonPropertyName("squareCents")] public long SquareCents { get; set; }
}

public sealed class SmsTemplatesDto
{
    [JsonPropertyName("quote")] public string Quote { get; set; } = "";
    [JsonPropertyName("parts_delay")] public string PartsDelay { get; set; } = "";
    [JsonPropertyName("ready")] public string Ready { get; set; } = "";
}

public sealed class HandoverScriptDto
{
    [JsonPropertyName("steps")] public List<string> Steps { get; set; } = new();
}

public sealed class ShiftDto
{
    [JsonPropertyName("kind")] public string Kind { get; set; } = "";
    [JsonPropertyName("steps")] public List<string> Steps { get; set; } = new();
    [JsonPropertyName("lastOpenAt")] public string? LastOpenAt { get; set; }
    [JsonPropertyName("lastCloseAt")] public string? LastCloseAt { get; set; }
}

public sealed class PrintQueueResponseDto
{
    [JsonPropertyName("items")] public List<PrintQueueItemDto> Items { get; set; } = new();
}

public sealed class PrintQueueItemDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("kind")] public string Kind { get; set; } = "";
    [JsonPropertyName("path")] public string Path { get; set; } = "";
    [JsonPropertyName("label")] public string Label { get; set; } = "";
    [JsonPropertyName("status")] public string Status { get; set; } = "";
    [JsonPropertyName("job_id")] public string? JobId { get; set; }
}

public sealed class AttachmentDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("kind")] public string Kind { get; set; } = "";
    [JsonPropertyName("filename")] public string Filename { get; set; } = "";
}
