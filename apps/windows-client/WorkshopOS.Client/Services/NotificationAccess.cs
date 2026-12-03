namespace WorkshopOS.Client.Services;

/// <summary>Client-side gates for notification list visibility and deep links (mirrors home reminder filters).</summary>
public static class NotificationAccess
{
    public static bool CanShowKind(string? role, string? kind)
    {
        var k = (kind ?? "").Trim().ToLowerInvariant();
        var r = RoleAccess.Normalize(role);
        return k switch
        {
            "stock" => RoleAccess.Can(role, "inventory.view") && r is not "accounts",
            "walk_in" => RoleAccess.Can(role, "jobs.edit"),
            "ready" => r is not "accounts" and not "inventory",
            "money" or "health" => RoleAccess.Can(role, "reports.view"),
            "trade_in" => RoleAccess.Can(role, "inventory.view") || r is "manager" or "owner" or "admin",
            "print" or "offline" or "info" => true,
            _ => true,
        };
    }

    public static bool CanOpenHref(string? role, string? href)
    {
        if (string.IsNullOrWhiteSpace(href)) return false;
        var r = RoleAccess.Normalize(role);
        if (href.StartsWith("job:", StringComparison.OrdinalIgnoreCase))
            return RoleAccess.Can(role, "jobs.edit") || r is "manager" or "owner" or "admin";
        if (href.StartsWith("part:", StringComparison.OrdinalIgnoreCase))
            return RoleAccess.Can(role, "inventory.view");
        if (href.StartsWith("walkin:", StringComparison.OrdinalIgnoreCase))
            return RoleAccess.Can(role, "jobs.edit");
        if (href.StartsWith("customer:", StringComparison.OrdinalIgnoreCase))
            return RoleAccess.Can(role, "jobs.edit") || RoleAccess.Can(role, "payments.take");
        if (href.StartsWith("tradein:", StringComparison.OrdinalIgnoreCase))
            return RoleAccess.Can(role, "inventory.view") || r is "manager" or "owner" or "admin";
        return true;
    }
}