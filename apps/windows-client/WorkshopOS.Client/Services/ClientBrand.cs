namespace WorkshopOS.Client.Services;

public static class ClientBrand
{
    public const string AppName = "Workshop OS";
    /// <summary>Neutral default until the connected shop name is known.</summary>
    public const string BusinessName = "Workshop";
    public const string SettingsFolderName = "WorkshopOS";
    public const string PasswordVaultResource = "WorkshopOS.Client";
    public const string DefaultServerUrl = "http://127.0.0.1:4781";
    public const int DefaultApiPort = 4781;
    public const int DefaultDiscoveryPort = 4782;
    /// <summary>Keep in sync with root VERSION.json for each named release.</summary>
    public const string Version = "3.1.2";
    public const string Codename = "Stability & Completion";
    public const string ApiCompatibility = "3.1";
    public static string VersionLabel => $"{Version} - {Codename}";
    /// <summary>Filled at build time when available; runtime fallback uses assembly metadata.</summary>
    public static string BuildCommit { get; set; } = "";
    public static string BuildDateUtc { get; set; } = "";
    /// <summary>Release notes markdown shipped with the product bundle / repo.</summary>
    public const string ReleaseNotesRelativePath = "docs/RELEASE_NOTES_3.1.2.md";
}
