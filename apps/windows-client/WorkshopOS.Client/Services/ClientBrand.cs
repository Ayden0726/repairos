namespace WorkshopOS.Client.Services;

/// <summary>
/// Channel branding so Release and Prototype builds can install side-by-side
/// with different names, folders, and shortcuts.
/// </summary>
public static class ClientBrand
{
#if PROTOTYPE
    public const bool IsPrototype = true;
#else
    public const bool IsPrototype = false;
#endif

    /// <summary>Short product name shown in window title, Start menu, installer.</summary>
    public static string AppName => IsPrototype ? "TechBench Lab" : "WorkshopOS";

    /// <summary>Shop-facing brand on login / shell.</summary>
    public static string ShopBrand => IsPrototype ? "TechBench Lab" : "TechBench NQ";

    /// <summary>%LOCALAPPDATA% folder — separate so proto settings do not clash.</summary>
    public static string SettingsFolderName => IsPrototype ? "TechBenchLab" : "WorkshopOS";

    /// <summary>HKCU Run value name for Start with Windows.</summary>
    public static string StartupValueName => IsPrototype ? "TechBenchLab" : "WorkshopOS";

    public static string PasswordVaultResource =>
        IsPrototype ? "TechBenchLab" : "WorkshopOS";

    public static string PasswordVaultUserName =>
        IsPrototype ? "TechBenchLab.Client" : "WorkshopOS.Client";

    public static string ChannelLabel => IsPrototype ? "PROTOTYPE" : "RELEASE";

    public static string BannerText =>
        IsPrototype
            ? $"Lab {ClientAppInfo.Version}"
            : $"Client {ClientAppInfo.Version}";
}
