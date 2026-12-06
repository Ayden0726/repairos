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
    public const string Version = "3.1.0";
    public const string Codename = "Consent & Polish";
    public static string VersionLabel => $"{Version} - {Codename}";
    /// <summary>Release notes markdown shipped with the product bundle / repo.</summary>
    public const string ReleaseNotesRelativePath = "docs/RELEASE_NOTES_3.1.md";
}
