using WorkshopOS.Client.Views;

namespace WorkshopOS.Client.Services;

public enum ShellOpenRecordKind
{
    Job,
    Quote,
    Customer,
}

public sealed class ShellOpenRecordItem
{
    public ShellOpenRecordKind Kind { get; init; }
    public string Id { get; init; } = "";
    public string Title { get; init; } = "";

    public string Key => $"{Kind}:{Id}".ToLowerInvariant();
}

public sealed class ShellPinnedNavItem
{
    public string Tag { get; init; } = "";
    public string Label { get; init; } = "";
}

/// <summary>Section › page labels and nav / quick-create permission gates for the shell chrome.</summary>
public static class ShellNavigation
{
    public static (string Section, string Page) BreadcrumbForTag(string? tag) => tag switch
    {
        "dashboard" or "home" => ("Main workspace", "Dashboard"),
        "new" => ("Main workspace", "New ticket"),
        "repairs" or "jobs" => ("Main workspace", "Repairs"),
        "quotes" => ("Main workspace", "Quotes"),
        "pos" => ("Main workspace", "Point of sale"),
        "customers" => ("Main workspace", "Customers"),
        "bookings" or "calendar" => ("Main workspace", "Bookings"),
        "queue" => ("Main workspace", "Walk-ins"),
        "pickup" => ("Main workspace", "Pickup"),
        "parts" => ("Main workspace", "Parts ETA"),
        "bays" => ("Main workspace", "Bay map"),
        "tech" => ("Main workspace", "Tech board"),
        "board" => ("Main workspace", "Waiting board"),
        "print" => ("Main workspace", "Print"),
        "shift" => ("Main workspace", "Shift"),
        "inventory" => ("Business", "Inventory"),
        "suppliers" => ("Business", "Suppliers"),
        "refurb" => ("Business", "Refurbished"),
        "owner" => ("Business", "Reports"),
        "employees" => ("Business", "Employees"),
        "help" => ("System", "Help"),
        "settings" => ("System", "Settings"),
        "profile" => ("System", "My profile"),
        _ => ("Workshop OS", "Page"),
    };

    public static (string Section, string Page, string? Detail) BreadcrumbForPage(Type pageType, object? param)
    {
        var (section, page) = pageType.Name switch
        {
            nameof(HomePage) => ("Main workspace", "Dashboard"),
            nameof(NewJobPage) => ("Main workspace", "New ticket"),
            nameof(JobsPage) => ("Main workspace", "Repairs"),
            nameof(JobDetailPage) => ("Main workspace", "Repairs"),
            nameof(BenchJobSheetPage) => ("Main workspace", "Bench job sheet"),
            nameof(QuotesPage) => ("Main workspace", "Quotes"),
            nameof(QuoteBuilderPage) => ("Main workspace", "Quote builder"),
            nameof(PosPage) => ("Main workspace", "Point of sale"),
            nameof(CustomersPage) => ("Main workspace", "Customers"),
            nameof(CalendarPage) => ("Main workspace", "Bookings"),
            nameof(QueuePage) => ("Main workspace", "Walk-ins"),
            nameof(PickupPage) => ("Main workspace", "Pickup"),
            nameof(PartsEtaPage) => ("Main workspace", "Parts ETA"),
            nameof(SuppliersPage) => ("Business", "Suppliers"),
            nameof(BayMapPage) => ("Main workspace", "Bay map"),
            nameof(TechBoardPage) => ("Main workspace", "Tech board"),
            nameof(BoardPage) => ("Main workspace", "Waiting board"),
            nameof(PrintPage) => ("Main workspace", "Print"),
            nameof(ShiftPage) => ("Main workspace", "Shift"),
            nameof(InventoryPage) => ("Business", "Inventory"),
            nameof(RefurbPage) => ("Business", "Refurbished"),
            nameof(OwnerHubPage) => ("Business", "Reports"),
            nameof(EmployeesPage) => ("Business", "Employees"),
            nameof(SettingsPage) => ("System", "Settings"),
            nameof(ProfilePage) => ("System", "My profile"),
            nameof(HelpPage) => ("System", "Help"),
            _ => ("Workshop OS", pageType.Name.Replace("Page", "")),
        };

        string? detail = pageType switch
        {
            Type t when t == typeof(JobDetailPage) => string.IsNullOrWhiteSpace(param as string) ? "Job" : $"Job {ShortId(param as string)}",
            Type t when t == typeof(BenchJobSheetPage) => string.IsNullOrWhiteSpace(param as string) ? "Bench" : $"Bench {ShortId(param as string)}",
            Type t when t == typeof(QuoteBuilderPage) => string.IsNullOrWhiteSpace(param as string) ? "Quote" : $"Quote · {ShortId(param as string)}",
            Type t when t == typeof(CustomersPage) && param is string s && !string.IsNullOrWhiteSpace(s) => s.Trim(),
            _ => null,
        };

        if (pageType == typeof(JobDetailPage) && !string.IsNullOrWhiteSpace(detail))
            page = "Job detail";
        if (pageType == typeof(BenchJobSheetPage) && !string.IsNullOrWhiteSpace(detail))
            page = "Bench job sheet";

        return (section, page, detail);
    }

    public static string LabelForPinTag(string tag) => BreadcrumbForTag(tag).Page;

    public static bool CanShowNavTag(string? role, string? tag)
    {
        var r = RoleAccess.Normalize(role);
        return tag switch
        {
            "pos" => RoleAccess.Can(role, "pos.sell"),
            "quotes" => RoleAccess.Can(role, "quotes.edit"),
            "new" or "queue" or "pickup" or "parts" or "board" or "print" or "shift" or "bays" or "tech" =>
                RoleAccess.Can(role, "jobs.edit") || r is "manager" or "owner" or "admin",
            "repairs" or "jobs" => RoleAccess.Can(role, "jobs.edit") || r is "manager" or "owner" or "admin",
            "customers" or "bookings" or "calendar" =>
                RoleAccess.Can(role, "jobs.edit") || r is "manager" or "owner" or "admin" or "counter",
            "inventory" or "suppliers" => RoleAccess.Can(role, "inventory.view"),
            "refurb" => r is "owner" or "admin" or "manager" or "inventory",
            "owner" => RoleAccess.Can(role, "reports.view"),
            "employees" => RoleAccess.Can(role, "users.manage"),
            "help" or "dashboard" or "home" or "profile" => true,
            _ => true,
        };
    }

    public static bool CanQuickCreate(string? role, string action) => action switch
    {
        "repair" => RoleAccess.Can(role, "jobs.edit"),
        "quick-estimate" or "quote" => RoleAccess.Can(role, "quotes.edit"),
        "pos" => RoleAccess.Can(role, "pos.sell"),
        "customer" => RoleAccess.Can(role, "jobs.edit") || RoleAccess.Can(role, "payments.take"),
        "booking" => RoleAccess.Can(role, "jobs.edit") || RoleAccess.Normalize(role) is "manager" or "owner" or "admin" or "counter",
        _ => false,
    };

    private static string ShortId(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return "";
        var t = id.Trim();
        return t.Length <= 8 ? t : t[..8] + "…";
    }
}