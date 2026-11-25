using WorkshopOS.Application.Abstractions;
using WorkshopOS.Application.Common;
using WorkshopOS.Contracts.Operations;
using WorkshopOS.Infrastructure.Persistence;

namespace WorkshopOS.Infrastructure.Services;

public sealed class PromoCodeService : IPromoCodeService
{
    private readonly WorkshopDbContext _db;
    private readonly IAuditService _audit;

    public PromoCodeService(WorkshopDbContext db, IAuditService audit)
    {
        _db = db;
        _audit = audit;
    }

    public async Task<IReadOnlyList<PromoCodeDto>> ListAsync(CancellationToken ct = default)
    {
        var list = await LoadAsync(ct);
        return list
            .OrderBy(c => c.Code, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public async Task<IReadOnlyList<PromoCodeDto>> ReplaceAsync(
        ReplacePromoCodesRequest request,
        Guid actorId,
        CancellationToken ct = default)
    {
        var existing = await LoadAsync(ct);
        var next = new List<PromoCodeDto>();
        foreach (var incoming in request.Codes ?? Array.Empty<PromoCodeDto>())
        {
            var code = NormalizeCode(incoming.Code);
            var kind = NormalizeKind(incoming.Kind);
            var applies = NormalizeApplies(incoming.AppliesTo);
            var value = decimal.Round(incoming.Value, 2, MidpointRounding.AwayFromZero);
            if (kind == "Percent" && (value <= 0 || value > 100))
                throw new ValidationAppException($"Percent for {code} must be between 0 and 100.");
            if (kind == "Amount" && value <= 0)
                throw new ValidationAppException($"Dollar amount for {code} must be greater than zero.");
            if (incoming.MaxUses is < 1)
                throw new ValidationAppException($"Use limit for {code} must be at least 1, or blank for unlimited.");
            if (incoming.ExpiresAt is not null && incoming.StartsAt is not null && incoming.ExpiresAt < incoming.StartsAt)
                throw new ValidationAppException($"{code} expires before it starts.");

            var prior = existing.FirstOrDefault(e =>
                e.Id == incoming.Id || string.Equals(e.Code, code, StringComparison.OrdinalIgnoreCase));
            if (next.Any(n => string.Equals(n.Code, code, StringComparison.OrdinalIgnoreCase)))
                throw new ValidationAppException($"Promo code {code} is listed twice.");

            next.Add(new PromoCodeDto(
                prior?.Id ?? (incoming.Id == Guid.Empty ? Guid.NewGuid() : incoming.Id),
                code,
                string.IsNullOrWhiteSpace(incoming.Name) ? code : incoming.Name.Trim(),
                kind,
                value,
                applies,
                incoming.StartsAt,
                incoming.ExpiresAt,
                incoming.MaxUses,
                prior?.Uses ?? 0,
                incoming.IsActive));
        }

        await DbSeed.SetSettingAsync(_db, SettingKeys.PromoCodes, next, actorId, ct);
        await _db.SaveChangesAsync(ct);
        await _audit.WriteAsync(actorId, "promo.replace", "Setting", SettingKeys.PromoCodes,
            newValue: next.Select(c => new { c.Code, c.Kind, c.Value, c.AppliesTo, c.ExpiresAt, c.IsActive }), ct: ct);
        return next.OrderBy(c => c.Code, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public async Task<ResolvedPromoCode> ResolveAsync(string code, bool hasCart, bool hasRepair, CancellationToken ct = default)
    {
        var normalized = NormalizeCode(code);
        var match = (await LoadAsync(ct)).FirstOrDefault(c =>
            string.Equals(c.Code, normalized, StringComparison.OrdinalIgnoreCase));
        if (match is null)
            throw new ValidationAppException($"Promo code {normalized} was not found.");

        var now = DateTimeOffset.UtcNow;
        if (!match.IsActive)
            throw new ValidationAppException($"{normalized} is turned off.");
        if (match.StartsAt is DateTimeOffset start && now < start)
            throw new ValidationAppException($"{normalized} is not active yet.");
        if (match.ExpiresAt is DateTimeOffset end && now > end)
            throw new ValidationAppException($"{normalized} expired.");
        if (match.MaxUses is int max && match.Uses >= max)
            throw new ValidationAppException($"{normalized} has been used up.");

        var forCart = hasCart && match.AppliesTo is "Pos" or "Both";
        var forRepair = hasRepair && match.AppliesTo is "Repair" or "Both";
        if (!forCart && !forRepair)
        {
            var where = match.AppliesTo switch
            {
                "Pos" => "counter sales",
                "Repair" => "repair payments",
                _ => "this sale"
            };
            throw new ValidationAppException($"{normalized} only applies to {where}.");
        }

        var label = match.Kind == "Amount"
            ? $"{match.Name} (−${match.Value:0.00})"
            : $"{match.Name} ({match.Value:0.##}%)";
        return new ResolvedPromoCode(match.Id, label, match.Kind, match.Value, forCart, forRepair);
    }

    public async Task ConsumeAsync(Guid id, Guid actorId, CancellationToken ct = default)
    {
        var list = (await LoadAsync(ct)).ToList();
        var index = list.FindIndex(c => c.Id == id);
        if (index < 0) return;
        var current = list[index];
        list[index] = current with { Uses = current.Uses + 1 };
        await DbSeed.SetSettingAsync(_db, SettingKeys.PromoCodes, list, actorId, ct);
        await _db.SaveChangesAsync(ct);
    }

    private async Task<List<PromoCodeDto>> LoadAsync(CancellationToken ct)
    {
        var stored = await DbSeed.GetSettingAsync<List<PromoCodeDto>?>(_db, SettingKeys.PromoCodes, null, ct);
        return stored ?? new List<PromoCodeDto>();
    }

    public static string NormalizeCode(string? code)
    {
        var trimmed = (code ?? string.Empty).Trim().ToUpperInvariant();
        if (trimmed.Length is < 2 or > 32)
            throw new ValidationAppException("Promo codes are 2–32 letters or numbers.");
        if (trimmed.Any(ch => !char.IsLetterOrDigit(ch) && ch is not '-' and not '_'))
            throw new ValidationAppException("Promo codes can only use letters, numbers, hyphen, and underscore.");
        return trimmed;
    }

    private static string NormalizeKind(string? kind) =>
        (kind ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "amount" or "fixed" or "$" => "Amount",
            "percent" or "%" => "Percent",
            _ => throw new ValidationAppException("Promo kind must be Percent or Amount.")
        };

    private static string NormalizeApplies(string? applies) =>
        (applies ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "pos" or "counter" or "till" => "Pos",
            "repair" or "repairs" or "job" => "Repair",
            "both" or "all" => "Both",
            _ => throw new ValidationAppException("Promo must apply to Pos, Repair, or Both.")
        };
}
