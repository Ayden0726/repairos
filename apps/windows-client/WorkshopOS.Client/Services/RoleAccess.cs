namespace WorkshopOS.Client.Services;

/// <summary>
/// Client-side mirror of packages/domain access.ts — used to hide home widgets
/// that would call permission-gated endpoints, instead of showing fake zeros.
/// </summary>
public static class RoleAccess
{
    public static string Normalize(string? role) => (role ?? "").Trim().ToLowerInvariant();

    public static bool Can(string? role, string permission)
    {
        var r = Normalize(role);
        return permission switch
        {
            "reports.view" => r is "owner" or "manager" or "accounts",
            "users.manage" => r is "owner" or "admin",
            "refunds.manage" => r is "owner" or "admin" or "manager" or "accounts",
            "expenses.manage" => r is "owner" or "admin" or "manager" or "accounts",
            "jobs.edit" => r is "owner" or "admin" or "manager" or "counter" or "technician" or "trainee",
            "payments.take" => r is "owner" or "admin" or "manager" or "counter",
            "pos.sell" => r is "owner" or "admin" or "manager" or "counter",
            "stock.adjust" => r is "owner" or "admin" or "manager" or "counter" or "inventory",
            "handover.record" => r is "owner" or "admin" or "manager" or "counter",
            "inventory.view" => r is "owner" or "admin" or "manager" or "counter" or "technician" or "inventory" or "trainee",
            "quotes.edit" => r is "owner" or "admin" or "manager" or "counter" or "technician" or "inventory" or "trainee",
            "refurb.seller.view" => r is "owner" or "admin",
            _ => false,
        };
    }

    /// <summary>Matches server listPendingApprovals / decideApproval gate.</summary>
    public static bool CanReviewApprovals(string? role)
    {
        var r = Normalize(role);
        return Can(r, "refunds.manage") || Can(r, "users.manage") || r == "manager";
    }

    public static string FocusLabel(string? role) => Normalize(role) switch
    {
        "owner" => "Owner desk — floor, money, and approvals",
        "admin" => "Admin desk — people, pricing, and floor",
        "manager" => "Manager floor — reports, refunds, and queue",
        "counter" => "Counter desk — intake, pickup, and walk-ins",
        "technician" => "Bench desk — open jobs, handoffs, parts ETA",
        "inventory" => "Parts desk — low stock and inbound ETA",
        "accounts" => "Accounts desk — profit and pending approvals",
        "trainee" => "Trainee desk — tickets and quotes only",
        _ => "Shop floor snapshot",
    };
}

public sealed class ApiHttpException : InvalidOperationException
{
    public int StatusCode { get; }

    public ApiHttpException(int statusCode, string message) : base(message)
    {
        StatusCode = statusCode;
    }

    public bool IsForbidden => StatusCode == 403;
}
