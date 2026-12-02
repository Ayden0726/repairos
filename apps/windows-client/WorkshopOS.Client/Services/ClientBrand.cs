namespace WorkshopOS.Client.Services;

public static class ClientBrand
{
    public const string AppName = "Workshop OS";
    /// <summary>Neutral default until the connected shop name is known.</summary>
    public const string BusinessName = "Workshop";
    public const string SettingsFolderName = "WorkshopOS";
    public const string PasswordVaultResource = "WorkshopOS.Client";
    public const string DefaultServerUrl = "http://127.0.0.1:4781";
    /// <summary>Keep in sync with root VERSION.json for each named release.</summary>
    public const string Version = "2.0.23";
    public const string Codename = "Quote Complete";
    public static string VersionLabel => $"{Version} - {Codename}";
}
