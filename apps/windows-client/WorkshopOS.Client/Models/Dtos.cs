using System.Collections.ObjectModel;
using System.Text.Json.Serialization;
using CommunityToolkit.Mvvm.ComponentModel;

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
    [JsonPropertyName("username")] public string? Username { get; set; }
    [JsonPropertyName("hasPin")] public bool HasPin { get; set; }
    [JsonPropertyName("has_pin")] public bool HasPinSnake { set => HasPin = value || HasPin; }
    [JsonPropertyName("mustChangePassword")] public bool MustChangePassword { get; set; }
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
    [JsonPropertyName("requiresSetup")] public bool RequiresSetup { get; set; }
    [JsonPropertyName("mfaRequired")] public bool MfaRequired { get; set; }
    [JsonPropertyName("challengeToken")] public string? ChallengeToken { get; set; }
}

public sealed class MeResponseDto
{
    [JsonPropertyName("user")] public UserDto User { get; set; } = new();
}

public sealed class CompleteSetupResponseDto
{
    [JsonPropertyName("ok")] public bool Ok { get; set; }
    [JsonPropertyName("mustChangePassword")] public bool MustChangePassword { get; set; }
    [JsonPropertyName("hasPin")] public bool HasPin { get; set; }
}

public sealed class EmployeesV3ListDto
{
    [JsonPropertyName("employees")] public List<EmployeeV3Dto> Employees { get; set; } = new();
}

public sealed class EmployeeV3Dto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("firstName")] public string FirstName { get; set; } = "";
    [JsonPropertyName("lastName")] public string LastName { get; set; } = "";
    [JsonPropertyName("displayName")] public string DisplayName { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("username")] public string? Username { get; set; }
    [JsonPropertyName("email")] public string Email { get; set; } = "";
    [JsonPropertyName("phone")] public string Phone { get; set; } = "";
    [JsonPropertyName("role")] public string Role { get; set; } = "";
    [JsonPropertyName("active")] public bool Active { get; set; }
    [JsonPropertyName("accountStatus")] public string AccountStatus { get; set; } = "active";
    [JsonPropertyName("mustChangePassword")] public bool MustChangePassword { get; set; }
    [JsonPropertyName("pinEnabled")] public bool PinEnabled { get; set; }
    [JsonPropertyName("hasPin")] public bool HasPin { get; set; }
    [JsonPropertyName("employeeNumber")] public string? EmployeeNumber { get; set; }
    [JsonPropertyName("lastLoginAt")] public string? LastLoginAt { get; set; }
    [JsonPropertyName("createdAt")] public string CreatedAt { get; set; } = "";
}

public sealed class EmployeeCredentialDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("username")] public string? Username { get; set; }
    [JsonPropertyName("temporaryPassword")] public string TemporaryPassword { get; set; } = "";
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
    [JsonPropertyName("statusLabel")] public string? StatusLabel { get; set; }
    [JsonPropertyName("brand")] public string? Brand { get; set; }
    [JsonPropertyName("model")] public string? Model { get; set; }
    [JsonPropertyName("fault")] public string? Fault { get; set; }
    [JsonPropertyName("tray")] public string? Tray { get; set; }
    [JsonPropertyName("priority")] public string? Priority { get; set; }
    [JsonPropertyName("priorityLabel")] public string? PriorityLabel { get; set; }
    [JsonPropertyName("promised_on")] public string? PromisedOn { get; set; }
    [JsonPropertyName("next_action")] public string? NextAction { get; set; }
    [JsonPropertyName("customer_name")] public string? CustomerName { get; set; }
    [JsonPropertyName("customer_phone")] public string? CustomerPhone { get; set; }
    [JsonPropertyName("balanceCents")] public long? BalanceCents { get; set; }
    [JsonPropertyName("overdue")] public bool Overdue { get; set; }

    public string TitleLine =>
        $"{(string.IsNullOrWhiteSpace(Brand) ? "" : Brand + " ")}{Model}".Trim() + $" · {Number}";

    public string StatusDisplay =>
        !string.IsNullOrWhiteSpace(StatusLabel) ? StatusLabel! : Services.TicketLabels.Status(Status);

    public string PriorityDisplay =>
        !string.IsNullOrWhiteSpace(PriorityLabel) ? PriorityLabel! : Services.TicketLabels.Priority(Priority);

    public string MetaLine
    {
        get
        {
            var bits = new List<string>();
            if (!string.IsNullOrWhiteSpace(CustomerName)) bits.Add(CustomerName!);
            bits.Add(StatusDisplay);
            if (Priority is "urgent" or "same_day") bits.Add(PriorityDisplay);
            if (Overdue) bits.Add("Overdue");
            if (!string.IsNullOrWhiteSpace(Tray)) bits.Add($"Tray {Tray}");
            if (!string.IsNullOrWhiteSpace(PromisedOn)) bits.Add($"Due {PromisedOn}");
            if (BalanceCents is > 0) bits.Add($"Due {Services.Money.Aud(BalanceCents.Value)}");
            if (!string.IsNullOrWhiteSpace(NextAction)) bits.Add(NextAction!);
            return string.Join(" · ", bits);
        }
    }
}

/// <summary>One allowed changeStatus target shown as a Move action on the Repairs kanban.</summary>
public sealed class BoardMoveDto
{
    public string Status { get; init; } = "";
    public string Label { get; init; } = "";
    public string JobId { get; init; } = "";
}

/// <summary>Job or appointment card on the Repairs kanban.</summary>
public sealed class BoardCardDto
{
    public string Kind { get; init; } = "job"; // job | appointment
    public string Id { get; init; } = "";
    public string Title { get; init; } = "";
    public string Subtitle { get; init; } = "";
    public string Meta { get; init; } = "";
    public string? Status { get; init; }
    public bool IsUrgent { get; init; }
    public bool IsOverdue { get; init; }
    public bool IsAppointment => Kind == "appointment";
    public bool IsJob => Kind == "job";
    public string? GateHint { get; init; }
    public List<BoardMoveDto> Moves { get; init; } = new();
    public Visibility MovesVisibility => Moves.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility GateHintVisibility => string.IsNullOrWhiteSpace(GateHint) ? Visibility.Collapsed : Visibility.Visible;
    public Visibility CheckInVisibility => IsAppointment ? Visibility.Visible : Visibility.Collapsed;
    public Visibility OpenTicketVisibility => IsJob ? Visibility.Visible : Visibility.Collapsed;
}

/// <summary>Kanban column for the Repairs board.</summary>
public sealed class BoardColumnDto
{
    public string Key { get; init; } = "";
    public string Title { get; init; } = "";
    public string? Status { get; init; }
    public ObservableCollection<BoardCardDto> Cards { get; } = new();
    public string CountLabel => Cards.Count.ToString();
    public string? GateHint { get; init; }
    public Visibility GateHintVisibility => string.IsNullOrWhiteSpace(GateHint) ? Visibility.Collapsed : Visibility.Visible;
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
    [JsonPropertyName("events")] public List<JobEventDto> Events { get; set; } = new();
    [JsonPropertyName("checks")] public List<CheckDto> Checks { get; set; } = new();
    [JsonPropertyName("payments")] public List<PaymentDto> Payments { get; set; } = new();
    [JsonPropertyName("reservations")] public List<ReservationDto> Reservations { get; set; } = new();
    [JsonPropertyName("signatures")] public List<SignatureDto> Signatures { get; set; } = new();
    [JsonPropertyName("attachments")] public List<AttachmentDto> Attachments { get; set; } = new();
    [JsonPropertyName("supplierOrders")] public List<JobSupplierOrderDto> SupplierOrders { get; set; } = new();
    [JsonPropertyName("timers")] public List<JobTimerDto> Timers { get; set; } = new();
    [JsonPropertyName("familyVisit")] public FamilyVisitDto? FamilyVisit { get; set; }
    [JsonPropertyName("margin")] public MarginDto? Margin { get; set; }
    [JsonPropertyName("workflow")] public JobWorkflowDto? Workflow { get; set; }
    [JsonPropertyName("needsFreshApproval")] public bool NeedsFreshApproval { get; set; }
    [JsonPropertyName("pendingTotalCents")] public long? PendingTotalCents { get; set; }
    [JsonPropertyName("policyText")] public string? PolicyText { get; set; }
}

public sealed class JobTimerDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("technician_name")] public string? TechnicianName { get; set; }
    [JsonPropertyName("started_at")] public string StartedAt { get; set; } = "";
    [JsonPropertyName("paused_at")] public string? PausedAt { get; set; }
    [JsonPropertyName("ended_at")] public string? EndedAt { get; set; }

    public bool IsRunning => string.IsNullOrWhiteSpace(EndedAt) && string.IsNullOrWhiteSpace(PausedAt);
    public bool IsPaused => string.IsNullOrWhiteSpace(EndedAt) && !string.IsNullOrWhiteSpace(PausedAt);
    public string DisplayLine =>
        $"{TechnicianName ?? "Tech"} · {(IsRunning ? "running" : IsPaused ? "paused" : "stopped")} · {StartedAt}";
}

public sealed class JobSupplierOrderDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("part_name")] public string? PartName { get; set; }
    [JsonPropertyName("sku")] public string? Sku { get; set; }
    [JsonPropertyName("supplier")] public string? Supplier { get; set; }
    [JsonPropertyName("qty")] public int Qty { get; set; }
    [JsonPropertyName("qty_received")] public int QtyReceived { get; set; }
    [JsonPropertyName("eta")] public string? Eta { get; set; }
    [JsonPropertyName("status")] public string Status { get; set; } = "";

    public string DisplayLine =>
        $"{PartName ?? "Part"} · {Sku} · {Status} · recv {QtyReceived}/{Qty}" +
        (string.IsNullOrWhiteSpace(Eta) ? "" : $" · ETA {Eta}");
}

public sealed class FamilyVisitDto
{
    [JsonPropertyName("id")] public string? Id { get; set; }
    [JsonPropertyName("label")] public string Label { get; set; } = "";
    [JsonPropertyName("customerId")] public string? CustomerId { get; set; }
    [JsonPropertyName("jobs")] public List<FamilyVisitJobDto> Jobs { get; set; } = new();
}

public sealed class FamilyVisitJobDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("number")] public string Number { get; set; } = "";
    [JsonPropertyName("status")] public string Status { get; set; } = "";
    [JsonPropertyName("brand")] public string Brand { get; set; } = "";
    [JsonPropertyName("model")] public string Model { get; set; } = "";
    [JsonPropertyName("deviceType")] public string DeviceType { get; set; } = "";

    public string DisplayLine => $"{Number} · {Brand} {Model} · {Status}";
}

public sealed class ClientUpdateDto
{
    [JsonPropertyName("serverVersion")] public string ServerVersion { get; set; } = "";
    [JsonPropertyName("serverLabel")] public string ServerLabel { get; set; } = "";
    [JsonPropertyName("clientVersion")] public string ClientVersion { get; set; } = "";
    [JsonPropertyName("minClientVersion")] public string MinClientVersion { get; set; } = "";
    [JsonPropertyName("updateAvailable")] public bool UpdateAvailable { get; set; }
    [JsonPropertyName("required")] public bool Required { get; set; }
    [JsonPropertyName("notes")] public string Notes { get; set; } = "";
    [JsonPropertyName("downloadUrl")] public string DownloadUrl { get; set; } = "";
}

public sealed class ShopFloorSettingsDto
{
    [JsonPropertyName("requireHandoverPhotoBeforeReady")] public bool RequireHandoverPhotoBeforeReady { get; set; }
    [JsonPropertyName("requireIntakePhotoBeforeReady")] public bool RequireIntakePhotoBeforeReady { get; set; }
    [JsonPropertyName("autoFollowUpEnabled")] public bool AutoFollowUpEnabled { get; set; } = true;
    [JsonPropertyName("autoFollowUpAfterDays")] public int AutoFollowUpAfterDays { get; set; } = 2;
    [JsonPropertyName("autoFollowUpRepeatDays")] public int AutoFollowUpRepeatDays { get; set; } = 3;
    [JsonPropertyName("clientMinVersion")] public string ClientMinVersion { get; set; } = "";
    [JsonPropertyName("clientUpdateNotes")] public string ClientUpdateNotes { get; set; } = "";
    [JsonPropertyName("clientUpdateUrl")] public string ClientUpdateUrl { get; set; } = "";
}

public sealed class RefurbAgeingDto
{
    [JsonPropertyName("summaryLine")] public string SummaryLine { get; set; } = "";
    [JsonPropertyName("floorReadyToday")] public List<RefurbUnitDto> FloorReadyToday { get; set; } = new();
}

public sealed class SupplierBoardDto
{
    [JsonPropertyName("orders")] public List<SupplierBoardOrderDto> Orders { get; set; } = new();
}

public sealed class SupplierBoardOrderDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("jobId")] public string? JobId { get; set; }
    [JsonPropertyName("jobNumber")] public string JobNumber { get; set; } = "";
    [JsonPropertyName("partName")] public string PartName { get; set; } = "";
    [JsonPropertyName("sku")] public string Sku { get; set; } = "";
    [JsonPropertyName("supplier")] public string Supplier { get; set; } = "";
    [JsonPropertyName("qty")] public int Qty { get; set; }
    [JsonPropertyName("qtyReceived")] public int QtyReceived { get; set; }
    [JsonPropertyName("remaining")] public int Remaining { get; set; }
    [JsonPropertyName("eta")] public string Eta { get; set; } = "";
    [JsonPropertyName("status")] public string Status { get; set; } = "";
    [JsonPropertyName("device")] public string Device { get; set; } = "";
    [JsonPropertyName("poPdfPath")] public string PoPdfPath { get; set; } = "";

    public string DisplayLine =>
        $"{PartName} · {Supplier} · {Status} · left {Remaining}/{Qty}" +
        (string.IsNullOrWhiteSpace(JobNumber) ? "" : $" · {JobNumber}") +
        (string.IsNullOrWhiteSpace(Eta) ? "" : $" · ETA {Eta}");
}

public sealed class JobEventDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("at")] public string At { get; set; } = "";
    [JsonPropertyName("from_status")] public string? FromStatus { get; set; }
    [JsonPropertyName("to_status")] public string ToStatus { get; set; } = "";
    [JsonPropertyName("note")] public string? Note { get; set; }
    [JsonPropertyName("actor_name")] public string? ActorName { get; set; }

    public string DisplayLine
    {
        get
        {
            var when = At.Length >= 16 ? At[..16].Replace('T', ' ') : At;
            var who = string.IsNullOrWhiteSpace(ActorName) ? "" : $" · {ActorName}";
            var note = string.IsNullOrWhiteSpace(Note) ? "" : $" — {Note}";
            return $"{when}{who}: {Services.TicketLabels.Status(ToStatus)}{note}";
        }
    }
}

public sealed class JobWorkflowDto
{
    [JsonPropertyName("status")] public string Status { get; set; } = "";
    [JsonPropertyName("statusLabel")] public string StatusLabel { get; set; } = "";
    [JsonPropertyName("stage")] public string Stage { get; set; } = "";
    [JsonPropertyName("stageLabel")] public string StageLabel { get; set; } = "";
    [JsonPropertyName("nextAction")] public string NextAction { get; set; } = "";
    [JsonPropertyName("priority")] public string Priority { get; set; } = "normal";
    [JsonPropertyName("priorityLabel")] public string PriorityLabel { get; set; } = "Normal";
    [JsonPropertyName("allowedStatuses")] public List<WorkflowStatusDto> AllowedStatuses { get; set; } = new();
    [JsonPropertyName("nextActions")] public List<WorkflowActionDto> NextActions { get; set; } = new();
}

