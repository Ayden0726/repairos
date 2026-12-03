namespace WorkshopOS.Client.Services;

/// <summary>Human labels for job statuses / priorities (kept in sync with packages/domain).</summary>
public static class TicketLabels
{
    /// <summary>Kanban columns for the Repairs board (status key null = appointments).</summary>
    public static readonly (string Key, string Title, string? Status)[] BoardColumns =
    {
        ("booked", "Booked", null),
        ("received", "Received", "checked_in"),
        ("diagnosing", "Diagnosing", "diagnosing"),
        ("awaiting_approval", "Awaiting approval", "awaiting_approval"),
        ("awaiting_parts", "Awaiting parts", "awaiting_parts"),
        ("in_repair", "In repair", "in_repair"),
        ("qc", "QC", "testing"),
        ("ready", "Ready", "ready_for_pickup"),
        ("completed", "Completed", "collected"),
    };

    /// <summary>Mirrors packages/domain JOB_STATUS_TRANSITIONS — only these may call changeStatus.</summary>
    public static IReadOnlyList<string> AllowedManualStatuses(string? status) => status switch
    {
        "checked_in" => new[] { "diagnosing", "cancelled" },
        "diagnosing" => new[] { "awaiting_approval", "cancelled" },
        "awaiting_approval" => new[] { "diagnosing", "cancelled" },
        "awaiting_parts" => new[] { "in_repair", "cancelled" },
        "in_repair" => new[] { "testing", "awaiting_parts", "cancelled" },
        "testing" => new[] { "in_repair", "cancelled" },
        "ready_for_pickup" => new[] { "cancelled" },
        "collected" => Array.Empty<string>(),
        "cancelled" => Array.Empty<string>(),
        _ => Array.Empty<string>(),
    };

    /// <summary>Why a column cannot be reached by changeStatus (payments / QC / handover).</summary>
    public static string? BoardGateHint(string? status) => status switch
    {
        "awaiting_approval" => "Customer approval is via quote approve — board moves cannot skip it into repair.",
        "testing" => "Ready requires post-repair QC checks on the ticket (not a board status move).",
        "ready_for_pickup" => "Completed requires handover and balance on the ticket (not changeStatus).",
        "collected" => "Completed is set by handover after payment — open the ticket.",
        _ => null,
    };

    public static string Status(string? status) => status switch
    {
        "checked_in" => "Checked in",
        "diagnosing" => "Diagnosing",
        "awaiting_approval" => "Awaiting approval",
        "awaiting_parts" => "Awaiting parts",
        "in_repair" => "In repair",
        "testing" => "Testing",
        "ready_for_pickup" => "Ready for pickup",
        "collected" => "Collected",
        "cancelled" => "Cancelled",
        _ => string.IsNullOrWhiteSpace(status) ? "Unknown" : status,
    };

    public static string BoardColumnTitle(string? status) => status switch
    {
        "checked_in" => "Received",
        "testing" => "QC",
        "ready_for_pickup" => "Ready",
        "collected" => "Completed",
        _ => Status(status),
    };

    public static string Priority(string? priority) => priority switch
    {
        "urgent" => "Urgent",
        "same_day" => "Same day",
        _ => "Normal",
    };

    public static string Stage(string? status) => status switch
    {
        "checked_in" => "Intake",
        "diagnosing" or "awaiting_approval" => "Quote",
        "awaiting_parts" or "in_repair" or "testing" => "Repair",
        "ready_for_pickup" => "Ready",
        "collected" or "cancelled" => "Done",
        _ => "Ticket",
    };

    public static string MoneyOrEmpty(long? cents) =>
        cents is null ? "" : Money.Aud(cents.Value);
}
