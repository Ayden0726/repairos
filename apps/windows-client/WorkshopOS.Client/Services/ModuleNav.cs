using WorkshopOS.Client.Models;

namespace WorkshopOS.Client.Services;

/// <summary>
/// Hides navigation items when operating-mode modules are off.
/// Does not grant permissions — server RBAC still applies on every route.
/// </summary>
public static class ModuleNav
{
    public static bool AnyRepairTrack(BusinessModulesDto? modules)
    {
        if (modules is null) return true;
        return modules.MobileRepairs
               || modules.TabletRepairs
               || modules.LaptopRepairs
               || modules.DesktopRepairs
               || modules.ConsoleRepairs;
    }

    public static bool IsTagVisible(string? tag, BusinessModulesDto? modules)
    {
        if (string.IsNullOrWhiteSpace(tag) || modules is null) return true;
        return tag switch
        {
            "dashboard" or "home" or "help" or "profile" or "settings" or "customers" or "owner" or "inventory" or "suppliers" => true,
            "pos" => modules.RetailAccessories,
            "refurb" => modules.RefurbishedDevices,
            "bookings" or "calendar" => modules.ComplexScheduling,
            "bays" => modules.RepairBays,
            "employees" or "shift" => modules.Staffing,
            "quotes" => AnyRepairTrack(modules) || modules.RetailAccessories,
            "new" or "jobs" or "repairs" or "queue" or "pickup" or "parts" or "tech" or "board" or "print" =>
                AnyRepairTrack(modules),
            _ => true,
        };
    }
}