public sealed class WorkflowStatusDto
{
    [JsonPropertyName("status")] public string Status { get; set; } = "";
    [JsonPropertyName("label")] public string Label { get; set; } = "";
}

public sealed class WorkflowActionDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("label")] public string Label { get; set; } = "";
    [JsonPropertyName("kind")] public string Kind { get; set; } = "status";
}

public sealed class JobDetailDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("number")] public string Number { get; set; } = "";
    [JsonPropertyName("status")] public string Status { get; set; } = "";
    [JsonPropertyName("model")] public string? Model { get; set; }
    [JsonPropertyName("make")] public string? Make { get; set; }
    [JsonPropertyName("brand")] public string? Brand { get; set; }
    [JsonPropertyName("device_type")] public string? DeviceType { get; set; }
    [JsonPropertyName("imei")] public string? Imei { get; set; }
    [JsonPropertyName("serial_number")] public string? SerialNumber { get; set; }
    [JsonPropertyName("fault")] public string? Fault { get; set; }
    [JsonPropertyName("damage")] public string? Damage { get; set; }
    [JsonPropertyName("accessories")] public string? Accessories { get; set; }
    [JsonPropertyName("tray")] public string? Tray { get; set; }
    [JsonPropertyName("intake_mode")] public string? IntakeMode { get; set; }
    [JsonPropertyName("priority")] public string? Priority { get; set; }
    [JsonPropertyName("next_action")] public string? NextAction { get; set; }
    [JsonPropertyName("promised_on")] public string? PromisedOn { get; set; }
    [JsonPropertyName("parts_eta")] public string? PartsEta { get; set; }
    [JsonPropertyName("parts_eta_note")] public string? PartsEtaNote { get; set; }
    [JsonPropertyName("terms_delivered_at")] public string? TermsDeliveredAt { get; set; }
    [JsonPropertyName("quote_only")] public int QuoteOnly { get; set; }
    [JsonPropertyName("brief")] public string? Brief { get; set; }
    [JsonPropertyName("bench_sticky")] public string? BenchSticky { get; set; }
    [JsonPropertyName("warranty_days")] public int? WarrantyDays { get; set; }
    [JsonPropertyName("warranty_starts_on")] public string? WarrantyStartsOn { get; set; }
    [JsonPropertyName("family_visit_id")] public string? FamilyVisitId { get; set; }
    [JsonPropertyName("family_visit_label")] public string? FamilyVisitLabel { get; set; }

    public bool IsSoftQuote => QuoteOnly == 1;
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
    [JsonPropertyName("version")] public int Version { get; set; }
    [JsonPropertyName("expires_on")] public string? ExpiresOn { get; set; }
    [JsonPropertyName("issued_at")] public string? IssuedAt { get; set; }
    [JsonPropertyName("total_cents")] public long? TotalCents { get; set; }
    [JsonPropertyName("gst_cents")] public long? GstCents { get; set; }
    [JsonPropertyName("lines")] public List<QuoteLineDto> Lines { get; set; } = new();
    [JsonPropertyName("summary")] public QuoteSummaryDto? Summary { get; set; }
}

public sealed class QuoteSummaryDto
{
    [JsonPropertyName("partsCents")] public long PartsCents { get; set; }
    [JsonPropertyName("labourCents")] public long LabourCents { get; set; }
    [JsonPropertyName("discountCents")] public long DiscountCents { get; set; }
    [JsonPropertyName("gstCents")] public long GstCents { get; set; }
    [JsonPropertyName("totalCents")] public long TotalCents { get; set; }
    [JsonPropertyName("lines")] public List<QuoteLineDto> Lines { get; set; } = new();
}

public sealed class QuoteLineDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("description")] public string Description { get; set; } = "";
    [JsonPropertyName("qty")] public int Qty { get; set; }
    [JsonPropertyName("unitCents")] public long UnitCents { get; set; }
    [JsonPropertyName("kind")] public string Kind { get; set; } = "";
    [JsonPropertyName("sku")] public string? Sku { get; set; }

    public string DisplayLine =>
        $"{KindLabel}{Description} · ×{Qty} · {Services.Money.Aud(UnitCents * Qty)}";

    private string KindLabel => Kind switch
    {
        "labour" => "Labour · ",
        "discount" => "Discount · ",
        "consumable" => "Consumable · ",
        "part" => "Part · ",
        _ => ""
    };
}

public sealed class LabourChoiceDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("repair_type")] public string RepairType { get; set; } = "";
    [JsonPropertyName("device_model")] public string DeviceModel { get; set; } = "";
    [JsonPropertyName("labour_cents")] public long LabourCents { get; set; }
    [JsonPropertyName("estimated_minutes")] public int EstimatedMinutes { get; set; }

    public string DisplayLabel =>
        string.IsNullOrWhiteSpace(DeviceModel)
            ? $"{RepairType} · {Services.Money.Aud(LabourCents)}"
            : $"{DeviceModel} · {RepairType} · {Services.Money.Aud(LabourCents)}";
}

public sealed class ApiErrorDetailDto
{
    [JsonPropertyName("error")] public string? Error { get; set; }
    [JsonPropertyName("code")] public string? Code { get; set; }
    [JsonPropertyName("barcode")] public string? Barcode { get; set; }
    [JsonPropertyName("choices")] public List<LabourChoiceDto>? Choices { get; set; }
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
    [JsonPropertyName("actor_name")] public string? ActorName { get; set; }

    public string DisplayLine
    {
        get
        {
            var when = At.Length >= 16 ? At[..16].Replace('T', ' ') : At;
            var who = string.IsNullOrWhiteSpace(ActorName) ? "" : $"{ActorName} · ";
            return $"{who}{when}: {Body}";
        }
    }
}

public sealed class CheckDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("label")] public string Label { get; set; } = "";
    [JsonPropertyName("phase")] public string Phase { get; set; } = "";
    [JsonPropertyName("result")] public string? Result { get; set; }

    public bool IsDone => string.Equals(Result, "pass", StringComparison.OrdinalIgnoreCase);
    public string ResultLabel => string.IsNullOrWhiteSpace(Result) ? "Not done" : Result!;
}

public sealed class PaymentDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("kind")] public string Kind { get; set; } = "";
    [JsonPropertyName("amount_cents")] public long AmountCents { get; set; }
    [JsonPropertyName("amountCents")] public long AmountCentsCamel { set => AmountCents = value != 0 ? value : AmountCents; }
    [JsonPropertyName("status")] public string Status { get; set; } = "";
    [JsonPropertyName("method")] public string Method { get; set; } = "";
    [JsonPropertyName("sandbox")] public int Sandbox { get; set; }

    public bool IsPending => string.Equals(Status, "pending", StringComparison.OrdinalIgnoreCase);
    public string DisplayLine =>
        $"{Kind} · A${AmountCents / 100m:0.00} · {Status} · {Method}" + (Sandbox == 1 ? " · sandbox" : "");
}

public sealed class BusinessModulesDto
{
    [JsonPropertyName("mobileRepairs")] public bool MobileRepairs { get; set; } = true;
    [JsonPropertyName("tabletRepairs")] public bool TabletRepairs { get; set; } = true;
    [JsonPropertyName("laptopRepairs")] public bool LaptopRepairs { get; set; } = true;
    [JsonPropertyName("desktopRepairs")] public bool DesktopRepairs { get; set; } = true;
    [JsonPropertyName("consoleRepairs")] public bool ConsoleRepairs { get; set; } = true;
    [JsonPropertyName("retailAccessories")] public bool RetailAccessories { get; set; } = true;
    [JsonPropertyName("refurbishedDevices")] public bool RefurbishedDevices { get; set; } = true;
    [JsonPropertyName("buybackTradeIns")] public bool BuybackTradeIns { get; set; } = true;
    [JsonPropertyName("staffing")] public bool Staffing { get; set; } = true;
    [JsonPropertyName("repairBays")] public bool RepairBays { get; set; } = true;
    [JsonPropertyName("complexScheduling")] public bool ComplexScheduling { get; set; } = true;
    [JsonPropertyName("multiLocation")] public bool MultiLocation { get; set; }
}

public sealed class BusinessModeDto
{
    [JsonPropertyName("operatingMode")] public string OperatingMode { get; set; } = "small_shop";
    [JsonPropertyName("modules")] public BusinessModulesDto Modules { get; set; } = new();
}

public sealed class ConsentDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("jobId")] public string JobId { get; set; } = "";
    [JsonPropertyName("consentType")] public string ConsentType { get; set; } = "";
    [JsonPropertyName("status")] public string Status { get; set; } = "";
    [JsonPropertyName("method")] public string? Method { get; set; }
    [JsonPropertyName("hasSignature")] public bool HasSignature { get; set; }
    [JsonPropertyName("signerName")] public string? SignerName { get; set; }
    [JsonPropertyName("expiresAt")] public string? ExpiresAt { get; set; }
    [JsonPropertyName("completedAt")] public string? CompletedAt { get; set; }
    [JsonPropertyName("documentHash")] public string? DocumentHash { get; set; }
}

public sealed class ConsentListDto
{
    [JsonPropertyName("consents")] public List<ConsentDto> Consents { get; set; } = new();
}

public sealed class ConsentCreateResultDto
{
    [JsonPropertyName("consent")] public ConsentDto Consent { get; set; } = new();
    [JsonPropertyName("signingToken")] public string SigningToken { get; set; } = "";
    [JsonPropertyName("signingUrl")] public string? SigningUrl { get; set; }
    [JsonPropertyName("qrDataUrl")] public string? QrDataUrl { get; set; }
    [JsonPropertyName("publicConfigured")] public bool PublicConfigured { get; set; }
    [JsonPropertyName("localOnly")] public bool LocalOnly { get; set; }
    [JsonPropertyName("smsAllowed")] public bool SmsAllowed { get; set; }
}

/// <summary>Result of POST /api/jobs/:id/consents/terminal (Square SIGNATURE or QR fallback).</summary>
public sealed class TerminalConsentResultDto
{
    [JsonPropertyName("mode")] public string Mode { get; set; } = "";
    [JsonPropertyName("consentId")] public string ConsentId { get; set; } = "";
    [JsonPropertyName("actionId")] public string? ActionId { get; set; }
    [JsonPropertyName("status")] public string? Status { get; set; }
    [JsonPropertyName("deviceId")] public string? DeviceId { get; set; }
    [JsonPropertyName("signingToken")] public string? SigningToken { get; set; }
    [JsonPropertyName("signingUrl")] public string? SigningUrl { get; set; }
    [JsonPropertyName("qrDataUrl")] public string? QrDataUrl { get; set; }
    [JsonPropertyName("publicConfigured")] public bool PublicConfigured { get; set; }
    [JsonPropertyName("localOnly")] public bool LocalOnly { get; set; }
    [JsonPropertyName("reason")] public string? Reason { get; set; }
}

public sealed class CustomerPortalStatusDto
{
    [JsonPropertyName("publicConfigured")] public bool PublicConfigured { get; set; }
    [JsonPropertyName("localOnly")] public bool LocalOnly { get; set; }
    [JsonPropertyName("baseUrl")] public string? BaseUrl { get; set; }
    [JsonPropertyName("hint")] public string? Hint { get; set; }
}

/// <summary>Result of POST /api/consents/:id/terminal-sync.</summary>
public sealed class TerminalConsentSyncDto
{
    [JsonPropertyName("consentId")] public string ConsentId { get; set; } = "";
    [JsonPropertyName("status")] public string Status { get; set; } = "";
}

public sealed class ConsentWarningDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("title")] public string Title { get; set; } = "";
    [JsonPropertyName("description")] public string Description { get; set; } = "";
    [JsonPropertyName("shortDescription")] public string ShortDescription { get; set; } = "";
    [JsonPropertyName("deviceCategories")] public List<string> DeviceCategories { get; set; } = new();
    [JsonPropertyName("repairServices")] public List<string> RepairServices { get; set; } = new();
    [JsonPropertyName("conditionFlags")] public List<string> ConditionFlags { get; set; } = new();
    [JsonPropertyName("mandatory")] public bool Mandatory { get; set; } = true;
    [JsonPropertyName("requireAck")] public bool RequireAck { get; set; } = true;
    [JsonPropertyName("displayOrder")] public int DisplayOrder { get; set; } = 100;
    [JsonPropertyName("active")] public bool Active { get; set; } = true;
    [JsonPropertyName("version")] public int Version { get; set; } = 1;

    public string CategoriesLabel => DeviceCategories.Count == 0 ? "All devices" : string.Join(", ", DeviceCategories);
    public string StatusLabel => Active ? "Active" : "Inactive";
    public string SummaryLine =>
        $"{Title} · {StatusLabel} · {CategoriesLabel}" +
        (ConditionFlags.Count > 0 ? $" · flags: {string.Join(", ", ConditionFlags)}" : "");
}

public sealed class ConsentWarningListDto
{
    [JsonPropertyName("warnings")] public List<ConsentWarningDto> Warnings { get; set; } = new();
}

