namespace WorkshopOS.Client.Services;

/// <summary>Deterministic startup stages for diagnostics and safe-mode.</summary>
public enum StartupStage
{
    RuntimeInit,
    Resources,
    DependencyInjection,
    LoadSettings,
    CreateMainWindow,
    RootFrame,
    RegisterMainWindow,
    ApplyAppearance,
    ShowConnect,
    ServerConnect,
    VerifyServer,
    RestoreAuth,
    NavigatePrimary,
    BackgroundServices,
    Ready,
    Failed,
}

public static class AppStartup
{
    public static StartupStage Stage { get; private set; } = StartupStage.RuntimeInit;
    public static string? LastError { get; private set; }
    public static bool SafeMode { get; private set; }
    public static string? CurrentPage { get; set; }

    public static void SetStage(StartupStage stage)
    {
        Stage = stage;
        if (stage != StartupStage.Failed) LastError = null;
    }

    public static void Fail(string message)
    {
        Stage = StartupStage.Failed;
        LastError = message;
    }

    public static void ConfigureFromArgs(string[]? args)
    {
        SafeMode = args?.Any(a =>
            string.Equals(a, "--safe-mode", StringComparison.OrdinalIgnoreCase)
            || string.Equals(a, "/safe-mode", StringComparison.OrdinalIgnoreCase)) == true;
    }

    public static void EnterSafeMode() => SafeMode = true;
}
