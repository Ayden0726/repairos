namespace WorkshopOS.Client.Services;

/// <summary>Human labels for job statuses / priorities (kept in sync with packages/domain).</summary>
public static class TicketLabels
{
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