public sealed class ConsentWarningSaveResultDto
{
    [JsonPropertyName("warning")] public ConsentWarningDto Warning { get; set; } = new();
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

public sealed class SignatureSavedDto
{
    [JsonPropertyName("signatureId")] public string SignatureId { get; set; } = "";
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
    [JsonPropertyName("pricing")] public PricingDto? Pricing { get; set; }
    [JsonPropertyName("diagnostic")] public DiagnosticDto? Diagnostic { get; set; }
    [JsonPropertyName("square")] public SquareDto Square { get; set; } = new();
    [JsonPropertyName("terms")] public TermsDto Terms { get; set; } = new();
    [JsonPropertyName("presets")] public List<PresetDto> Presets { get; set; } = new();
    [JsonPropertyName("integrations")] public IntegrationsDto? Integrations { get; set; }
    [JsonPropertyName("user")] public UserDto User { get; set; } = new();
}

public sealed class PricingDto
{
    [JsonPropertyName("shopMarkupBps")] public int ShopMarkupBps { get; set; } = 1000;
    [JsonPropertyName("defaultMarkupBps")] public int? DefaultMarkupBps { get; set; }
    [JsonPropertyName("gstRegistered")] public bool GstRegistered { get; set; } = true;
    [JsonPropertyName("gstRateBps")] public int GstRateBps { get; set; } = 1000;
    [JsonPropertyName("defaultLabourCents")] public long DefaultLabourCents { get; set; } = 5000;
}

public sealed class DiagnosticDto
{
    [JsonPropertyName("feeCents")] public long FeeCents { get; set; } = 3000;
    [JsonPropertyName("policy")] public string Policy { get; set; } = "apply_to_repair";
}

public sealed class IntegrationsDto
{
    [JsonPropertyName("sms")] public SmsIntegrationDto Sms { get; set; } = new();
    [JsonPropertyName("imei")] public ImeiIntegrationDto Imei { get; set; } = new();
}

public sealed class SmsIntegrationDto
{
    [JsonPropertyName("provider")] public string Provider { get; set; } = "generic";
    [JsonPropertyName("apiUrl")] public string ApiUrl { get; set; } = "";
    [JsonPropertyName("from")] public string From { get; set; } = "";
    [JsonPropertyName("accountSid")] public string AccountSid { get; set; } = "";
    [JsonPropertyName("configured")] public bool Configured { get; set; }
    [JsonPropertyName("hint")] public string Hint { get; set; } = "";
}

public sealed class ImeiIntegrationDto
{
    [JsonPropertyName("provider")] public string Provider { get; set; } = "generic";
    [JsonPropertyName("apiUrl")] public string ApiUrl { get; set; } = "";
    [JsonPropertyName("configured")] public bool Configured { get; set; }
    [JsonPropertyName("hint")] public string Hint { get; set; } = "";
}

public sealed class ImeiLookupDto
{
    [JsonPropertyName("configured")] public bool Configured { get; set; }
    [JsonPropertyName("imei")] public string Imei { get; set; } = "";
    [JsonPropertyName("validChecksum")] public bool ValidChecksum { get; set; }
    [JsonPropertyName("brand")] public string Brand { get; set; } = "";
    [JsonPropertyName("model")] public string Model { get; set; } = "";
    [JsonPropertyName("modelName")] public string ModelName { get; set; } = "";
    [JsonPropertyName("carrier")] public string Carrier { get; set; } = "";
    [JsonPropertyName("message")] public string Message { get; set; } = "";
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
    [JsonPropertyName("accountVerifiedAt")] public string? AccountVerifiedAt { get; set; }
    [JsonPropertyName("terminalTestedAt")] public string? TerminalTestedAt { get; set; }
    [JsonPropertyName("locationId")] public string? LocationId { get; set; }
    [JsonPropertyName("environment")] public string? Environment { get; set; }
    [JsonPropertyName("configured")] public bool Configured { get; set; }
    [JsonPropertyName("hint")] public string? Hint { get; set; }
    [JsonPropertyName("devices")] public List<SquareDeviceDto> Devices { get; set; } = new();
}

public sealed class SquareDeviceDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("sandbox")] public bool Sandbox { get; set; }
    [JsonPropertyName("pairedAt")] public string? PairedAt { get; set; }
    [JsonPropertyName("status")] public string Status { get; set; } = "";
    [JsonPropertyName("deviceCode")] public string? DeviceCode { get; set; }
    [JsonPropertyName("codeId")] public string? CodeId { get; set; }

    public string DisplayLine =>
        $"{Name} · {Status}"
        + (string.IsNullOrWhiteSpace(DeviceCode) ? "" : $" · code {DeviceCode}")
        + (Sandbox ? " · sandbox" : "");
}

public sealed class SquarePairResultDto
{
    [JsonPropertyName("deviceId")] public string? DeviceId { get; set; }
    [JsonPropertyName("code")] public string Code { get; set; } = "";
    [JsonPropertyName("codeId")] public string? CodeId { get; set; }
    [JsonPropertyName("sandbox")] public bool Sandbox { get; set; }
    [JsonPropertyName("status")] public string Status { get; set; } = "";
    [JsonPropertyName("message")] public string? Message { get; set; }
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
    [JsonPropertyName("read")] public bool Read { get; set; }
}

public sealed class NotificationsResponseDto
{
    [JsonPropertyName("notifications")] public List<NotificationDto> Notifications { get; set; } = new();
    [JsonPropertyName("unreadCount")] public int UnreadCount { get; set; }
}

public sealed class NotificationReadResponseDto
{
    [JsonPropertyName("ok")] public bool Ok { get; set; }
    [JsonPropertyName("id")] public string? Id { get; set; }
    [JsonPropertyName("read")] public bool Read { get; set; }
    [JsonPropertyName("marked")] public int Marked { get; set; }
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
    [JsonPropertyName("status")] public string Status { get; set; } = "";

    public string DisplayLine => $"{CustomerName} · {Model} · {Grade} · {Status}";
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
    [JsonPropertyName("part_grade")] public string? PartGrade { get; set; }
    [JsonPropertyName("labour_cents")] public long LabourCents { get; set; }
    [JsonPropertyName("estimated_minutes")] public int EstimatedMinutes { get; set; }

    public string DisplayLine =>
        $"{DeviceModel} · {RepairType}"
        + (string.IsNullOrWhiteSpace(PartGrade) ? "" : $" · {PartGrade}")
        + $" · {Services.Money.Aud(LabourCents)} · {EstimatedMinutes} min";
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
    [JsonPropertyName("bin")] public string Bin { get; set; } = "";
    [JsonPropertyName("tiedUpCents")] public long TiedUpCents { get; set; }
    [JsonPropertyName("lastFitted")] public string? LastFitted { get; set; }

    public string DisplayLine =>
        string.IsNullOrWhiteSpace(LastFitted)
            ? $"{Name} · {Sku} · qty {OnHand}"
            : $"{Name} · {Sku} · qty {OnHand} · last fit {LastFitted}";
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
    [JsonPropertyName("promisedOn")] public string? PromisedOn { get; set; }
    [JsonPropertyName("partsEtaNote")] public string? PartsEtaNote { get; set; }
    [JsonPropertyName("waitLabel")] public string WaitLabel { get; set; } = "";
}

public sealed class BoardDisplaysDto
{
    [JsonPropertyName("displays")] public List<BoardDisplayDto> Displays { get; set; } = new();
}

public sealed class BoardDisplayDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("code")] public string Code { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("paired")] public bool Paired { get; set; }
    [JsonPropertyName("pairedAt")] public string? PairedAt { get; set; }
    [JsonPropertyName("lastSeenAt")] public string? LastSeenAt { get; set; }
    [JsonPropertyName("createdAt")] public string CreatedAt { get; set; } = "";

    public string DisplayLine =>
        Paired
            ? $"{Name} · paired · {Code}"
            : $"{Code} · waiting for pair";
}

public sealed class QuotesDeckDto
{
    [JsonPropertyName("quotes")] public List<QuoteDeckItemDto> Quotes { get; set; } = new();
}

public sealed class QuoteDeckItemDto
{
    [JsonPropertyName("jobId")] public string JobId { get; set; } = "";
    [JsonPropertyName("number")] public string Number { get; set; } = "";
    [JsonPropertyName("jobStatus")] public string JobStatus { get; set; } = "";
    [JsonPropertyName("customerName")] public string CustomerName { get; set; } = "";
    [JsonPropertyName("customerPhone")] public string CustomerPhone { get; set; } = "";
    [JsonPropertyName("device")] public string Device { get; set; } = "";
    [JsonPropertyName("fault")] public string Fault { get; set; } = "";
    [JsonPropertyName("quoteId")] public string? QuoteId { get; set; }
    [JsonPropertyName("quoteStatus")] public string QuoteStatus { get; set; } = "none";
    [JsonPropertyName("version")] public int? Version { get; set; }
    [JsonPropertyName("totalCents")] public long? TotalCents { get; set; }
    [JsonPropertyName("expiresOn")] public string? ExpiresOn { get; set; }
    [JsonPropertyName("createdAt")] public string? CreatedAt { get; set; }
    [JsonPropertyName("issuedAt")] public string? IssuedAt { get; set; }
    [JsonPropertyName("promisedOn")] public string? PromisedOn { get; set; }
    [JsonPropertyName("partsEta")] public string? PartsEta { get; set; }
    [JsonPropertyName("nextAction")] public string NextAction { get; set; } = "";

    public string TitleLine =>
        string.IsNullOrWhiteSpace(Device)
            ? $"{Number} · {CustomerName}"
            : $"{Number} · {CustomerName} · {Device}";

    public string RepairLine =>
        string.IsNullOrWhiteSpace(Fault) ? NextAction : Fault;

    public string CreatedLabel
    {
        get
        {
            if (string.IsNullOrWhiteSpace(CreatedAt)) return "—";
            return DateTime.TryParse(CreatedAt, out var dt) ? dt.ToLocalTime().ToString("dd MMM yyyy") : CreatedAt;
        }
    }

    public string ExpiryLabel => string.IsNullOrWhiteSpace(ExpiresOn) ? "—" : ExpiresOn;

    public string MetaLine
    {
        get
        {
            var bits = new List<string>();
            if (!string.IsNullOrWhiteSpace(CustomerPhone)) bits.Add(CustomerPhone);
            if (!string.IsNullOrWhiteSpace(PromisedOn)) bits.Add($"Promise {PromisedOn}");
            if (!string.IsNullOrWhiteSpace(PartsEta)) bits.Add($"Parts {PartsEta}");
            if (!string.IsNullOrWhiteSpace(NextAction)) bits.Add(NextAction);
            return string.Join(" · ", bits);
        }
    }

    public string TotalLabel => TotalCents is null ? "—" : Services.Money.Aud(TotalCents.Value);

    public string StatusBadge => QuoteStatus switch
    {
        "draft" => "Draft",
        "issued" => "Awaiting approval",
        "approved" => "Accepted",
        "accepted" => "Accepted",
        "declined" => "Declined",
        "expired" => "Expired",
        "cancelled" => "Cancelled",
        "none" => "No quote",
        _ => QuoteStatus,
    };

    public string StatusLine
    {
        get
        {
            var label = QuoteStatus switch
            {
                "draft" => Version is null ? "Draft quote" : $"Draft quote v{Version}",
                "issued" => Version is null ? "Awaiting approval" : $"Awaiting approval v{Version}",
                "approved" => Version is null ? "Accepted" : $"Accepted v{Version}",
                "declined" => "Declined",
                "expired" => "Expired",
                "none" => "No quote yet",
                _ => QuoteStatus,
            };
            if (TotalCents is not null) label += $" · {Services.Money.Aud(TotalCents.Value)}";
            if (!string.IsNullOrWhiteSpace(ExpiresOn)) label += $" · expires {ExpiresOn}";
            return label;
        }
    }
}

public sealed class RolesCatalogueDto
{
    [JsonPropertyName("roles")] public List<RoleInfoDto> Roles { get; set; } = new();
    [JsonPropertyName("customRoles")] public List<CustomRoleDto> CustomRoles { get; set; } = new();
    [JsonPropertyName("delegatablePermissions")] public List<string> DelegatablePermissions { get; set; } = new();
    [JsonPropertyName("permissionCatalogue")] public List<string> PermissionCatalogue { get; set; } = new();
}

public sealed class RoleInfoDto
{
    [JsonPropertyName("role")] public string Role { get; set; } = "";
    [JsonPropertyName("summary")] public string Summary { get; set; } = "";
    [JsonPropertyName("permissions")] public List<string> Permissions { get; set; } = new();
    [JsonPropertyName("builtin")] public bool Builtin { get; set; } = true;
    [JsonPropertyName("editable")] public bool Editable { get; set; }
}

public sealed class CustomRoleDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("summary")] public string Summary { get; set; } = "";
    [JsonPropertyName("baseRole")] public string BaseRole { get; set; } = "";
    [JsonPropertyName("grants")] public List<string> Grants { get; set; } = new();
    [JsonPropertyName("denies")] public List<string> Denies { get; set; } = new();
    [JsonPropertyName("permissions")] public List<string> Permissions { get; set; } = new();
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
    [JsonPropertyName("shopName")] public string ShopName { get; set; } = "";
    [JsonPropertyName("time")] public string Time { get; set; } = "";
    [JsonPropertyName("overallStatus")] public string OverallStatus { get; set; } = "";
    [JsonPropertyName("database")] public HealthProbeDto Database { get; set; } = new();
    [JsonPropertyName("version")] public HealthVersionDto Version { get; set; } = new();
    [JsonPropertyName("integrations")] public HealthIntegrationsDto Integrations { get; set; } = new();
    [JsonPropertyName("smsStatus")] public string SmsStatus { get; set; } = "";
    [JsonPropertyName("squareMode")] public string SquareMode { get; set; } = "";
    [JsonPropertyName("lastBackupAt")] public string? LastBackupAt { get; set; }
    [JsonPropertyName("lastBackupAgeHours")] public int? LastBackupAgeHours { get; set; }
    [JsonPropertyName("backupStale")] public bool BackupStale { get; set; }
    [JsonPropertyName("backupScheduleEnabled")] public bool BackupScheduleEnabled { get; set; }
    [JsonPropertyName("diskFreeBytes")] public long? DiskFreeBytes { get; set; }
    [JsonPropertyName("printQueueDepth")] public int PrintQueueDepth { get; set; }
    [JsonPropertyName("pendingOfflineNote")] public string PendingOfflineNote { get; set; } = "";
}

public sealed class HealthProbeDto
{
    [JsonPropertyName("ok")] public bool Ok { get; set; }
    [JsonPropertyName("latencyMs")] public int? LatencyMs { get; set; }
}

public sealed class HealthVersionDto
{
    [JsonPropertyName("product")] public string Product { get; set; } = "";
    [JsonPropertyName("version")] public string Version { get; set; } = "";
    [JsonPropertyName("codename")] public string Codename { get; set; } = "";
    [JsonPropertyName("versionLabel")] public string VersionLabel { get; set; } = "";
    [JsonPropertyName("serverPackage")] public string ServerPackage { get; set; } = "";
}

public sealed class HealthIntegrationsDto
{
    [JsonPropertyName("square")] public HealthIntegrationLineDto Square { get; set; } = new();
    [JsonPropertyName("sms")] public HealthIntegrationLineDto Sms { get; set; } = new();
    [JsonPropertyName("email")] public HealthIntegrationLineDto Email { get; set; } = new();
    [JsonPropertyName("website")] public HealthIntegrationLineDto Website { get; set; } = new();
}

public sealed class HealthIntegrationLineDto
{
    [JsonPropertyName("status")] public string Status { get; set; } = "";
    [JsonPropertyName("summary")] public string Summary { get; set; } = "";
}

public sealed class HealthExportDto
{
    [JsonPropertyName("exportedAt")] public string ExportedAt { get; set; } = "";
    [JsonPropertyName("secretsRedacted")] public bool SecretsRedacted { get; set; }
    [JsonPropertyName("health")] public HealthDetailDto Health { get; set; } = new();
    [JsonPropertyName("counts")] public Dictionary<string, int> Counts { get; set; } = new();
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
    [JsonPropertyName("eta_update")] public string EtaUpdate { get; set; } = "";
}

public sealed class AgendaDto
{
    [JsonPropertyName("day")] public string Day { get; set; } = "";
    [JsonPropertyName("appointments")] public List<AppointmentDto> Appointments { get; set; } = new();
    [JsonPropertyName("jobs")] public List<AgendaJobDto> Jobs { get; set; } = new();
}

public sealed class AppointmentDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("customerName")] public string CustomerName { get; set; } = "";
    [JsonPropertyName("customerPhone")] public string CustomerPhone { get; set; } = "";
    [JsonPropertyName("device")] public string Device { get; set; } = "";
    [JsonPropertyName("fault")] public string Fault { get; set; } = "";
    [JsonPropertyName("startsAt")] public string StartsAt { get; set; } = "";
    [JsonPropertyName("durationMinutes")] public int DurationMinutes { get; set; }
    [JsonPropertyName("status")] public string Status { get; set; } = "";

    public string DisplayLine =>
        $"{StartsAt.Replace('T', ' ').SliceSafe(0, 16)} · {CustomerName} · {Device} · {Fault}";
}

