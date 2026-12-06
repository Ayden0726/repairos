using WorkshopOS.Client.Models;

namespace WorkshopOS.Client.Services;

/// <summary>
/// Shared quote composition helpers for Quote Builder / ticket quote UI.
/// Intentionally refuses silent “first Screen service” / brand-only template fallbacks —
/// ambiguous matches require an explicit staff selection.
/// </summary>
public static class QuotePricingService
{
    /// <summary>
    /// Only draft (or not-yet-created) quotes may be rewritten by auto-compose / seed / template apply.
    /// Opening an issued or approved quote must not mutate locked pricing.
    /// </summary>
    public static bool CanMutateQuotePricing(string? quoteStatus)
    {
        if (string.IsNullOrWhiteSpace(quoteStatus)) return true;
        return string.Equals(quoteStatus, "draft", StringComparison.OrdinalIgnoreCase)
            || string.Equals(quoteStatus, "none", StringComparison.OrdinalIgnoreCase);
    }

    public sealed record MatchResult<T>(T? Item, int CandidateCount, string? Hint)
    {
        public bool IsUnambiguous => Item is not null && CandidateCount == 1;
        public bool NeedsExplicitSelection => CandidateCount != 1;
    }

    /// <summary>
    /// Template match requires brand+model, model+fault, or brand+fault — never brand alone.
    /// Multiple equal top scores → ambiguous (no auto-apply).
    /// </summary>
    public static MatchResult<QuoteTemplateDto> MatchQuoteTemplate(
        IReadOnlyList<QuoteTemplateDto> templates,
        string? brand,
        string? model,
        string? fault)
    {
        brand = (brand ?? "").Trim();
        model = (model ?? "").Trim();
        fault = (fault ?? "").Trim();
        if (templates.Count == 0) return new(null, 0, null);

        var scored = new List<(QuoteTemplateDto Template, int Score)>();
        foreach (var t in templates)
        {
            var score = 0;
            var brandHit = !string.IsNullOrWhiteSpace(brand)
                && ((!string.IsNullOrWhiteSpace(t.Brand) && t.Brand.Contains(brand, StringComparison.OrdinalIgnoreCase))
                    || (!string.IsNullOrWhiteSpace(t.DisplayLine) && t.DisplayLine.Contains(brand, StringComparison.OrdinalIgnoreCase)));
            var modelHit = !string.IsNullOrWhiteSpace(model)
                && ((!string.IsNullOrWhiteSpace(t.Model) && t.Model.Contains(model, StringComparison.OrdinalIgnoreCase))
                    || (!string.IsNullOrWhiteSpace(t.DisplayLine) && t.DisplayLine.Contains(model, StringComparison.OrdinalIgnoreCase)));
            var faultHit = !string.IsNullOrWhiteSpace(fault)
                && ((!string.IsNullOrWhiteSpace(t.Fault) && (
                        t.Fault.Contains(fault, StringComparison.OrdinalIgnoreCase)
                        || fault.Contains(t.Fault, StringComparison.OrdinalIgnoreCase)))
                    || (!string.IsNullOrWhiteSpace(t.DisplayLine) && t.DisplayLine.Contains(fault, StringComparison.OrdinalIgnoreCase)));

            if (modelHit) score += 4;
            if (faultHit) score += 3;
            if (brandHit) score += 2;
            // Brand-only (score 2) is never enough to auto-apply.
            if (score >= 5) scored.Add((t, score));
        }

        return PickUnambiguous(scored, "Pick a quote template — more than one matches this job.");
    }

