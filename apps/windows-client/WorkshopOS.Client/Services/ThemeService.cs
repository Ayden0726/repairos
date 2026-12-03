using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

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
    void ApplyAccent(string? hex);
}

public sealed class ThemeService : IThemeService
{
    private readonly IAppSettingsStore _settings;

    public ThemeService(IAppSettingsStore settings) => _settings = settings;

    public AppThemeMode Mode => Parse(_settings.ThemeMode);

    public void ApplySaved()
    {
        Apply(Mode);
        ApplyAccent(_settings.AccentColor);
    }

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

    public void ApplyAccent(string? hex)
    {
        var color = ParseHex(hex) ?? ColorHelper.FromArgb(255, 0xC4, 0x5C, 0x26);
        _settings.AccentColor = ToHex(color);
        var soft = Color.FromArgb(255,
            (byte)Math.Clamp(color.R + 40, 0, 255),
            (byte)Math.Clamp(color.G + 50, 0, 255),
            (byte)Math.Clamp(color.B + 30, 0, 255));
        // Soft tint for light surfaces — keep readable orange wash
        soft = Color.FromArgb(255, 0xF7, 0xE4, 0xD8);

        void SetBrush(ResourceDictionary dict, string key, Color c)
        {
            if (dict.ContainsKey(key))
                dict[key] = new SolidColorBrush(c);
            else
                dict.Add(key, new SolidColorBrush(c));
        }

        var app = Application.Current.Resources;
        if (app.ThemeDictionaries.TryGetValue("Light", out var lightObj) && lightObj is ResourceDictionary light)
        {
            SetBrush(light, "WorkshopAccentBrush", color);
            SetBrush(light, "WorkshopAccentSoftBrush", soft);
        }
        if (app.ThemeDictionaries.TryGetValue("Dark", out var darkObj) && darkObj is ResourceDictionary dark)
        {
            var darkAccent = Color.FromArgb(255,
                (byte)Math.Clamp(color.R + 20, 0, 255),
                (byte)Math.Clamp(color.G + 20, 0, 255),
                (byte)Math.Clamp(color.B + 10, 0, 255));
            SetBrush(dark, "WorkshopAccentBrush", darkAccent);
            SetBrush(dark, "WorkshopAccentSoftBrush", Color.FromArgb(255, 0x3A, 0x28, 0x1C));
        }
        if (app.ThemeDictionaries.TryGetValue("Default", out var defObj) && defObj is ResourceDictionary def)
        {
            SetBrush(def, "WorkshopAccentBrush", color);
            SetBrush(def, "WorkshopAccentSoftBrush", soft);
        }
    }

    public static AppThemeMode Parse(string? value) =>
        Enum.TryParse<AppThemeMode>(value, true, out var mode) ? mode : AppThemeMode.System;

    private static Color? ParseHex(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex)) return null;
        var s = hex.Trim().TrimStart('#');
        if (s.Length == 6
            && byte.TryParse(s[..2], System.Globalization.NumberStyles.HexNumber, null, out var r)
            && byte.TryParse(s[2..4], System.Globalization.NumberStyles.HexNumber, null, out var g)
            && byte.TryParse(s[4..6], System.Globalization.NumberStyles.HexNumber, null, out var b))
            return Color.FromArgb(255, r, g, b);
        return null;
    }

    private static string ToHex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";
}