public sealed class AgendaJobDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("number")] public string Number { get; set; } = "";
    [JsonPropertyName("status")] public string Status { get; set; } = "";
    [JsonPropertyName("customerName")] public string CustomerName { get; set; } = "";
    [JsonPropertyName("device")] public string Device { get; set; } = "";
    [JsonPropertyName("tray")] public string? Tray { get; set; }
    [JsonPropertyName("waitLabel")] public string WaitLabel { get; set; } = "";

    public string DisplayLine => $"{Number} · {CustomerName} · {Device} · {WaitLabel}";
}

public sealed class TechBoardDto
{
    [JsonPropertyName("techs")] public List<TechWorkloadDto> Techs { get; set; } = new();
    [JsonPropertyName("unassigned")] public List<TechJobDto> Unassigned { get; set; } = new();
    [JsonPropertyName("updatedAt")] public string UpdatedAt { get; set; } = "";
}

public sealed class TechWorkloadDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("count")] public int Count { get; set; }
    [JsonPropertyName("jobs")] public List<TechJobDto> Jobs { get; set; } = new();
}

public sealed class TechJobDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("number")] public string Number { get; set; } = "";
    [JsonPropertyName("status")] public string Status { get; set; } = "";
    [JsonPropertyName("device")] public string Device { get; set; } = "";
    [JsonPropertyName("customerName")] public string CustomerName { get; set; } = "";
    [JsonPropertyName("tray")] public string? Tray { get; set; }
    [JsonPropertyName("waitLabel")] public string WaitLabel { get; set; } = "";

    public string DisplayLine => $"{Number} · {Device} · {WaitLabel}";
}

public sealed class FaultChipsDto
{
    [JsonPropertyName("chips")] public List<string> Chips { get; set; } = new();
}

public sealed class AccountingExportDto
{
    [JsonPropertyName("from")] public string From { get; set; } = "";
    [JsonPropertyName("to")] public string To { get; set; } = "";
    [JsonPropertyName("csv")] public string Csv { get; set; } = "";
    [JsonPropertyName("rows")] public int Rows { get; set; }
}

public sealed class ExperienceBriefDto
{
    [JsonPropertyName("day")] public string Day { get; set; } = "";
    [JsonPropertyName("appointmentCount")] public int AppointmentCount { get; set; }
    [JsonPropertyName("readyCount")] public int ReadyCount { get; set; }
    [JsonPropertyName("walkInCount")] public int WalkInCount { get; set; }
    [JsonPropertyName("unassignedCount")] public int UnassignedCount { get; set; }
    [JsonPropertyName("tip")] public string Tip { get; set; } = "";
}

public sealed class BoardQuietHoursDto
{
    [JsonPropertyName("enabled")] public bool Enabled { get; set; }
    [JsonPropertyName("start")] public string Start { get; set; } = "18:00";
    [JsonPropertyName("end")] public string End { get; set; } = "08:00";
    [JsonPropertyName("message")] public string Message { get; set; } = "Shop closed — pickups resume at opening.";
    [JsonPropertyName("active")] public bool Active { get; set; }
}

internal static class StringSliceExt
{
    public static string SliceSafe(this string value, int start, int length)
    {
        if (string.IsNullOrEmpty(value) || start >= value.Length) return value;
        return value.Substring(start, Math.Min(length, value.Length - start));
    }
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

    public string DisplayLine => $"{Label} · {Kind} · {Status}";
}

public sealed class AttachmentDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("kind")] public string Kind { get; set; } = "";
    [JsonPropertyName("filename")] public string Filename { get; set; } = "";
}

public sealed class HomeDashboardDto
{
    [JsonPropertyName("day")] public string Day { get; set; } = "";
    [JsonPropertyName("appointments")] public List<HomeAppointmentDto> Appointments { get; set; } = new();
    [JsonPropertyName("dueJobs")] public List<HomeJobDto> DueJobs { get; set; } = new();
    [JsonPropertyName("openJobs")] public List<HomeJobDto> OpenJobs { get; set; } = new();
    [JsonPropertyName("readyJobs")] public List<HomeJobDto> ReadyJobs { get; set; } = new();
    [JsonPropertyName("reminders")] public List<HomeReminderDto> Reminders { get; set; } = new();
    [JsonPropertyName("counts")] public HomeCountsDto Counts { get; set; } = new();
}

public sealed class HomeCountsDto
{
    [JsonPropertyName("open")] public int Open { get; set; }
    [JsonPropertyName("ready")] public int Ready { get; set; }
    [JsonPropertyName("appointments")] public int Appointments { get; set; }
    [JsonPropertyName("lowStock")] public int LowStock { get; set; }
    [JsonPropertyName("overdue")] public int Overdue { get; set; }
    [JsonPropertyName("quotesWaiting")] public int QuotesWaiting { get; set; }
}

public sealed class HomeAppointmentDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("customerName")] public string CustomerName { get; set; } = "";
    [JsonPropertyName("customerPhone")] public string CustomerPhone { get; set; } = "";
    [JsonPropertyName("device")] public string Device { get; set; } = "";
    [JsonPropertyName("fault")] public string Fault { get; set; } = "";
    [JsonPropertyName("startsAt")] public string StartsAt { get; set; } = "";

    public string DisplayLine
    {
        get
        {
            var time = StartsAt.Length >= 16 ? StartsAt[11..16] : StartsAt;
            return $"{time} · {CustomerName} · {Device} · {Fault}";
        }
    }
}

public sealed class HomeWeekCalendarDto
{
    [JsonPropertyName("start")] public string Start { get; set; } = "";
    [JsonPropertyName("days")] public List<HomeCalendarDayDto> Days { get; set; } = new();
}

public sealed class HomeCalendarDayDto
{
    [JsonPropertyName("day")] public string Day { get; set; } = "";
    [JsonPropertyName("weekday")] public string Weekday { get; set; } = "";
    [JsonPropertyName("dayNum")] public string DayNum { get; set; } = "";
    [JsonPropertyName("isToday")] public bool IsToday { get; set; }
    [JsonPropertyName("appointmentCount")] public int AppointmentCount { get; set; }
    [JsonPropertyName("dueCount")] public int DueCount { get; set; }
    [JsonPropertyName("appointments")] public List<HomeAppointmentDto> Appointments { get; set; } = new();
    [JsonPropertyName("dueJobs")] public List<HomeJobDto> DueJobs { get; set; } = new();

    public string CountLabel =>
        AppointmentCount + DueCount == 0 ? "—" : $"{AppointmentCount}b · {DueCount}d";

    public string TodayMark => IsToday ? "Today" : "";
}

public sealed class HomeJobDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("number")] public string Number { get; set; } = "";
    [JsonPropertyName("status")] public string? Status { get; set; }
    [JsonPropertyName("customerName")] public string CustomerName { get; set; } = "";
    [JsonPropertyName("customerPhone")] public string? CustomerPhone { get; set; }
    [JsonPropertyName("device")] public string Device { get; set; } = "";
    [JsonPropertyName("fault")] public string? Fault { get; set; }
    [JsonPropertyName("tray")] public string? Tray { get; set; }
    [JsonPropertyName("priority")] public string? Priority { get; set; }
    [JsonPropertyName("promisedOn")] public string? PromisedOn { get; set; }
    [JsonPropertyName("waitLabel")] public string? WaitLabel { get; set; }

    public string DisplayLine =>
        string.IsNullOrWhiteSpace(WaitLabel)
            ? $"{Number} · {CustomerName} · {Device}{(string.IsNullOrWhiteSpace(Status) ? "" : $" · {Status}")}"
            : $"{Number} · {CustomerName} · {Device} · {WaitLabel}";

    public string TitleLine => $"{Number} · {CustomerName} · {Device}";

    public string MetaLine
    {
        get
        {
            var bits = new List<string>();
            if (!string.IsNullOrWhiteSpace(Status)) bits.Add(Status!);
            if (!string.IsNullOrWhiteSpace(Priority) && Priority != "normal") bits.Add(Priority!);
            if (!string.IsNullOrWhiteSpace(Fault)) bits.Add(Fault!);
            if (!string.IsNullOrWhiteSpace(Tray)) bits.Add($"Tray {Tray}");
            if (!string.IsNullOrWhiteSpace(PromisedOn)) bits.Add($"Promise {PromisedOn}");
            return string.Join(" · ", bits);
        }
    }
}

public sealed class HomeReminderDto
{
    [JsonPropertyName("kind")] public string Kind { get; set; } = "";
    [JsonPropertyName("title")] public string Title { get; set; } = "";
    [JsonPropertyName("detail")] public string Detail { get; set; } = "";
    [JsonPropertyName("href")] public string Href { get; set; } = "";
}

public sealed class InventoryBrowseDto
{
    [JsonPropertyName("parts")] public List<InventoryPartDto> Parts { get; set; } = new();
}

public sealed class CreatePartResponseDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("sku")] public string Sku { get; set; } = "";
    [JsonPropertyName("barcode")] public string Barcode { get; set; } = "";
    [JsonPropertyName("costCents")] public long CostCents { get; set; }
    [JsonPropertyName("sellCents")] public long? SellCents { get; set; }
    [JsonPropertyName("priceSource")] public string? PriceSource { get; set; }
    [JsonPropertyName("partMarkupBps")] public int? PartMarkupBps { get; set; }
}

public sealed class InventoryPartDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("sku")] public string Sku { get; set; } = "";
    [JsonPropertyName("barcode")] public string Barcode { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("models")] public string Models { get; set; } = "";
    [JsonPropertyName("supplier")] public string Supplier { get; set; } = "";
    [JsonPropertyName("bin")] public string Bin { get; set; } = "";
    [JsonPropertyName("locationId")] public string? LocationId { get; set; }
    [JsonPropertyName("locationCode")] public string? LocationCode { get; set; }
    [JsonPropertyName("costCents")] public long CostCents { get; set; }
    [JsonPropertyName("sellCents")] public long? SellCents { get; set; }
    [JsonPropertyName("priceSource")] public string? PriceSource { get; set; }
    [JsonPropertyName("partMarkupBps")] public int? PartMarkupBps { get; set; }
    [JsonPropertyName("manualSellCents")] public long? ManualSellCents { get; set; }
    [JsonPropertyName("onHand")] public int OnHand { get; set; }
    [JsonPropertyName("reserved")] public int Reserved { get; set; }
    [JsonPropertyName("available")] public int Available { get; set; }
    [JsonPropertyName("reorderPoint")] public int ReorderPoint { get; set; }
    [JsonPropertyName("low")] public bool Low { get; set; }

    public string CostLabel => $"Buy A${CostCents / 100.0:0.00}";
    public string SellLabel => SellCents is null ? "Sell --" : $"Sell A${SellCents.Value / 100.0:0.00}";
    public string MarkupLabel =>
        ManualSellCents is not null ? "manual sell"
        : PartMarkupBps is null ? "shop markup"
        : $"markup {PartMarkupBps.Value / 100.0:0.##}%";
    public string LocationLabel => string.IsNullOrWhiteSpace(LocationCode) ? (string.IsNullOrWhiteSpace(Bin) ? "—" : Bin) : LocationCode!;
    public string PriceSearchLine => $"{Name} · {Sku} · {CostLabel} · {SellLabel} · {MarkupLabel} · avail {Available}";
    public string LowLabel => Low ? "LOW STOCK" : "";
}

public sealed class StorageLocationsDto
{
    [JsonPropertyName("locations")] public List<StorageLocationDto> Locations { get; set; } = new();
}

public sealed class StorageLocationDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("code")] public string Code { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("kind")] public string Kind { get; set; } = "";
    [JsonPropertyName("parentId")] public string? ParentId { get; set; }
    [JsonPropertyName("active")] public bool Active { get; set; } = true;
    [JsonPropertyName("createdAt")] public string CreatedAt { get; set; } = "";

    public string DisplayLine => $"{Code} · {Name} ({Kind})";
}

public sealed class DeadStockReportDto
{
    [JsonPropertyName("days")] public int Days { get; set; }
    [JsonPropertyName("parts")] public List<DeadStockPartDto> Parts { get; set; } = new();
}

public sealed class StocktakeSessionDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("startedAt")] public string? StartedAt { get; set; }
    [JsonPropertyName("parts")] public List<StocktakePartDto> Parts { get; set; } = new();
}

public sealed class StocktakePartDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("sku")] public string Sku { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("systemQty")] public int SystemQty { get; set; }
    [JsonPropertyName("countedQty")] public int? CountedQty { get; set; }
}

public sealed class StocktakeActiveDto
{
    [JsonPropertyName("session")] public StocktakeSessionDto? Session { get; set; }
}

public sealed class SoftQuoteResponseDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("number")] public string Number { get; set; } = "";
    [JsonPropertyName("quoteId")] public string? QuoteId { get; set; }
    [JsonPropertyName("expiresOn")] public string? ExpiresOn { get; set; }
}

public sealed class DeviceCatalogDto
{
    [JsonPropertyName("brands")] public List<DeviceBrandDto> Brands { get; set; } = new();
    [JsonPropertyName("intakeTests")] public List<DeviceIntakeTestDto> IntakeTests { get; set; } = new();
    [JsonPropertyName("photoRequirements")] public List<PhotoRequirementDto> PhotoRequirements { get; set; } = new();
    [JsonPropertyName("repairGuideAud")] public List<RepairGuideDto> RepairGuideAud { get; set; } = new();
}

public sealed class DeviceBrandDto
{
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("models")] public List<string> Models { get; set; } = new();
}

public sealed class DeviceIntakeTestDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("label")] public string Label { get; set; } = "";
}

public sealed class PhotoRequirementDto
{
    [JsonPropertyName("kind")] public string Kind { get; set; } = "";
    [JsonPropertyName("label")] public string Label { get; set; } = "";
    [JsonPropertyName("required")] public bool Required { get; set; }
}

public sealed class RepairGuideDto
{
    [JsonPropertyName("fault")] public string Fault { get; set; } = "";
    [JsonPropertyName("labourFrom")] public int LabourFrom { get; set; }
    [JsonPropertyName("labourTo")] public int LabourTo { get; set; }
    [JsonPropertyName("note")] public string Note { get; set; } = "";

    public string DisplayLine => $"{Fault}: labour about A${LabourFrom}–A${LabourTo} · {Note}";
}

public partial class IntakeTestItem : CommunityToolkit.Mvvm.ComponentModel.ObservableObject
{
    public string Id { get; init; } = "";
    public string Label { get; init; } = "";

    private bool _isPass;
    private bool _isFail;
    private bool _isNa;
    private bool _isUnable;
    private bool _suppress;
    private string _reason = "";

    public bool IsPass
    {
        get => _isPass;
        set
        {
            if (_suppress) { SetProperty(ref _isPass, value); return; }
            if (!SetProperty(ref _isPass, value)) return;
            if (value)
            {
                _suppress = true;
                IsFail = false;
                IsNa = false;
                IsUnable = false;
                _suppress = false;
            }
        }
    }

    public bool IsFail
    {
        get => _isFail;
        set
        {
            if (_suppress) { SetProperty(ref _isFail, value); return; }
            if (!SetProperty(ref _isFail, value)) return;
            if (value)
            {
                _suppress = true;
                IsPass = false;
                IsNa = false;
                IsUnable = false;
                _suppress = false;
            }
        }
    }

