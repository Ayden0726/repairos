using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI;
using Thickness = Microsoft.UI.Xaml.Thickness;

namespace WorkshopOS.Client.Services;

public enum InterfaceDensity
{
    Comfortable,
    Compact
}

public interface IUiPreferencesService
{
    InterfaceDensity Density { get; }
    bool PreferHighContrast { get; }
    bool PreferReducedMotion { get; }
    bool AnimationsEnabled => !PreferReducedMotion;
    void ApplySaved();
    void ApplyDensity(InterfaceDensity density);
    void ApplyHighContrast(bool enabled);
    void ApplyReducedMotion(bool enabled);
}

public sealed class UiPreferencesService : IUiPreferencesService
{
    private readonly IAppSettingsStore _settings;

    private static readonly (string Key, double Comfortable, double Compact)[] DensityTokens =
    {
        ("WorkshopFontPageTitle", 26, 22),
        ("WorkshopFontSectionTitle", 18, 16),
        ("WorkshopFontBody", 14, 13),
        ("WorkshopFontCaption", 12, 11),
        ("WorkshopControlMinHeight", 40, 34),
        ("WorkshopCardPaddingH", 16, 12),
        ("WorkshopCardPaddingV", 18, 12),
        ("WorkshopPageScrollPadding", 24, 18),
        ("WorkshopStackSpacing", 20, 14),
    };

    public UiPreferencesService(IAppSettingsStore settings) => _settings = settings;

    public InterfaceDensity Density => ParseDensity(_settings.InterfaceDensity);

    public bool PreferHighContrast => _settings.PreferHighContrast;

    public bool PreferReducedMotion => _settings.PreferReducedMotion;

    public void ApplySaved()
    {
        ApplyDensity(Density);
        ApplyHighContrast(PreferHighContrast);
        ApplyReducedMotion(PreferReducedMotion);
    }

    public void ApplyDensity(InterfaceDensity density)
    {
        _settings.InterfaceDensity = density.ToString();
        var compact = density == InterfaceDensity.Compact;
        var root = Application.Current.Resources;
        foreach (var (key, comfortable, tight) in DensityTokens)
        {
            var value = compact ? tight : comfortable;
            if (root.ContainsKey(key))
                root[key] = value;
            else
                root.Add(key, value);
        }

        var padH = compact ? 12 : 16;
        var padV = compact ? 12 : 18;
        var thickness = new Thickness(padH, padV, padH, padV);
        if (root.ContainsKey("WorkshopCardPaddingThickness"))
            root["WorkshopCardPaddingThickness"] = thickness;
        else
            root.Add("WorkshopCardPaddingThickness", thickness);
    }

    public void ApplyHighContrast(bool enabled)
    {
        _settings.PreferHighContrast = enabled;
        if (!enabled)
        {
            RestoreDefaultContrast("Light",
                Color.FromArgb(255, 0x15, 0x20, 0x2B),
                Color.FromArgb(255, 0x5A, 0x6B, 0x7C),
                Color.FromArgb(255, 0xD0, 0xD9, 0xE3));
            RestoreDefaultContrast("Dark",
                Color.FromArgb(255, 0xE8, 0xED, 0xF4),
                Color.FromArgb(255, 0x94, 0xA3, 0xB8),
                Color.FromArgb(255, 0x29, 0x34, 0x43));
            RestoreDefaultContrast("Default",
                Color.FromArgb(255, 0xE8, 0xED, 0xF4),
                Color.FromArgb(255, 0x94, 0xA3, 0xB8),
                Color.FromArgb(255, 0x29, 0x34, 0x43));
            return;
        }

        PatchContrast("Light", Color.FromArgb(255, 0, 0, 0), Color.FromArgb(255, 0x1A, 0x1A, 0x1A), Color.FromArgb(255, 0, 0, 0));
        PatchContrast("Dark", Color.FromArgb(255, 0xFF, 0xFF, 0xFF), Color.FromArgb(255, 0xF0, 0xF0, 0xF0), Color.FromArgb(255, 0xE8, 0xE8, 0xE8));
        PatchContrast("Default", Color.FromArgb(255, 0xFF, 0xFF, 0xFF), Color.FromArgb(255, 0xF0, 0xF0, 0xF0), Color.FromArgb(255, 0xE8, 0xE8, 0xE8));
    }

    public void ApplyReducedMotion(bool enabled) => _settings.PreferReducedMotion = enabled;

    public static InterfaceDensity ParseDensity(string? value) =>
        Enum.TryParse<InterfaceDensity>(value, true, out var d) ? d : InterfaceDensity.Comfortable;

    private static void RestoreDefaultContrast(string dictKey, Color primary, Color secondary, Color border)
    {
        if (!Application.Current.Resources.ThemeDictionaries.TryGetValue(dictKey, out var dictObj) || dictObj is not ResourceDictionary dict)
            return;
        SetBrush(dict, "WorkshopTextPrimaryBrush", primary);
        SetBrush(dict, "WorkshopTextSecondaryBrush", secondary);
        SetBrush(dict, "WorkshopBorderBrush", border);
        SetBrush(dict, "WorkshopNavTextBrush", primary);
    }

    private static void PatchContrast(string dictKey, Color primary, Color secondary, Color border)
    {
        if (!Application.Current.Resources.ThemeDictionaries.TryGetValue(dictKey, out var dictObj) || dictObj is not ResourceDictionary dict)
            return;
        SetBrush(dict, "WorkshopTextPrimaryBrush", primary);
        SetBrush(dict, "WorkshopTextSecondaryBrush", secondary);
        SetBrush(dict, "WorkshopBorderBrush", border);
        SetBrush(dict, "WorkshopNavTextBrush", primary);
    }

    private static void SetBrush(ResourceDictionary dict, string key, Color c)
    {
        if (dict.ContainsKey(key))
            dict[key] = new SolidColorBrush(c);
        else
            dict.Add(key, new SolidColorBrush(c));
    }
}