    /// <summary>
    /// Labour preset match by repair type ↔ fault. No “first preset” fallback.
    /// </summary>
    public static MatchResult<PresetDto> MatchLabourPreset(IReadOnlyList<PresetDto> presets, string? fault)
    {
        fault = (fault ?? "").Trim();
        if (presets.Count == 0 || string.IsNullOrWhiteSpace(fault))
            return new(null, 0, presets.Count == 0 ? null : "Choose a labour preset for this fault.");

        var scored = new List<(PresetDto Preset, int Score)>();
        foreach (var p in presets)
        {
            var type = (p.RepairType ?? "").Trim();
            if (string.IsNullOrWhiteSpace(type)) continue;
            var score = 0;
            if (string.Equals(type, fault, StringComparison.OrdinalIgnoreCase)) score = 10;
            else if (type.Contains(fault, StringComparison.OrdinalIgnoreCase)
                     || fault.Contains(type, StringComparison.OrdinalIgnoreCase)) score = 6;
            else
            {
                var token = SignificantToken(fault);
                if (!string.IsNullOrWhiteSpace(token)
                    && type.Contains(token, StringComparison.OrdinalIgnoreCase)) score = 4;
            }
            if (score > 0) scored.Add((p, score));
        }

        return PickUnambiguous(scored, "Choose a labour preset — several match this fault.");
    }

    /// <summary>
    /// Catalogue repair-service match from fault text. Never falls back to “Screen” or Services[0].
    /// </summary>
    public static MatchResult<RepairServiceDto> MatchRepairService(
        IReadOnlyList<RepairServiceDto> services,
        string? fault)
    {
        fault = (fault ?? "").Trim();
        var enabled = services.Where(s => s.Enabled).ToList();
        if (enabled.Count == 0) return new(null, 0, "No repair services in the catalogue.");
        if (string.IsNullOrWhiteSpace(fault))
            return new(null, 0, "Choose a repair service before seeding quality options.");

        var scored = new List<(RepairServiceDto Service, int Score)>();
        foreach (var s in enabled)
        {
            var name = (s.Name ?? "").Trim();
            if (string.IsNullOrWhiteSpace(name)) continue;
            var score = 0;
            if (string.Equals(name, fault, StringComparison.OrdinalIgnoreCase)) score = 10;
            else if (name.Contains(fault, StringComparison.OrdinalIgnoreCase)
                     || fault.Contains(name, StringComparison.OrdinalIgnoreCase)) score = 7;
            else
            {
                foreach (var token in SignificantTokens(fault))
                {
                    if (name.Contains(token, StringComparison.OrdinalIgnoreCase))
                        score = Math.Max(score, token.Length >= 5 ? 5 : 3);
                }
            }
            if (score >= 5) scored.Add((s, score));
        }

        return PickUnambiguous(scored, "Choose a repair service — the fault matches more than one catalogue entry.");
    }

    private static MatchResult<T> PickUnambiguous<T>((T Item, int Score)[] scored, string ambiguousHint)
        where T : class
    {
        if (scored.Length == 0) return new(null, 0, null);
        var best = scored.Max(s => s.Score);
        var tops = scored.Where(s => s.Score == best).Select(s => s.Item).Distinct().ToList();
        if (tops.Count == 1) return new(tops[0], 1, null);
        return new(null, tops.Count, ambiguousHint);
    }

    private static MatchResult<T> PickUnambiguous<T>(List<(T Item, int Score)> scored, string ambiguousHint)
        where T : class
        => PickUnambiguous(scored.ToArray(), ambiguousHint);

    private static string SignificantToken(string fault)
        => SignificantTokens(fault).FirstOrDefault() ?? "";

    private static IEnumerable<string> SignificantTokens(string fault)
    {
        var stop = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "a", "an", "the", "and", "or", "to", "for", "with", "of", "on", "in", "is", "not",
            "phone", "iphone", "ipad", "samsung", "apple", "google", "device", "customer",
            "cracked", "broken", "faulty", "needs", "replace", "replacement", "repair"
        };
        return fault.Split(new[] { ' ', '/', ',', ';', '-', '_' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(t => t.Trim())
            .Where(t => t.Length >= 4 && !stop.Contains(t));
    }
}