    public bool IsNa
    {
        get => _isNa;
        set
        {
            if (_suppress) { SetProperty(ref _isNa, value); return; }
            if (!SetProperty(ref _isNa, value)) return;
            if (value)
            {
                _suppress = true;
                IsPass = false;
                IsFail = false;
                IsUnable = false;
                _suppress = false;
            }
        }
    }

    public bool IsUnable
    {
        get => _isUnable;
        set
        {
            if (_suppress) { SetProperty(ref _isUnable, value); return; }
            if (!SetProperty(ref _isUnable, value)) return;
            if (value)
            {
                _suppress = true;
                IsPass = false;
                IsFail = false;
                IsNa = false;
                _suppress = false;
            }
        }
    }

    public string Reason
    {
        get => _reason;
        set => SetProperty(ref _reason, value ?? "");
    }

    public string? Result =>
        IsPass ? "pass" : IsFail ? "fail" : IsNa ? "na" : IsUnable ? "unable" : null;
}

public partial class PhotoSlotItem : CommunityToolkit.Mvvm.ComponentModel.ObservableObject
{
    public string Kind { get; init; } = "";
    public string Label { get; init; } = "";

    private bool _required;
    public bool Required
    {
        get => _required;
        set
        {
            if (!SetProperty(ref _required, value)) return;
            OnPropertyChanged(nameof(RequiredMark));
            OnPropertyChanged(nameof(StatusText));
        }
    }

    [ObservableProperty] private string? path;

    public string RequiredMark => Required ? "*" : "";
    public string StatusText => string.IsNullOrWhiteSpace(Path)
        ? (Required ? "needed" : "optional")
        : System.IO.Path.GetFileName(Path)!;

    partial void OnPathChanged(string? value) => OnPropertyChanged(nameof(StatusText));
}

public sealed class ChecklistTemplatesDto
{
    [JsonPropertyName("templates")] public Dictionary<string, List<ChecklistTemplateItemDto>> Templates { get; set; } = new();
}

public sealed class ChecklistTemplateItemDto
{
    [JsonPropertyName("phase")] public string Phase { get; set; } = "post";
    [JsonPropertyName("label")] public string Label { get; set; } = "";
}

public sealed class QuoteTemplatesDto
{
    [JsonPropertyName("templates")] public List<QuoteTemplateDto> Templates { get; set; } = new();
}

public sealed class QuoteTemplateDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("brand")] public string Brand { get; set; } = "";
    [JsonPropertyName("model")] public string Model { get; set; } = "";
    [JsonPropertyName("fault")] public string Fault { get; set; } = "";
    [JsonPropertyName("sku")] public string? Sku { get; set; }
    [JsonPropertyName("labourCents")] public long LabourCents { get; set; }
    [JsonPropertyName("note")] public string? Note { get; set; }

    public string DisplayLine =>
        $"{Name} · {Brand} {Model} · labour A${LabourCents / 100.0:0.00}"
        + (string.IsNullOrWhiteSpace(Sku) ? "" : $" · SKU {Sku}");
}

public sealed class PickupQueueDto
{
    [JsonPropertyName("jobs")] public List<PickupJobDto> Jobs { get; set; } = new();
    [JsonPropertyName("today")] public string? Today { get; set; }
    [JsonPropertyName("timezone")] public string? Timezone { get; set; }
}

public sealed class PickupDeskMatchDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("number")] public string Number { get; set; } = "";
    [JsonPropertyName("customerName")] public string CustomerName { get; set; } = "";
    [JsonPropertyName("device")] public string Device { get; set; } = "";

    public string DisplayLine => $"{Number} · {CustomerName} · {Device}";
}

public sealed class PickupDeskResponseDto
{
    [JsonPropertyName("ambiguous")] public bool Ambiguous { get; set; }
    [JsonPropertyName("matches")] public List<PickupDeskMatchDto> Matches { get; set; } = new();
    [JsonPropertyName("job")] public PickupDeskJobDto? Job { get; set; }
    [JsonPropertyName("customer")] public PickupDeskCustomerDto? Customer { get; set; }
    [JsonPropertyName("qc")] public PickupDeskQcDto? Qc { get; set; }
    [JsonPropertyName("money")] public PickupDeskMoneyDto? Money { get; set; }
    [JsonPropertyName("warranty")] public PickupDeskWarrantyDto? Warranty { get; set; }
    [JsonPropertyName("parts")] public List<PickupDeskPartDto> Parts { get; set; } = new();
    [JsonPropertyName("pickupSignature")] public PickupDeskSignatureDto? PickupSignature { get; set; }
    [JsonPropertyName("canHandover")] public bool CanHandover { get; set; }
    [JsonPropertyName("blockers")] public List<string> Blockers { get; set; } = new();
    [JsonPropertyName("balanceMustAcknowledge")] public bool BalanceMustAcknowledge { get; set; }
}

public sealed class PickupDeskJobDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("number")] public string Number { get; set; } = "";
    [JsonPropertyName("status")] public string Status { get; set; } = "";
    [JsonPropertyName("brand")] public string Brand { get; set; } = "";
    [JsonPropertyName("model")] public string Model { get; set; } = "";
    [JsonPropertyName("deviceType")] public string? DeviceType { get; set; }
    [JsonPropertyName("imei")] public string? Imei { get; set; }
    [JsonPropertyName("serialNumber")] public string? SerialNumber { get; set; }
    [JsonPropertyName("tray")] public string? Tray { get; set; }
    [JsonPropertyName("accessories")] public string Accessories { get; set; } = "";
    [JsonPropertyName("damage")] public string Damage { get; set; } = "";
    [JsonPropertyName("fault")] public string Fault { get; set; } = "";
    [JsonPropertyName("readyException")] public string? ReadyException { get; set; }
}

public sealed class PickupDeskCustomerDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("phone")] public string Phone { get; set; } = "";
    [JsonPropertyName("email")] public string Email { get; set; } = "";
}

public sealed class PickupDeskQcDto
{
    [JsonPropertyName("total")] public int Total { get; set; }
    [JsonPropertyName("pending")] public int Pending { get; set; }
    [JsonPropertyName("failed")] public int Failed { get; set; }
    [JsonPropertyName("satisfied")] public int Satisfied { get; set; }
    [JsonPropertyName("failLabels")] public List<string> FailLabels { get; set; } = new();
    [JsonPropertyName("exception")] public string? Exception { get; set; }
    [JsonPropertyName("clear")] public bool Clear { get; set; }

    public string SummaryLine =>
        Exception is not null ? $"QC excepted: {Exception}"
        : Clear ? $"{Satisfied}/{Total} post-repair checks passed"
        : Failed > 0 ? $"{Failed} failed · {Pending} pending"
        : $"{Pending} post-repair checks still open";
}

public sealed class PickupDeskMoneyDto
{
    [JsonPropertyName("dueCents")] public long DueCents { get; set; }
    [JsonPropertyName("dueLabel")] public string DueLabel { get; set; } = "";
    [JsonPropertyName("totalCents")] public long TotalCents { get; set; }
    [JsonPropertyName("paidCents")] public long PaidCents { get; set; }
}

public sealed class PickupDeskWarrantyDto
{
    [JsonPropertyName("days")] public int Days { get; set; }
    [JsonPropertyName("startsOn")] public string? StartsOn { get; set; }
    [JsonPropertyName("endsOn")] public string? EndsOn { get; set; }
    [JsonPropertyName("daysLeft")] public int? DaysLeft { get; set; }
    [JsonPropertyName("active")] public bool Active { get; set; }
    [JsonPropertyName("summary")] public string Summary { get; set; } = "";
    [JsonPropertyName("fitted")] public List<WarrantyPartDto> Fitted { get; set; } = new();
}

public sealed class WarrantyPartDto
{
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("sku")] public string Sku { get; set; } = "";
    [JsonPropertyName("qty")] public int Qty { get; set; }
}

public sealed class PickupDeskPartDto
{
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("sku")] public string Sku { get; set; } = "";
    [JsonPropertyName("qty")] public int Qty { get; set; }
    [JsonPropertyName("status")] public string Status { get; set; } = "";

    public string DisplayLine => $"{Name} · {Sku} × {Qty} · {Status}";
}

public sealed class PickupDeskSignatureDto
{
    [JsonPropertyName("signerName")] public string SignerName { get; set; } = "";
    [JsonPropertyName("signedAt")] public string SignedAt { get; set; } = "";
    [JsonPropertyName("method")] public string Method { get; set; } = "";
}

public sealed class PickupJobDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("number")] public string Number { get; set; } = "";
    [JsonPropertyName("customerName")] public string CustomerName { get; set; } = "";
    [JsonPropertyName("customerPhone")] public string CustomerPhone { get; set; } = "";
    [JsonPropertyName("device")] public string Device { get; set; } = "";
    [JsonPropertyName("tray")] public string? Tray { get; set; }
    [JsonPropertyName("daysWaiting")] public int DaysWaiting { get; set; }
    [JsonPropertyName("ageDays")] public int AgeDays { get; set; }
    [JsonPropertyName("readyOn")] public string? ReadyOn { get; set; }
    [JsonPropertyName("nextFollowUpOn")] public string? NextFollowUpOn { get; set; }
    [JsonPropertyName("contactAttempts")] public int ContactAttempts { get; set; }
    [JsonPropertyName("ownerFlagged")] public bool OwnerFlagged { get; set; }
    [JsonPropertyName("ownerDecision")] public string? OwnerDecision { get; set; }
    [JsonPropertyName("lastContactAt")] public string? LastContactAt { get; set; }
    [JsonPropertyName("lastContactKind")] public string? LastContactKind { get; set; }
    [JsonPropertyName("titleLine")] public string? ApiTitleLine { get; set; }
    [JsonPropertyName("metaLine")] public string? ApiMetaLine { get; set; }

    public string TitleLine =>
        !string.IsNullOrWhiteSpace(ApiTitleLine) ? ApiTitleLine! : $"{Number} · {CustomerName} · {Device}";
    public string MetaLine
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(ApiMetaLine)) return ApiMetaLine!;
            var wait = AgeDays > 0 ? AgeDays : DaysWaiting;
            return $"Waiting {wait}d"
                + (string.IsNullOrWhiteSpace(ReadyOn) ? "" : $" · ready {ReadyOn}")
                + (string.IsNullOrWhiteSpace(NextFollowUpOn) ? "" : $" · next {NextFollowUpOn}")
                + (ContactAttempts > 0 ? $" · attempts {ContactAttempts}" : "")
                + (OwnerFlagged ? " · OWNER REVIEW" : "")
                + (string.IsNullOrWhiteSpace(Tray) ? "" : $" · tray {Tray}")
                + (string.IsNullOrWhiteSpace(CustomerPhone) ? "" : $" · {CustomerPhone}")
                + (string.IsNullOrWhiteSpace(LastContactKind) ? " · no contact yet" : $" · last {LastContactKind}");
        }
    }
}

public sealed class RefurbListDto
{
    [JsonPropertyName("units")] public List<RefurbUnitDto> Units { get; set; } = new();
}

public sealed class RefurbUnitDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("stock_code")] public string? StockCodeSnake { get; set; }
    [JsonPropertyName("stockCode")] public string? StockCodeCamel { get; set; }
    [JsonPropertyName("barcode")] public string? Barcode { get; set; }
    [JsonPropertyName("brand")] public string Brand { get; set; } = "";
    [JsonPropertyName("model")] public string Model { get; set; } = "";
    [JsonPropertyName("storage")] public string Storage { get; set; } = "";
    [JsonPropertyName("colour")] public string Colour { get; set; } = "";
    [JsonPropertyName("condition")] public string Condition { get; set; } = "";
    [JsonPropertyName("status")] public string Status { get; set; } = "";
    [JsonPropertyName("imei")] public string? Imei { get; set; }
    [JsonPropertyName("purchase_cents")] public long PurchaseCentsSnake { get; set; }
    [JsonPropertyName("purchaseCents")] public long PurchaseCentsCamel { get; set; }
    [JsonPropertyName("list_cents")] public long? ListCents { get; set; }
    [JsonPropertyName("sale_cents")] public long? SaleCents { get; set; }
    [JsonPropertyName("cashMarginCents")] public long? CashMarginCents { get; set; }
    [JsonPropertyName("marginAfterLabourCents")] public long? MarginAfterLabourCents { get; set; }
    [JsonPropertyName("sellerHidden")] public bool SellerHidden { get; set; }
    [JsonPropertyName("saleBlockReasons")] public List<string> SaleBlockReasons { get; set; } = new();

    public string StockCode => StockCodeCamel ?? StockCodeSnake ?? "";
    public long PurchaseCents => PurchaseCentsCamel != 0 ? PurchaseCentsCamel : PurchaseCentsSnake;
    public string TitleLine => $"{StockCode} · {Brand} {Model} {Storage}".Trim();
    public string MetaLine =>
        $"{Status}"
        + (string.IsNullOrWhiteSpace(Colour) ? "" : $" · {Colour}")
        + $" · cost A${PurchaseCents / 100.0:0.00}"
        + (CashMarginCents is null ? "" : $" · cash margin A${CashMarginCents.Value / 100.0:0.00}")
        + (SaleBlockReasons.Count == 0 ? "" : $" · blocked: {SaleBlockReasons[0]}");
}

public sealed class RefurbDashboardDto
{
    [JsonPropertyName("awaitingChecks")] public int AwaitingChecks { get; set; }
    [JsonPropertyName("readyToSell")] public int ReadyToSell { get; set; }
    [JsonPropertyName("cashTiedUpCents")] public long CashTiedUpCents { get; set; }
    [JsonPropertyName("averageDaysInStock")] public double AverageDaysInStock { get; set; }
    [JsonPropertyName("soldCount")] public int SoldCount { get; set; }
    [JsonPropertyName("actualProfitCents")] public long ActualProfitCents { get; set; }
    [JsonPropertyName("actualProfitAfterLabourCents")] public long ActualProfitAfterLabourCents { get; set; }
    [JsonPropertyName("gstRegistered")] public bool GstRegistered { get; set; }
    [JsonPropertyName("timezone")] public string Timezone { get; set; } = "Australia/Brisbane";
    [JsonPropertyName("ownerSetupNotes")] public string? OwnerSetupNotes { get; set; }
    [JsonPropertyName("ageBands")] public Dictionary<string, int>? AgeBands { get; set; }

    public string SummaryLine =>
        $"Checks {AwaitingChecks} · Ready {ReadyToSell} · Tied up A${CashTiedUpCents / 100.0:0.00} · Avg {AverageDaysInStock:0.#}d · Cash profit A${ActualProfitCents / 100.0:0.00} · After labour A${ActualProfitAfterLabourCents / 100.0:0.00} ({Timezone})"
        + (AgeBands is null ? "" : $" · Age 0–30:{AgeBands.GetValueOrDefault("0-30")} 31–60:{AgeBands.GetValueOrDefault("31-60")} 61–90:{AgeBands.GetValueOrDefault("61-90")} 90+:{AgeBands.GetValueOrDefault("90+")}");
}

public sealed class IntakeNoticesDto
{
    [JsonPropertyName("notices")] public List<IntakeNoticeDto> Notices { get; set; } = new();
}

