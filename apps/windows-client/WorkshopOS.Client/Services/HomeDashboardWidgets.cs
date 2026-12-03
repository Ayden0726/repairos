namespace WorkshopOS.Client.Services;

public static class HomeDashboardWidgets
{
    public const string Approvals = "approvals";
    public const string Profit = "profit";
    public const string LowStock = "lowStock";
    public const string Notifications = "notifications";
    public const string PartsEta = "partsEta";
    public const string Floor = "floor";
    public const string OpenJobs = "openJobs";
    public const string Reminders = "reminders";

    public static readonly string[] DefaultRow1 = { Approvals, Profit, LowStock, Notifications, PartsEta };
    public static readonly string[] DefaultRow2 = { Floor, OpenJobs, Reminders };

    public static readonly IReadOnlyDictionary<string, string> Titles = new Dictionary<string, string>
    {
        [Approvals] = "Pending approvals",
        [Profit] = "Profit (7 days)",
        [LowStock] = "Low stock",
        [Notifications] = "Notifications",
        [PartsEta] = "Parts ETA",
        [Floor] = "Calendar / floor",
        [OpenJobs] = "Open jobs",
        [Reminders] = "Reminders",
    };
}
