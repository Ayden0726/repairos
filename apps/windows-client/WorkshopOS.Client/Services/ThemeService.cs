using Microsoft.UI.Xaml;

namespace WorkshopOS.Client.Services;

public enum AppThemeMode
{
    System,
    Light,
    Dark
}

public interface IThemeService
{
    AppThemeMode Mode { get; }
    void Apply(AppThemeMode mode);
    void ApplySaved();
}

public sealed class ThemeService : IThemeService
{
    private readonly IAppSettingsStore _settings;

    public ThemeService(IAppSettingsStore settings) => _settings = settings;

    public AppThemeMode Mode => Parse(_settings.ThemeMode);

    public void ApplySaved() => Apply(Mode);

    public void Apply(AppThemeMode mode)
    {
        _settings.ThemeMode = mode.ToString();
        var elementTheme = mode switch
        {
            AppThemeMode.Light => ElementTheme.Light,
            AppThemeMode.Dark => ElementTheme.Dark,
            _ => ElementTheme.Default
        };

        if (App.MainWindowInstance is MainWindow window)
        {
            if (window.Content is FrameworkElement root)
                root.RequestedTheme = elementTheme;
            if (window.AppRootFrame is FrameworkElement frame)
                frame.RequestedTheme = elementTheme;
        }
    }

    public static AppThemeMode Parse(string? value) =>
        Enum.TryParse<AppThemeMode>(value, true, out var mode) ? mode : AppThemeMode.System;
}