public sealed class IntakeNoticeDto
{
    [JsonPropertyName("key")] public string Key { get; set; } = "";
    [JsonPropertyName("title")] public string Title { get; set; } = "";
    [JsonPropertyName("body")] public string Body { get; set; } = "";
    [JsonPropertyName("prescribed")] public bool Prescribed { get; set; }
}

public sealed class WarrantyInfoDto
{
    [JsonPropertyName("warrantyDays")] public int WarrantyDays { get; set; }
    [JsonPropertyName("startsOn")] public string? StartsOn { get; set; }
    [JsonPropertyName("endsOn")] public string? EndsOn { get; set; }
    [JsonPropertyName("daysLeft")] public int? DaysLeft { get; set; }
    [JsonPropertyName("active")] public bool Active { get; set; }
    [JsonPropertyName("fitted")] public List<WarrantyFittedDto> Fitted { get; set; } = new();
    [JsonPropertyName("claims")] public List<WarrantyClaimDto> Claims { get; set; } = new();
}

public sealed class WarrantyFittedDto
{
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("sku")] public string Sku { get; set; } = "";
    [JsonPropertyName("qty")] public int Qty { get; set; }
}

public sealed class WarrantyClaimDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("issue")] public string Issue { get; set; } = "";
    [JsonPropertyName("createdAt")] public string CreatedAt { get; set; } = "";
}

public sealed class CashUpCountDto
{
    [JsonPropertyName("day")] public string Day { get; set; } = "";
    [JsonPropertyName("totalCents")] public long TotalCents { get; set; }
    [JsonPropertyName("expectedCashCents")] public long ExpectedCashCents { get; set; }
    [JsonPropertyName("expectedCardCents")] public long ExpectedCardCents { get; set; }
    [JsonPropertyName("countedCashCents")] public long CountedCashCents { get; set; }
    [JsonPropertyName("countedCardCents")] public long CountedCardCents { get; set; }
    [JsonPropertyName("varianceCashCents")] public long VarianceCashCents { get; set; }
    [JsonPropertyName("varianceCardCents")] public long VarianceCardCents { get; set; }
    [JsonPropertyName("varianceLabel")] public string VarianceLabel { get; set; } = "";
    [JsonPropertyName("jobsClosed")] public int JobsClosed { get; set; }
}

public sealed class LostFoundDto
{
    [JsonPropertyName("trays")] public List<LostFoundTrayDto> Trays { get; set; } = new();
    [JsonPropertyName("notes")] public List<LostFoundNoteDto> Notes { get; set; } = new();
}

public sealed class LostFoundTrayDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("number")] public string Number { get; set; } = "";
    [JsonPropertyName("tray")] public string Tray { get; set; } = "";
    [JsonPropertyName("customerName")] public string CustomerName { get; set; } = "";
    [JsonPropertyName("device")] public string Device { get; set; } = "";
    [JsonPropertyName("status")] public string Status { get; set; } = "";

    public string DisplayLine => $"Tray {Tray} · {Number} · {CustomerName} · {Device} · {Status}";
}

public sealed class LostFoundNoteDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("body")] public string Body { get; set; } = "";
    [JsonPropertyName("at")] public string At { get; set; } = "";
}

public sealed class CustomerHistoryDto
{
    [JsonPropertyName("customer")] public CustomerDto Customer { get; set; } = new();
    [JsonPropertyName("jobs")] public List<CustomerHistoryJobDto> Jobs { get; set; } = new();
}

public sealed class CustomerHistoryJobDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("number")] public string Number { get; set; } = "";
    [JsonPropertyName("status")] public string Status { get; set; } = "";
    [JsonPropertyName("device")] public string Device { get; set; } = "";
    [JsonPropertyName("fault")] public string Fault { get; set; } = "";

    public string DisplayLine => $"{Number} · {Device} · {Status} · {Fault}";
}

public sealed class PromiseNudgesDto
{
    [JsonPropertyName("day")] public string Day { get; set; } = "";
    [JsonPropertyName("jobs")] public List<HomeJobDto> Jobs { get; set; } = new();
}

public sealed class ExpressLanesDto
{
    [JsonPropertyName("lanes")] public List<ExpressLaneDto> Lanes { get; set; } = new();
}

public sealed class ExpressLaneDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("label")] public string Label { get; set; } = "";
    [JsonPropertyName("fault")] public string Fault { get; set; } = "";
    [JsonPropertyName("checklistKey")] public string ChecklistKey { get; set; } = "";
    [JsonPropertyName("templateFault")] public string TemplateFault { get; set; } = "";
    [JsonPropertyName("tests")] public List<string> Tests { get; set; } = new();
}

public sealed class PartsEtaBoardDto
{
    [JsonPropertyName("day")] public string Day { get; set; } = "";
    [JsonPropertyName("orders")] public List<PartsEtaOrderDto> Orders { get; set; } = new();
    [JsonPropertyName("jobEtas")] public List<PartsEtaJobDto> JobEtas { get; set; } = new();
}

public sealed class PartsEtaOrderDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("partName")] public string PartName { get; set; } = "";
    [JsonPropertyName("sku")] public string Sku { get; set; } = "";
    [JsonPropertyName("supplier")] public string Supplier { get; set; } = "";
    [JsonPropertyName("qty")] public int Qty { get; set; }
    [JsonPropertyName("qtyReceived")] public int QtyReceived { get; set; }
    [JsonPropertyName("eta")] public string? Eta { get; set; }
    [JsonPropertyName("status")] public string Status { get; set; } = "";
    [JsonPropertyName("jobId")] public string? JobId { get; set; }
    [JsonPropertyName("jobNumber")] public string? JobNumber { get; set; }
    [JsonPropertyName("customerName")] public string? CustomerName { get; set; }
    [JsonPropertyName("device")] public string? Device { get; set; }
    [JsonPropertyName("overdue")] public bool Overdue { get; set; }

    public string DisplayLine =>
        $"{PartName} · {Sku} · ETA {Eta ?? "—"} · {Status}" +
        (string.IsNullOrWhiteSpace(JobNumber) ? "" : $" · {JobNumber}") +
        (Overdue ? " · OVERDUE" : "");
}

public sealed class PartsEtaJobDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("number")] public string Number { get; set; } = "";
    [JsonPropertyName("partsEta")] public string PartsEta { get; set; } = "";
    [JsonPropertyName("note")] public string Note { get; set; } = "";
    [JsonPropertyName("customerName")] public string CustomerName { get; set; } = "";
    [JsonPropertyName("device")] public string Device { get; set; } = "";
    [JsonPropertyName("overdue")] public bool Overdue { get; set; }

    public string DisplayLine =>
        $"{Number} · {CustomerName} · {Device} · parts {PartsEta}" + (Overdue ? " · OVERDUE" : "");
}

public sealed class HandoffsDto
{
    [JsonPropertyName("notes")] public List<HandoffNoteDto> Notes { get; set; } = new();
}

public sealed class HandoffNoteDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("body")] public string Body { get; set; } = "";
    [JsonPropertyName("jobId")] public string? JobId { get; set; }
    [JsonPropertyName("jobNumber")] public string? JobNumber { get; set; }
    [JsonPropertyName("fromName")] public string FromName { get; set; } = "";
    [JsonPropertyName("createdAt")] public string CreatedAt { get; set; } = "";
    [JsonPropertyName("ackAt")] public string? AckAt { get; set; }
    [JsonPropertyName("ackName")] public string? AckName { get; set; }

    public string DisplayLine =>
        string.IsNullOrWhiteSpace(JobNumber)
            ? $"{FromName}: {Body}"
            : $"{FromName} · {JobNumber}: {Body}";
}

public sealed class UncollectedLadderDto
{
    [JsonPropertyName("day")] public string Day { get; set; } = "";
    [JsonPropertyName("steps")] public List<UncollectedStepDto> Steps { get; set; } = new();
}

public sealed class UncollectedStepDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("jobId")] public string JobId { get; set; } = "";
    [JsonPropertyName("number")] public string Number { get; set; } = "";
    [JsonPropertyName("dayOffset")] public int DayOffset { get; set; }
    [JsonPropertyName("dueOn")] public string DueOn { get; set; } = "";
    [JsonPropertyName("sentAt")] public string? SentAt { get; set; }
    [JsonPropertyName("due")] public bool Due { get; set; }
    [JsonPropertyName("storageFeeEnabled")] public bool StorageFeeEnabled { get; set; }
    [JsonPropertyName("daysWaiting")] public int DaysWaiting { get; set; }
    [JsonPropertyName("customerName")] public string CustomerName { get; set; } = "";
    [JsonPropertyName("device")] public string Device { get; set; } = "";

    public string DisplayLine =>
        $"Day {DayOffset} · {Number} · {CustomerName} · {Device} · waiting {DaysWaiting}d" +
        (string.IsNullOrWhiteSpace(SentAt) ? (Due ? " · SEND NOW" : $" · due {DueOn}") : " · sent");
}

public sealed class CounterScriptsDto
{
    [JsonPropertyName("scripts")] public List<CounterScriptDto> Scripts { get; set; } = new();
}

public sealed class CounterScriptDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("title")] public string Title { get; set; } = "";
    [JsonPropertyName("body")] public string Body { get; set; } = "";
}

public sealed class PhotoCompareDto
{
    [JsonPropertyName("jobId")] public string JobId { get; set; } = "";
    [JsonPropertyName("number")] public string Number { get; set; } = "";
    [JsonPropertyName("intake")] public List<PhotoCompareItemDto> Intake { get; set; } = new();
    [JsonPropertyName("handover")] public List<PhotoCompareItemDto> Handover { get; set; } = new();
}

public sealed class PhotoCompareItemDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("kind")] public string Kind { get; set; } = "";
    [JsonPropertyName("filename")] public string Filename { get; set; } = "";
    [JsonPropertyName("url")] public string Url { get; set; } = "";

    public string DisplayLine => $"{Kind} · {Filename}";
}

public sealed class ReferralSourcesDto
{
    [JsonPropertyName("sources")] public List<string> Sources { get; set; } = new();
}

public sealed class ReferralReportDto
{
    [JsonPropertyName("from")] public string From { get; set; } = "";
    [JsonPropertyName("to")] public string To { get; set; } = "";
    [JsonPropertyName("total")] public int Total { get; set; }
    [JsonPropertyName("sources")] public List<ReferralSourceRowDto> Sources { get; set; } = new();
}

public sealed class ReferralSourceRowDto
{
    [JsonPropertyName("source")] public string Source { get; set; } = "";
    [JsonPropertyName("count")] public int Count { get; set; }
    [JsonPropertyName("pct")] public int Pct { get; set; }

    public string DisplayLine => $"{Source}: {Count} ({Pct}%)";
}

public sealed class ShopSitesDto
{
    [JsonPropertyName("shops")] public List<ShopSiteDto> Shops { get; set; } = new();
}

public sealed class ShopSiteDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("code")] public string Code { get; set; } = "";
    [JsonPropertyName("active")] public bool Active { get; set; } = true;
}

public sealed class DaySheetDto
{
    [JsonPropertyName("day")] public string Day { get; set; } = "";
    [JsonPropertyName("shops")] public List<DaySheetShopDto> Shops { get; set; } = new();
    [JsonPropertyName("totals")] public DaySheetTotalsDto Totals { get; set; } = new();
}

public sealed class DaySheetTotalsDto
{
    [JsonPropertyName("open")] public int Open { get; set; }
    [JsonPropertyName("ready")] public int Ready { get; set; }
    [JsonPropertyName("due")] public int Due { get; set; }
}

public sealed class DaySheetShopDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("code")] public string Code { get; set; } = "";
    [JsonPropertyName("openCount")] public int OpenCount { get; set; }
    [JsonPropertyName("readyCount")] public int ReadyCount { get; set; }
    [JsonPropertyName("dueCount")] public int DueCount { get; set; }

    public string DisplayLine => $"{Name} ({Code}): {OpenCount} open · {ReadyCount} ready · {DueCount} due";
}

public sealed class TradeInToPartDto
{
    [JsonPropertyName("partId")] public string PartId { get; set; } = "";
    [JsonPropertyName("sku")] public string Sku { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("costCents")] public long CostCents { get; set; }
}

public sealed class SmsHealthDto
{
    [JsonPropertyName("configured")] public bool Configured { get; set; }
    [JsonPropertyName("provider")] public string Provider { get; set; } = "";
    [JsonPropertyName("mode")] public string Mode { get; set; } = "";
    [JsonPropertyName("hint")] public string Hint { get; set; } = "";
    [JsonPropertyName("recentFailed")] public int RecentFailed { get; set; }
    [JsonPropertyName("recentSimulated")] public int RecentSimulated { get; set; }
    [JsonPropertyName("recent")] public List<SmsRecentDto> Recent { get; set; } = new();
}

public sealed class SmsRecentDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("template")] public string Template { get; set; } = "";
    [JsonPropertyName("status")] public string Status { get; set; } = "";
    [JsonPropertyName("statusLabel")] public string StatusLabel { get; set; } = "";
    [JsonPropertyName("to")] public string To { get; set; } = "";
    [JsonPropertyName("at")] public string At { get; set; } = "";
    [JsonPropertyName("preview")] public string Preview { get; set; } = "";

    public string DisplayLine
    {
        get
        {
            var when = At.Replace("T", " ");
            if (when.Length > 16) when = when[..16];
            return $"{when} · {Template} · {StatusLabel}";
        }
    }
}

public sealed class JobSmsDto
{
    [JsonPropertyName("messages")] public List<SmsRecentDto> Messages { get; set; } = new();
}

public sealed class PartsDigestDto
{
    [JsonPropertyName("day")] public string Day { get; set; } = "";
    [JsonPropertyName("count")] public int Count { get; set; }
    [JsonPropertyName("orders")] public List<PartsDigestOrderDto> Orders { get; set; } = new();
}

public sealed class PartsDigestOrderDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("displayLine")] public string DisplayLine { get; set; } = "";
    [JsonPropertyName("overdue")] public bool Overdue { get; set; }
}

public sealed class CommissionReportDto
{
    [JsonPropertyName("from")] public string From { get; set; } = "";
    [JsonPropertyName("to")] public string To { get; set; } = "";
    [JsonPropertyName("staff")] public List<CommissionStaffDto> Staff { get; set; } = new();
}

public sealed class CommissionStaffDto
{
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("jobs")] public int Jobs { get; set; }
    [JsonPropertyName("commissionCents")] public long CommissionCents { get; set; }
    [JsonPropertyName("displayLine")] public string DisplayLine { get; set; } = "";
}

public sealed class WeeklyReportDto
{
    [JsonPropertyName("from")] public string From { get; set; } = "";
    [JsonPropertyName("to")] public string To { get; set; } = "";
    [JsonPropertyName("totalLabel")] public string TotalLabel { get; set; } = "";
    [JsonPropertyName("summary")] public string Summary { get; set; } = "";
    [JsonPropertyName("brands")] public List<WeeklyBrandDto> Brands { get; set; } = new();
    [JsonPropertyName("faults")] public List<WeeklyFaultDto> Faults { get; set; } = new();
}

public sealed class WeeklyBrandDto
{
    [JsonPropertyName("displayLine")] public string DisplayLine { get; set; } = "";
}

