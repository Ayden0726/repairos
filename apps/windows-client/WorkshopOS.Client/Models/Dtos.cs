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

public sealed class UserDto
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("email")] public string Email { get; set; } = "";
    [JsonPropertyName("role")] public string Role { get; set; } = "";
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
