using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace WorkshopOS.Client.Services;

public enum ShortcutAction
{
    Help,
    QuickEstimate,
    NewRepair,
    PointOfSale,
    InventoryLookup,
    PickupDesk,
    Checkout,
    LockWorkstation,
    CommandPalette,
}

public sealed class ShortcutDefinition
{
    public ShortcutAction Action { get; init; }
    public string Id { get; init; } = "";
    public string Label { get; init; } = "";
    public string DefaultBinding { get; init; } = "";
    public bool Rebindable { get; init; } = true;
}

public interface IKeyboardShortcutsService
{
    IReadOnlyList<ShortcutDefinition> Definitions { get; }
    string EffectiveBinding(ShortcutAction action);
    string DisplayBinding(ShortcutAction action);
    bool TryGetActionForKey(VirtualKey key, VirtualKeyModifiers modifiers, out ShortcutAction action);
    bool TryGetActionForKey(VirtualKey key, out ShortcutAction action);
    void SetOverride(ShortcutAction action, string? binding);
    void ResetAll();
    IReadOnlyList<ShortcutGuideRow> GuideRows(string? filter = null);
}

public sealed class ShortcutGuideRow
{
    // Named Keys (not Binding) — {x:Bind Binding} confuses the WinUI XamlCompiler.
    public string Keys { get; set; } = "";
    public string Label { get; set; } = "";
    public string Detail { get; set; } = "";
    public bool Locked { get; set; }
}

public sealed class KeyboardShortcutsService : IKeyboardShortcutsService
{
    private static readonly ShortcutDefinition[] Catalog =
    {
        new() { Action = ShortcutAction.CommandPalette, Id = "command_palette", Label = "Global search / command palette", DefaultBinding = "Control+K", Rebindable = false },
        new() { Action = ShortcutAction.Help, Id = "help", Label = "Help", DefaultBinding = "F1", Rebindable = true },
        new() { Action = ShortcutAction.QuickEstimate, Id = "quick_estimate", Label = "Quick estimate", DefaultBinding = "F2", Rebindable = true },
        new() { Action = ShortcutAction.NewRepair, Id = "new_repair", Label = "New repair", DefaultBinding = "F3", Rebindable = true },
        new() { Action = ShortcutAction.PointOfSale, Id = "pos", Label = "Point of Sale", DefaultBinding = "F4", Rebindable = true },
        new() { Action = ShortcutAction.InventoryLookup, Id = "inventory", Label = "Inventory lookup", DefaultBinding = "F6", Rebindable = true },
        new() { Action = ShortcutAction.PickupDesk, Id = "pickup", Label = "Device pickup desk", DefaultBinding = "F8", Rebindable = true },
        new() { Action = ShortcutAction.Checkout, Id = "checkout", Label = "Checkout", DefaultBinding = "F9", Rebindable = false },
        new() { Action = ShortcutAction.LockWorkstation, Id = "lock", Label = "Lock workstation", DefaultBinding = "F12", Rebindable = false },
    };

    private readonly IAppSettingsStore _settings;

    public KeyboardShortcutsService(IAppSettingsStore settings) => _settings = settings;

    public IReadOnlyList<ShortcutDefinition> Definitions => Catalog;

    public string EffectiveBinding(ShortcutAction action)
    {
        var def = Catalog.First(d => d.Action == action);
        if (!def.Rebindable) return def.DefaultBinding;
        return _settings.GetShortcutOverride(def.Id) ?? def.DefaultBinding;
    }

    public string DisplayBinding(ShortcutAction action) => FormatForDisplay(EffectiveBinding(action));

    public bool TryGetActionForKey(VirtualKey key, out ShortcutAction action) =>
        TryGetActionForKey(key, VirtualKeyModifiers.None, out action);

    public bool TryGetActionForKey(VirtualKey key, VirtualKeyModifiers modifiers, out ShortcutAction action)
    {
        foreach (var def in Catalog)
        {
            if (!ParseBinding(EffectiveBinding(def.Action), out var vk, out var mods)) continue;
            if (vk == key && mods == modifiers)
            {
                action = def.Action;
                return true;
            }
        }
        action = default;
        return false;
    }

    public void SetOverride(ShortcutAction action, string? binding)
    {
        var def = Catalog.First(d => d.Action == action);
        if (!def.Rebindable) return;
        if (string.IsNullOrWhiteSpace(binding) || string.Equals(binding, def.DefaultBinding, StringComparison.OrdinalIgnoreCase))
        {
            _settings.SetShortcutOverride(def.Id, null);
            return;
        }

        if (!ParseBinding(binding, out _, out _)) throw new InvalidOperationException("Use F1–F12 or Control+Letter.");
        if (ConflictsWithFinancial(binding, def.Action))
            throw new InvalidOperationException("Checkout (F9) and lock (F12) stay fixed.");
        if (BindingUsedByOther(action, binding))
            throw new InvalidOperationException("That key is already assigned.");

        _settings.SetShortcutOverride(def.Id, binding.Trim());
    }

    public void ResetAll() => _settings.ResetShortcutOverrides();

    public IReadOnlyList<ShortcutGuideRow> GuideRows(string? filter = null)
    {
        var q = (filter ?? "").Trim();
        var rows = new List<ShortcutGuideRow>();
        foreach (var def in Catalog)
        {
            var binding = DisplayBinding(def.Action);
            var detail = def.Rebindable
                ? "Financial checkout (F9) and lock (F12) always stay on those keys."
                : "Fixed — cannot be remapped.";
            if (!string.IsNullOrWhiteSpace(q))
            {
                var hay = $"{binding} {def.Label} {def.DefaultBinding}".ToLowerInvariant();
                if (!hay.Contains(q.ToLowerInvariant())) continue;
            }
            rows.Add(new ShortcutGuideRow
            {
                Keys = binding,
                Label = def.Label,
                Detail = detail,
                Locked = !def.Rebindable,
            });
        }
        return rows;
    }

    private bool ConflictsWithFinancial(string binding, ShortcutAction action)
    {
        if (action is ShortcutAction.Checkout or ShortcutAction.LockWorkstation) return false;
        var normalized = binding.Trim().ToUpperInvariant();
        return normalized is "F9" or "F12";
    }

    private bool BindingUsedByOther(ShortcutAction action, string binding)
    {
        var key = binding.Trim();
        foreach (var def in Catalog)
        {
            if (def.Action == action) continue;
            if (string.Equals(EffectiveBinding(def.Action), key, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private static string FormatForDisplay(string binding)
    {
        var parts = binding.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return string.Join(" + ", parts);
    }

  internal static bool ParseBinding(string binding, out VirtualKey key, out VirtualKeyModifiers modifiers)
    {
        key = VirtualKey.None;
        modifiers = VirtualKeyModifiers.None;
        if (string.IsNullOrWhiteSpace(binding)) return false;
        var parts = binding.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var part in parts)
        {
            var token = part.ToUpperInvariant();
            if (token is "CTRL" or "CONTROL")
            {
                modifiers |= VirtualKeyModifiers.Control;
                continue;
            }
            if (token.StartsWith('F') && int.TryParse(token[1..], out var fn) && fn is >= 1 and <= 12)
            {
                key = (VirtualKey)((int)VirtualKey.F1 + (fn - 1));
                continue;
            }
            if (token.Length == 1 && token[0] is >= 'A' and <= 'Z')
            {
                key = (VirtualKey)((int)VirtualKey.A + (token[0] - 'A'));
                continue;
            }
            return false;
        }
        return key != VirtualKey.None;
    }
}