public sealed class WeeklyFaultDto
{
    [JsonPropertyName("displayLine")] public string DisplayLine { get; set; } = "";
}

public sealed class CustomerPortalDto
{
    [JsonPropertyName("url")] public string Url { get; set; } = "";
    [JsonPropertyName("expiresAt")] public string ExpiresAt { get; set; } = "";
}

public sealed class CustomerDisplayDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("url")] public string Url { get; set; } = "";
    [JsonPropertyName("token")] public string Token { get; set; } = "";
    [JsonPropertyName("expiresAt")] public string ExpiresAt { get; set; } = "";
    [JsonPropertyName("ttlSeconds")] public int TtlSeconds { get; set; }
    [JsonPropertyName("qrDataUrl")] public string? QrDataUrl { get; set; }
}

public sealed class BackupListDto
{
    [JsonPropertyName("backups")] public List<BackupRowDto> Backups { get; set; } = new();
}

public sealed class BackupRowDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("displayLine")] public string DisplayLine { get; set; } = "";
}

public sealed class BackupScheduleDto
{
    [JsonPropertyName("enabled")] public bool Enabled { get; set; }
    [JsonPropertyName("everyHours")] public int EveryHours { get; set; }
    [JsonPropertyName("copyToPath")] public string CopyToPath { get; set; } = "";
    [JsonPropertyName("lastRunAt")] public string? LastRunAt { get; set; }
}

public sealed class PartRmasDto
{
    [JsonPropertyName("rmas")] public List<PartRmaDto> Rmas { get; set; } = new();
}

public sealed class PartRmaDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("displayLine")] public string DisplayLine { get; set; } = "";
    [JsonPropertyName("status")] public string Status { get; set; } = "";
}

public sealed class ShopStockDto
{
    [JsonPropertyName("shops")] public List<ShopStockRowDto> Shops { get; set; } = new();
}

public sealed class ShopStockRowDto
{
    [JsonPropertyName("displayLine")] public string DisplayLine { get; set; } = "";
}

public sealed class TourDto
{
    [JsonPropertyName("steps")] public List<TourStepDto> Steps { get; set; } = new();
}

public sealed class TourStepDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("title")] public string Title { get; set; } = "";
    [JsonPropertyName("body")] public string Body { get; set; } = "";
}

public sealed class DemoSeedDto
{
    [JsonPropertyName("ok")] public bool Ok { get; set; }
    [JsonPropertyName("message")] public string Message { get; set; } = "";
}

public sealed class QuoteStatsDto
{
    [JsonPropertyName("draft")] public QuoteStatBucketDto Draft { get; set; } = new();
    [JsonPropertyName("awaitingApproval")] public QuoteStatBucketDto AwaitingApproval { get; set; } = new();
    [JsonPropertyName("accepted")] public QuoteStatBucketDto Accepted { get; set; } = new();
    [JsonPropertyName("declined")] public QuoteStatBucketDto Declined { get; set; } = new();
    [JsonPropertyName("expired")] public QuoteStatBucketDto Expired { get; set; } = new();
    [JsonPropertyName("outstandingValueCents")] public long OutstandingValueCents { get; set; }
    [JsonPropertyName("acceptanceRate")] public double AcceptanceRate { get; set; }
}

public sealed class QuoteStatBucketDto
{
    [JsonPropertyName("count")] public int Count { get; set; }
    [JsonPropertyName("valueCents")] public long ValueCents { get; set; }
}

public sealed class RepairCatalogueDto
{
    [JsonPropertyName("services")] public List<RepairServiceDto> Services { get; set; } = new();
    [JsonPropertyName("qualities")] public List<PartQualityDto> Qualities { get; set; } = new();
    [JsonPropertyName("labourOverrides")] public List<LabourOverrideDto> LabourOverrides { get; set; } = new();
    [JsonPropertyName("defaultMarkupBps")] public int DefaultMarkupBps { get; set; } = 1000;
    [JsonPropertyName("quoteValidityDays")] public int QuoteValidityDays { get; set; } = 14;
}

public sealed class RepairServiceDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("description")] public string Description { get; set; } = "";
    [JsonPropertyName("deviceCategories")] public List<string> DeviceCategories { get; set; } = new();
    [JsonPropertyName("labourCents")] public long LabourCents { get; set; }
    [JsonPropertyName("estimatedMinutes")] public int EstimatedMinutes { get; set; }
    [JsonPropertyName("warrantyDays")] public int WarrantyDays { get; set; }
    [JsonPropertyName("enabled")] public bool Enabled { get; set; } = true;
    [JsonPropertyName("sortOrder")] public int SortOrder { get; set; }
    [JsonPropertyName("requiresAssessment")] public bool RequiresAssessment { get; set; }
    [JsonPropertyName("publicQuote")] public bool PublicQuote { get; set; } = true;

    public string DisplayLine =>
        $"{Name} · {Services.Money.Aud(LabourCents)} · {EstimatedMinutes} min"
        + (Enabled ? "" : " · disabled");
}

public sealed class PartQualityDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("code")] public string Code { get; set; } = "";
    [JsonPropertyName("description")] public string Description { get; set; } = "";
    [JsonPropertyName("warrantyDays")] public int WarrantyDays { get; set; }
    [JsonPropertyName("recommended")] public bool Recommended { get; set; }
    [JsonPropertyName("enabled")] public bool Enabled { get; set; } = true;
    [JsonPropertyName("sortOrder")] public int SortOrder { get; set; }
    [JsonPropertyName("applicableParts")] public List<string> ApplicableParts { get; set; } = new();

    public string DisplayLine =>
        Recommended ? $"{Name} ({Code}) · recommended" : $"{Name} ({Code})";
}

public sealed class LabourOverrideDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("serviceId")] public string ServiceId { get; set; } = "";
    [JsonPropertyName("brand")] public string Brand { get; set; } = "";
    [JsonPropertyName("model")] public string Model { get; set; } = "";
    [JsonPropertyName("labourCents")] public long LabourCents { get; set; }

    public string DisplayLine =>
        $"{Brand} {Model} · {Services.Money.Aud(LabourCents)}".Trim();
}

public sealed class QuickQuoteResultDto
{
    [JsonPropertyName("brand")] public string Brand { get; set; } = "";
    [JsonPropertyName("model")] public string Model { get; set; } = "";
    [JsonPropertyName("serviceId")] public string ServiceId { get; set; } = "";
    [JsonPropertyName("serviceName")] public string ServiceName { get; set; } = "";
    [JsonPropertyName("labourRule")] public string LabourRule { get; set; } = "";
    [JsonPropertyName("estimatedMinutes")] public int EstimatedMinutes { get; set; }
    [JsonPropertyName("quality")] public PartQualityDto? Quality { get; set; }
    [JsonPropertyName("part")] public QuickQuotePartDto? Part { get; set; }
    [JsonPropertyName("stockAvailable")] public int StockAvailable { get; set; }
    [JsonPropertyName("priceSource")] public string PriceSource { get; set; } = "";
    [JsonPropertyName("pricing")] public QuotePreviewDto Pricing { get; set; } = new();
    [JsonPropertyName("alternatives")] public List<QuickQuoteAltDto> Alternatives { get; set; } = new();
}

public sealed class QuickQuotePartDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("sku")] public string Sku { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("grade")] public string Grade { get; set; } = "";
    [JsonPropertyName("bin")] public string Bin { get; set; } = "";
}

public sealed class QuickQuoteAltDto
{
    [JsonPropertyName("qualityId")] public string QualityId { get; set; } = "";
    [JsonPropertyName("qualityName")] public string QualityName { get; set; } = "";
    [JsonPropertyName("description")] public string Description { get; set; } = "";
    [JsonPropertyName("recommended")] public bool Recommended { get; set; }
    [JsonPropertyName("partId")] public string? PartId { get; set; }
    [JsonPropertyName("partName")] public string? PartName { get; set; }
    [JsonPropertyName("stockAvailable")] public int StockAvailable { get; set; }
    [JsonPropertyName("totalCents")] public long TotalCents { get; set; }
    [JsonPropertyName("partSellCents")] public long PartSellCents { get; set; }
    [JsonPropertyName("labourCents")] public long LabourCents { get; set; }

    public string DisplayLine =>
        Recommended
            ? $"{QualityName} · {Services.Money.Aud(TotalCents)} · recommended"
            : $"{QualityName} · {Services.Money.Aud(TotalCents)}";
}

public sealed class QuotePreviewDto
{
    [JsonPropertyName("partCostCents")] public long PartCostCents { get; set; }
    [JsonPropertyName("partMarkupBps")] public int PartMarkupBps { get; set; }
    [JsonPropertyName("partSellCents")] public long PartSellCents { get; set; }
    [JsonPropertyName("labourCents")] public long LabourCents { get; set; }
    [JsonPropertyName("discountCents")] public long DiscountCents { get; set; }
    [JsonPropertyName("depositCents")] public long DepositCents { get; set; }
    [JsonPropertyName("diagnosticCreditCents")] public long DiagnosticCreditCents { get; set; }
    [JsonPropertyName("subtotalCents")] public long SubtotalCents { get; set; }
    [JsonPropertyName("gstCents")] public long GstCents { get; set; }
    [JsonPropertyName("totalCents")] public long TotalCents { get; set; }
    [JsonPropertyName("balanceCents")] public long BalanceCents { get; set; }
    [JsonPropertyName("grossProfitCents")] public long GrossProfitCents { get; set; }
    [JsonPropertyName("gstRegistered")] public bool GstRegistered { get; set; }
    [JsonPropertyName("pricesIncludeGst")] public bool PricesIncludeGst { get; set; }
}

public sealed class QuoteOptionsDto
{
    [JsonPropertyName("options")] public List<QuoteOptionDto> Options { get; set; } = new();
}

public sealed class QuoteOptionDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("quoteId")] public string QuoteId { get; set; } = "";
    [JsonPropertyName("label")] public string Label { get; set; } = "";
    [JsonPropertyName("description")] public string Description { get; set; } = "";
    [JsonPropertyName("qualityName")] public string QualityName { get; set; } = "";
    [JsonPropertyName("recommended")] public bool Recommended { get; set; }
    [JsonPropertyName("selected")] public bool Selected { get; set; }
    [JsonPropertyName("partSellCents")] public long PartSellCents { get; set; }
    [JsonPropertyName("labourCents")] public long LabourCents { get; set; }
    [JsonPropertyName("totalCents")] public long TotalCents { get; set; }
    [JsonPropertyName("estimatedMinutes")] public int EstimatedMinutes { get; set; }
    [JsonPropertyName("partId")] public string? PartId { get; set; }

    public string DisplayLine =>
        $"{(Selected ? "● " : "○ ")}{Label} · {Services.Money.Aud(TotalCents)}"
        + (Recommended ? " · recommended" : "");
}

public sealed class QuotePaymentSummaryDto
{
    [JsonPropertyName("quoteStatus")] public string QuoteStatus { get; set; } = "";
    [JsonPropertyName("quoteTotalCents")] public long QuoteTotalCents { get; set; }
    [JsonPropertyName("balanceCents")] public long BalanceCents { get; set; }
    [JsonPropertyName("repairDueCents")] public long RepairDueCents { get; set; }
    [JsonPropertyName("diagnosticDueCents")] public long DiagnosticDueCents { get; set; }
    [JsonPropertyName("creditCents")] public long CreditCents { get; set; }
    [JsonPropertyName("suggestedDepositCents")] public long SuggestedDepositCents { get; set; }
    [JsonPropertyName("invoiceId")] public string? InvoiceId { get; set; }
}

public sealed class QuoteDocumentSettingsDto
{
    [JsonPropertyName("validityDays")] public int ValidityDays { get; set; } = 14;
    [JsonPropertyName("showPartQuality")] public bool ShowPartQuality { get; set; } = true;
    [JsonPropertyName("showDuration")] public bool ShowDuration { get; set; } = true;
    [JsonPropertyName("showItemised")] public bool ShowItemised { get; set; } = true;
    [JsonPropertyName("accentColor")] public string AccentColor { get; set; } = "#E87A2E";
    [JsonPropertyName("footerText")] public string FooterText { get; set; } = "";
    [JsonPropertyName("warrantyText")] public string WarrantyText { get; set; } = "";
    [JsonPropertyName("termsText")] public string TermsText { get; set; } = "";
    [JsonPropertyName("requireSignature")] public bool RequireSignature { get; set; }
}

public sealed class QuoteAnalyticsDto
{
    [JsonPropertyName("from")] public string From { get; set; } = "";
    [JsonPropertyName("to")] public string To { get; set; } = "";
    [JsonPropertyName("totalIssued")] public int TotalIssued { get; set; }
    [JsonPropertyName("totalQuotedValueCents")] public long TotalQuotedValueCents { get; set; }
    [JsonPropertyName("accepted")] public int Accepted { get; set; }
    [JsonPropertyName("declined")] public int Declined { get; set; }
    [JsonPropertyName("conversionRate")] public double ConversionRate { get; set; }
    [JsonPropertyName("acceptedValueCents")] public long AcceptedValueCents { get; set; }
    [JsonPropertyName("averageQuoteCents")] public long AverageQuoteCents { get; set; }
    [JsonPropertyName("outstandingValueCents")] public long OutstandingValueCents { get; set; }
    [JsonPropertyName("topRepairs")] public List<NamedCountDto> TopRepairs { get; set; } = new();
    [JsonPropertyName("topDevices")] public List<NamedCountDto> TopDevices { get; set; } = new();
}

public sealed class NamedCountDto
{
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("count")] public int Count { get; set; }
    public string DisplayLine => $"{Name} · {Count}";
}

public sealed class PrintHistoryDto
{
    [JsonPropertyName("items")] public List<PrintHistoryItemDto> Items { get; set; } = new();
}

public sealed class PrintHistoryItemDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("kind")] public string Kind { get; set; } = "";
    [JsonPropertyName("label")] public string Label { get; set; } = "";
    [JsonPropertyName("status")] public string Status { get; set; } = "";
    [JsonPropertyName("createdAt")] public string CreatedAt { get; set; } = "";
    [JsonPropertyName("actorName")] public string? ActorName { get; set; }
    [JsonPropertyName("lastError")] public string? LastError { get; set; }

    public string DisplayLine =>
        $"{CreatedAt} · {Label} · {Status}"
        + (string.IsNullOrWhiteSpace(ActorName) ? "" : $" · {ActorName}")
        + (string.IsNullOrWhiteSpace(LastError) ? "" : $" · {LastError}");
}

public sealed class RepairBundlesDto
{
    [JsonPropertyName("bundles")] public List<RepairBundleDto> Bundles { get; set; } = new();
}

public sealed class RepairBundleDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("description")] public string Description { get; set; } = "";
    [JsonPropertyName("discountCents")] public long DiscountCents { get; set; }
    [JsonPropertyName("enabled")] public bool Enabled { get; set; } = true;

    public string DisplayLine =>
        $"{Name} · save {Services.Money.Aud(DiscountCents)}" + (Enabled ? "" : " · off");
}

public sealed class EmailTemplatesDto
{
    [JsonPropertyName("quote")] public string Quote { get; set; } = "";
    [JsonPropertyName("revision")] public string Revision { get; set; } = "";
    [JsonPropertyName("expiry")] public string Expiry { get; set; } = "";
    [JsonPropertyName("deposit")] public string Deposit { get; set; } = "";
    [JsonPropertyName("accepted")] public string Accepted { get; set; } = "";
}

public sealed class TrayAuditStartDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("expectedCount")] public int ExpectedCount { get; set; }
}

public sealed class TrayAuditLatestDto
{
    [JsonPropertyName("audit")] public TrayAuditInfoDto? Audit { get; set; }
}

public sealed class TrayAuditInfoDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("open")] public bool Open { get; set; }
    [JsonPropertyName("expectedCount")] public int ExpectedCount { get; set; }
    [JsonPropertyName("foundCount")] public int FoundCount { get; set; }
    [JsonPropertyName("missingCount")] public int MissingCount { get; set; }
}

public sealed class TrayAuditResultDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("summaryLine")] public string SummaryLine { get; set; } = "";
    [JsonPropertyName("missingCount")] public int MissingCount { get; set; }
    [JsonPropertyName("missing")] public List<TrayAuditMissingDto> Missing { get; set; } = new();
}

public sealed class TrayAuditMissingDto
{
    [JsonPropertyName("jobId")] public string JobId { get; set; } = "";
    [JsonPropertyName("number")] public string Number { get; set; } = "";
    [JsonPropertyName("tray")] public string Tray { get; set; } = "";
    [JsonPropertyName("device")] public string Device { get; set; } = "";
    public string DisplayLine => $"{Number} · tray {Tray} · {Device}";
}

public sealed class CustomerLoyaltyDto
{
    [JsonPropertyName("customerId")] public string CustomerId { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("loyaltyPoints")] public int LoyaltyPoints { get; set; }
    [JsonPropertyName("storeCreditCents")] public long StoreCreditCents { get; set; }
}

public sealed class RosterDto
{
    [JsonPropertyName("day")] public string Day { get; set; } = "";
    [JsonPropertyName("staff")] public List<RosterStaffDto> Staff { get; set; } = new();
}

public sealed class RosterStaffDto
{
    [JsonPropertyName("userId")] public string UserId { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("role")] public string Role { get; set; } = "";
    [JsonPropertyName("station")] public string Station { get; set; } = "";
    [JsonPropertyName("note")] public string Note { get; set; } = "";
    public string DisplayLine => $"{Name} · {Station} · {Role}";
}

public sealed class MarketplaceDraftDto
{
    [JsonPropertyName("channel")] public string Channel { get; set; } = "";
    [JsonPropertyName("title")] public string Title { get; set; } = "";
    [JsonPropertyName("priceLabel")] public string PriceLabel { get; set; } = "";
    [JsonPropertyName("body")] public string Body { get; set; } = "";
}

public sealed class BuybackGradesDto
{
    [JsonPropertyName("grades")] public List<BuybackGradeDto> Grades { get; set; } = new();
}

public sealed class BuybackGradeDto
{
    [JsonPropertyName("grade")] public string Grade { get; set; } = "";
    [JsonPropertyName("label")] public string Label { get; set; } = "";
    [JsonPropertyName("payoutBps")] public int PayoutBps { get; set; }
    [JsonPropertyName("notes")] public string Notes { get; set; } = "";
    public string DisplayLine => $"{Label} · {(PayoutBps / 100.0):0.#}% of guide · {Notes}";
}

public sealed class BuybackQuoteDto
{
    [JsonPropertyName("grade")] public string Grade { get; set; } = "";
    [JsonPropertyName("gradeLabel")] public string GradeLabel { get; set; } = "";
    [JsonPropertyName("guideCents")] public long GuideCents { get; set; }
    [JsonPropertyName("payoutCents")] public long PayoutCents { get; set; }
    [JsonPropertyName("payoutLabel")] public string PayoutLabel { get; set; } = "";
    [JsonPropertyName("tradeInId")] public string? TradeInId { get; set; }
}

public sealed class GlobalSearchDto
{
    [JsonPropertyName("q")] public string Q { get; set; } = "";
    [JsonPropertyName("customers")] public List<GlobalSearchHitDto> Customers { get; set; } = new();
    [JsonPropertyName("jobs")] public List<GlobalSearchHitDto> Jobs { get; set; } = new();
    [JsonPropertyName("quotes")] public List<GlobalSearchHitDto> Quotes { get; set; } = new();
    [JsonPropertyName("parts")] public List<GlobalSearchHitDto> Parts { get; set; } = new();
}

public sealed class GlobalSearchHitDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("kind")] public string Kind { get; set; } = "";
    [JsonPropertyName("title")] public string Title { get; set; } = "";
    [JsonPropertyName("subtitle")] public string Subtitle { get; set; } = "";
    [JsonPropertyName("href")] public string Href { get; set; } = "";

    public string KindLabel => Kind switch
    {
        "customer" => "Customer",
        "job" => "Job",
        "quote" => "Quote",
        "part" => "Part",
        _ => Kind,
    };

    public string DisplayLine => $"{KindLabel} · {Title}";
}

public sealed class CashRegisterSettingsDto
{
    [JsonPropertyName("required")] public bool Required { get; set; }
}

public sealed class CashSessionResponseDto
{
    [JsonPropertyName("session")] public CashSessionDto? Session { get; set; }
}

public sealed class CashSessionDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("locationId")] public string? LocationId { get; set; }
    [JsonPropertyName("openedBy")] public string OpenedBy { get; set; } = "";
    [JsonPropertyName("openedAt")] public string OpenedAt { get; set; } = "";
    [JsonPropertyName("openingFloatCents")] public long OpeningFloatCents { get; set; }
    [JsonPropertyName("closedBy")] public string? ClosedBy { get; set; }
    [JsonPropertyName("closedAt")] public string? ClosedAt { get; set; }
    [JsonPropertyName("countedCents")] public long? CountedCents { get; set; }
    [JsonPropertyName("expectedCents")] public long? ExpectedCents { get; set; }
    [JsonPropertyName("varianceCents")] public long? VarianceCents { get; set; }
    [JsonPropertyName("status")] public string Status { get; set; } = "closed";
    [JsonPropertyName("notes")] public string Notes { get; set; } = "";

    public bool IsOpen => string.Equals(Status, "open", StringComparison.OrdinalIgnoreCase);

    public string StatusLine =>
        IsOpen
            ? $"Till open · float A${OpeningFloatCents / 100m:0.00} · since {OpenedAt}"
            : "No open cash session.";

    public string VarianceLine
    {
        get
        {
            if (VarianceCents is null || ExpectedCents is null || CountedCents is null)
                return "";
            var sign = VarianceCents.Value >= 0 ? "+" : "-";
            var abs = Math.Abs(VarianceCents.Value) / 100m;
            return $"Expected A${ExpectedCents.Value / 100m:0.00} · counted A${CountedCents.Value / 100m:0.00} · variance {sign}A${abs:0.00}";
        }
    }
}

public sealed class CashMoveResultDto
{
    [JsonPropertyName("ok")] public bool Ok { get; set; }
    [JsonPropertyName("sessionId")] public string SessionId { get; set; } = "";
}

public sealed class ApprovalsListDto
{
    [JsonPropertyName("approvals")] public List<ApprovalRequestDto> Approvals { get; set; } = new();
}

public sealed class ApprovalRequestDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("kind")] public string Kind { get; set; } = "";
    [JsonPropertyName("requesterId")] public string RequesterId { get; set; } = "";
    [JsonPropertyName("recordType")] public string RecordType { get; set; } = "";
    [JsonPropertyName("recordId")] public string RecordId { get; set; } = "";
    [JsonPropertyName("reason")] public string Reason { get; set; } = "";
    [JsonPropertyName("impactCents")] public long? ImpactCents { get; set; }
    [JsonPropertyName("expiresAt")] public string ExpiresAt { get; set; } = "";
    [JsonPropertyName("createdAt")] public string CreatedAt { get; set; } = "";

    public string DisplayLine
    {
        get
        {
            var impact = ImpactCents is null ? "" : $" · {Services.Money.Aud(ImpactCents.Value)}";
            var reason = string.IsNullOrWhiteSpace(Reason) ? "" : $" · {Reason}";
            return $"{Kind} · {RecordType}/{RecordId}{impact}{reason}";
        }
    }
}

public sealed class ApprovalDecisionDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("status")] public string Status { get; set; } = "";
}

public sealed class ProfitReportDto
{
    [JsonPropertyName("revenueCents")] public long RevenueCents { get; set; }
    [JsonPropertyName("partCostCents")] public long PartCostCents { get; set; }
    [JsonPropertyName("grossProfitCents")] public long GrossProfitCents { get; set; }
    [JsonPropertyName("estimatedSeconds")] public long EstimatedSeconds { get; set; }
    [JsonPropertyName("actualSeconds")] public long ActualSeconds { get; set; }
    [JsonPropertyName("jobs")] public List<ProfitJobRowDto> Jobs { get; set; } = new();
    [JsonPropertyName("labourTreatment")] public string LabourTreatment { get; set; } = "";

    public string SummaryLine =>
        $"Revenue {Services.Money.Aud(RevenueCents)} · parts cost {Services.Money.Aud(PartCostCents)} · gross {Services.Money.Aud(GrossProfitCents)} · {Jobs.Count} job(s)";
}

public sealed class ProfitJobRowDto
{
    [JsonPropertyName("jobNumber")] public string JobNumber { get; set; } = "";
    [JsonPropertyName("revenueCents")] public long RevenueCents { get; set; }
    [JsonPropertyName("partCostCents")] public long PartCostCents { get; set; }
    [JsonPropertyName("grossProfitCents")] public long GrossProfitCents { get; set; }
    [JsonPropertyName("estimatedSeconds")] public long EstimatedSeconds { get; set; }
    [JsonPropertyName("actualSeconds")] public long ActualSeconds { get; set; }

    public string DisplayLine =>
        $"{JobNumber} · {Services.Money.Aud(GrossProfitCents)} gross · bench {ActualSeconds / 60}m";
}

public sealed class TrainingModeDto
{
    [JsonPropertyName("enabled")] public bool Enabled { get; set; }
    [JsonPropertyName("bannerText")] public string BannerText { get; set; } = "";
    [JsonPropertyName("allowLivePayments")] public bool AllowLivePayments { get; set; }
    [JsonPropertyName("allowLiveSms")] public bool AllowLiveSms { get; set; }
    [JsonPropertyName("allowLiveEmail")] public bool AllowLiveEmail { get; set; }
}

public sealed class BreakEvenAssumptionsDto
{
    [JsonPropertyName("monthlyFixedCostsCents")] public long MonthlyFixedCostsCents { get; set; }
    [JsonPropertyName("desiredPersonalIncomeCents")] public long DesiredPersonalIncomeCents { get; set; }
    [JsonPropertyName("averageRepairSellCents")] public long AverageRepairSellCents { get; set; }
    [JsonPropertyName("averagePartsCostCents")] public long AveragePartsCostCents { get; set; }
    [JsonPropertyName("averageVariableCostCents")] public long AverageVariableCostCents { get; set; }
    [JsonPropertyName("desiredContributionPerRepairCents")] public long DesiredContributionPerRepairCents { get; set; }
    [JsonPropertyName("monthlyRevenueTargetCents")] public long MonthlyRevenueTargetCents { get; set; }
    [JsonPropertyName("monthlyRepairVolumeTarget")] public int MonthlyRepairVolumeTarget { get; set; }
    [JsonPropertyName("scenario")] public string Scenario { get; set; } = "home_workshop";
}

public sealed class BreakEvenCalculationDto
{
    [JsonPropertyName("estimateLabel")] public string EstimateLabel { get; set; } = "";
    [JsonPropertyName("monthlyFixedPlusIncomeCents")] public long MonthlyFixedPlusIncomeCents { get; set; }
    [JsonPropertyName("contributionPerRepairCents")] public long ContributionPerRepairCents { get; set; }
    [JsonPropertyName("monthlyBreakEvenRevenueCents")] public long MonthlyBreakEvenRevenueCents { get; set; }
    [JsonPropertyName("weeklyBreakEvenRevenueCents")] public long WeeklyBreakEvenRevenueCents { get; set; }
    [JsonPropertyName("repairsNeededPerMonth")] public int? RepairsNeededPerMonth { get; set; }
    [JsonPropertyName("monthlyRevenueTargetCents")] public long MonthlyRevenueTargetCents { get; set; }
    [JsonPropertyName("monthlyRepairVolumeTarget")] public int MonthlyRepairVolumeTarget { get; set; }
    [JsonPropertyName("scenario")] public string Scenario { get; set; } = "home_workshop";
}

public sealed class BreakEvenLiveDto
{
    [JsonPropertyName("monthRevenueCents")] public long MonthRevenueCents { get; set; }
    [JsonPropertyName("progressToBreakEven")] public double? ProgressToBreakEven { get; set; }
    [JsonPropertyName("note")] public string Note { get; set; } = "";
}

public sealed class BreakEvenDashboardDto
{
    [JsonPropertyName("assumptions")] public BreakEvenAssumptionsDto Assumptions { get; set; } = new();
    [JsonPropertyName("calculation")] public BreakEvenCalculationDto Calculation { get; set; } = new();
    [JsonPropertyName("live")] public BreakEvenLiveDto Live { get; set; } = new();
}

public sealed class BreakEvenSaveResultDto
{
    [JsonPropertyName("assumptions")] public BreakEvenAssumptionsDto Assumptions { get; set; } = new();
    [JsonPropertyName("calculation")] public BreakEvenCalculationDto Calculation { get; set; } = new();
}

public sealed class RetentionPolicyDto
{
    [JsonPropertyName("customerInactiveYears")] public int CustomerInactiveYears { get; set; }
    [JsonPropertyName("devicePhotosDaysAfterHandover")] public int DevicePhotosDaysAfterHandover { get; set; }
    [JsonPropertyName("removeDevicePasscodesDaysAfterHandover")] public int RemoveDevicePasscodesDaysAfterHandover { get; set; }
    [JsonPropertyName("softDeleteCustomers")] public bool SoftDeleteCustomers { get; set; }
    [JsonPropertyName("note")] public string Note { get; set; } = "";
}

public sealed class WebsiteIntegrationSettingsDto
{
    [JsonPropertyName("enabled")] public bool Enabled { get; set; }
    [JsonPropertyName("publishEstimates")] public bool PublishEstimates { get; set; }
    [JsonPropertyName("publishBuybackEstimates")] public bool PublishBuybackEstimates { get; set; }
    [JsonPropertyName("publishBookings")] public bool PublishBookings { get; set; }
    [JsonPropertyName("publishContact")] public bool PublishContact { get; set; }
    [JsonPropertyName("publishRefurbListings")] public bool PublishRefurbListings { get; set; }
    [JsonPropertyName("tokenHint")] public string TokenHint { get; set; } = "";
    [JsonPropertyName("webhookUrl")] public string WebhookUrl { get; set; } = "";
    [JsonPropertyName("webhookSecretHint")] public string WebhookSecretHint { get; set; } = "";
}

public sealed class WebsiteIntegrationSaveResultDto
{
    [JsonPropertyName("settings")] public WebsiteIntegrationSettingsDto Settings { get; set; } = new();
    [JsonPropertyName("plainToken")] public string? PlainToken { get; set; }
    [JsonPropertyName("plainWebhookSecret")] public string? PlainWebhookSecret { get; set; }
}
