using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using WorkshopOS.Application.Abstractions;
using WorkshopOS.Application.Common;
using WorkshopOS.Contracts.Auth;
using WorkshopOS.Contracts.Common;
using WorkshopOS.Contracts.Operations;
using WorkshopOS.Domain.Entities;
using WorkshopOS.Domain.Enums;
using WorkshopOS.Infrastructure.Persistence;
using WorkshopOS.Infrastructure.Security;

namespace WorkshopOS.Infrastructure.Services;

public sealed class SystemClock : IClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}

public sealed class AuditService : IAuditService
{
    private readonly WorkshopDbContext _db;
    public AuditService(WorkshopDbContext db) => _db = db;

    public async Task WriteAsync(Guid? actorUserId, string action, string? entityType = null, string? entityId = null, object? oldValue = null, object? newValue = null, string? ip = null, string? userAgent = null, CancellationToken ct = default)
    {
        _db.AuditEvents.Add(new AuditEvent
        {
            ActorUserId = actorUserId,
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            OldValueJson = oldValue is null ? null : JsonSerializer.Serialize(oldValue),
            NewValueJson = newValue is null ? null : JsonSerializer.Serialize(newValue),
            Ip = ip,
            UserAgent = userAgent
        });
        await _db.SaveChangesAsync(ct);
    }

    public async Task<AuditSearchResponse> SearchAsync(
        string? action,
        Guid? actorUserId,
        DateTimeOffset? from,
        DateTimeOffset? to,
        int page,
        int pageSize,
        CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 200);
        var q = _db.AuditEvents.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(action))
        {
            var a = action.Trim().ToLowerInvariant();
            q = q.Where(e => e.Action.ToLower().Contains(a));
        }
        if (actorUserId is Guid uid)
            q = q.Where(e => e.ActorUserId == uid);
        if (from is DateTimeOffset f)
            q = q.Where(e => e.CreatedAt >= f);
        if (to is DateTimeOffset t)
            q = q.Where(e => e.CreatedAt <= t);

        var total = await q.CountAsync(ct);
        var rows = await q.OrderByDescending(e => e.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        var actorIds = rows.Where(r => r.ActorUserId is not null).Select(r => r.ActorUserId!.Value).Distinct().ToList();
        var names = await _db.Users.AsNoTracking()
            .Where(u => actorIds.Contains(u.Id))
            .Select(u => new { u.Id, u.DisplayName })
            .ToDictionaryAsync(u => u.Id, u => u.DisplayName, ct);

        var items = rows.Select(e => new AuditEventDto(
            e.Id,
            e.CreatedAt,
            e.ActorUserId,
            e.ActorUserId is Guid id && names.TryGetValue(id, out var n) ? n : null,
            e.Action,
            e.EntityType,
            e.EntityId,
            e.OldValueJson,
            e.NewValueJson,
            e.Ip)).ToList();

        return new AuditSearchResponse(items, total);
    }
}

public sealed class SetupService : ISetupService
{
    private readonly WorkshopDbContext _db;
    private readonly TokenService _tokens;
    private readonly IAuditService _audit;

    public SetupService(WorkshopDbContext db, TokenService tokens, IAuditService audit)
    {
        _db = db;
        _tokens = tokens;
        _audit = audit;
    }

    public async Task<SetupStatusDto> GetStatusAsync(CancellationToken ct = default)
    {
        var done = await DbSeed.GetSettingAsync(_db, SettingKeys.SetupCompleted, false, ct);
        return new SetupStatusDto(done, "WorkshopOS");
    }

    public async Task CompleteAsync(SetupRequest request, string? ip, CancellationToken ct = default)
    {
        if (await DbSeed.GetSettingAsync(_db, SettingKeys.SetupCompleted, false, ct))
            throw new ConflictAppException("Setup is already complete.");

        var problem = PasswordRules.Validate(request.OwnerPassword);
        if (problem is not null) throw new ValidationAppException(problem);
        if (string.IsNullOrWhiteSpace(request.BusinessName))
            throw new ValidationAppException("Business name is required.");
        if (string.IsNullOrWhiteSpace(request.OwnerEmail) || string.IsNullOrWhiteSpace(request.OwnerName))
            throw new ValidationAppException("Owner name and email are required.");

        await DbSeed.EnsureFoundationAsync(_db, ct);

        var ownerRole = await _db.Roles.SingleAsync(r => r.Key == "owner", ct);
        var location = new Location
        {
            Name = request.BusinessName.Trim(),
            Phone = request.Phone,
            Email = request.Email,
            AddressLine1 = request.AddressLine1,
            Suburb = request.Suburb,
            State = string.IsNullOrWhiteSpace(request.State) ? "VIC" : request.State,
            Postcode = request.Postcode,
            IsDefault = true
        };
        _db.Locations.Add(location);

        var email = request.OwnerEmail.Trim().ToLowerInvariant();
        if (await _db.Users.AnyAsync(u => u.NormalizedEmail == email.ToUpperInvariant(), ct))
            throw new ConflictAppException("A user with that email already exists.");

        var owner = new AppUser
        {
            Email = email,
            NormalizedEmail = email.ToUpperInvariant(),
            UserName = email,
            NormalizedUserName = email.ToUpperInvariant(),
            DisplayName = request.OwnerName.Trim(),
            RoleId = ownerRole.Id,
            Role = ownerRole,
            Location = location,
            IsOwner = true,
            Status = UserStatus.Active
        };
        owner.PasswordHash = _tokens.HashPassword(owner, request.OwnerPassword);
        if (!string.IsNullOrWhiteSpace(request.OwnerPin))
        {
            var pin = request.OwnerPin.Trim();
            if (pin.Length is < 4 or > 8 || !pin.All(char.IsDigit))
                throw new ValidationAppException("Owner PIN must be 4–8 digits.");
            owner.PinHash = _tokens.HashPassword(owner, pin);
        }
        _db.Users.Add(owner);
        await _db.SaveChangesAsync(ct);

        var profile = new BusinessProfileDto(
            request.BusinessName.Trim(),
            request.Phone,
            request.Email,
            request.Abn,
            request.AddressLine1,
            request.Suburb,
            location.State,
            request.Postcode,
            request.Website,
            string.IsNullOrWhiteSpace(request.AccentColour) ? "#0F766E" : request.AccentColour,
            request.GstRegistered,
            request.GstRate <= 0 ? 0.10m : request.GstRate,
            string.IsNullOrWhiteSpace(request.Currency) ? "AUD" : request.Currency,
            request.DefaultLabourRate <= 0 ? 110m : request.DefaultLabourRate);

        await DbSeed.SetSettingAsync(_db, SettingKeys.BusinessProfile, profile, owner.Id, ct);
        await DbSeed.SetSettingAsync(_db, SettingKeys.Gst, new { registered = profile.GstRegistered, rate = profile.GstRate, inclusive = true }, owner.Id, ct);
        await DbSeed.SetSettingAsync(_db, SettingKeys.FinanceDefaults, new { labourRate = profile.DefaultLabourRate, diagnosticFee = 89m }, owner.Id, ct);
        var pricingDefaults = PricingCalculator.DefaultSettings() with
        {
            Labour = PricingCalculator.DefaultSettings().Labour with
            {
                DefaultLabourFee = request.DefaultLabourRate > 0 ? Math.Min(request.DefaultLabourRate, 200m) : 50m
            },
            Tax = new TaxPricingDto(profile.GstRegistered, profile.GstRate <= 0 ? 0.10m : profile.GstRate, true)
        };
        // Seed labour default fee 50 as pricing default; business DefaultLabourRate remains hourly catalogue rate.
        pricingDefaults = pricingDefaults with
        {
            Labour = pricingDefaults.Labour with { DefaultLabourFee = 50m }
        };
        await DbSeed.SetSettingAsync(_db, SettingKeys.PricingSettings, pricingDefaults, owner.Id, ct);

        var style = WorkshopStyles.Normalize(request.WorkshopStyle);
        var styleDto = new WorkshopStyleSettingsDto(style, request.ShowBeginnerTips);
        await DbSeed.SetSettingAsync(_db, SettingKeys.WorkshopStyle, styleDto, owner.Id, ct);
        if (WorkshopStyles.IsHome(style))
            await SettingsService.ApplyHomeModuleVisibilityAsync(_db, owner.Id, ct);

        await DbSeed.SetSettingAsync(_db, SettingKeys.SetupCompleted, true, owner.Id, ct);
        await _audit.WriteAsync(owner.Id, "setup.completed", "Business", owner.Id.ToString(),
            newValue: new { style }, ip: ip, ct: ct);
    }

    public async Task<FactoryWipeResultDto> FactoryWipeAsync(
        Guid actorUserId,
        FactoryWipeRequest request,
        string? ip,
        CancellationToken ct = default)
    {
        var actor = await _db.Users.AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == actorUserId && u.ArchivedAt == null, ct)
            ?? throw new UnauthorizedAppException();

        if (!actor.IsOwner)
            throw new ForbiddenAppException("Only the shop owner can wipe the server.");

        if (request.ConfirmYesCount < 3)
            throw new ValidationAppException("Confirm wipe at least three times (Yes × 3).");

        var phrase = (request.ConfirmPhrase ?? string.Empty).Trim();
        if (!string.Equals(phrase, "WIPE", StringComparison.OrdinalIgnoreCase))
            throw new ValidationAppException("Type WIPE to confirm (exactly).");

        // Re-load tracked user for password check
        var owner = await _db.Users.FirstOrDefaultAsync(u => u.Id == actorUserId, ct)
            ?? throw new UnauthorizedAppException();
        if (!_tokens.VerifyPassword(owner, request.Password ?? string.Empty))
            throw new UnauthorizedAppException("Password incorrect — wipe cancelled.");

        // Snapshot for audit before destroy (best-effort; table is wiped next)
        await _audit.WriteAsync(actorUserId, "setup.factory_wipe_requested", "Business", actorUserId.ToString(),
            newValue: new { confirmYesCount = request.ConfirmYesCount }, ip: ip, ct: ct);

        var tableNames = _db.Model.GetEntityTypes()
            .Select(et => et.GetTableName())
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Cast<string>()
            .ToList();

        if (tableNames.Count == 0)
            throw new ConflictAppException("No tables found to wipe.");

        var joined = string.Join(", ", tableNames.Select(t => "\"" + t.Replace("\"", "\"\"") + "\""));
        // Use string concat (not FormattableString) so EF does not try to parameterize table names.
        await _db.Database.ExecuteSqlRawAsync(
            "TRUNCATE TABLE " + joined + " RESTART IDENTITY CASCADE",
            ct);
        _db.ChangeTracker.Clear();

        await DbSeed.EnsureFoundationAsync(_db, ct);

        var pairing = NewPairingCode();
        await DbSeed.SetSettingAsync(_db, SettingKeys.PairingCode, pairing, null, ct);
        await DbSeed.SetSettingAsync(_db, SettingKeys.SetupCompleted, false, null, ct);
        await _db.SaveChangesAsync(ct);

        // No users remain — write a system audit row without actor
        await _audit.WriteAsync(null, "setup.factory_wipe_completed", "Business", null,
            newValue: new { pairingCode = pairing }, ip: ip, ct: ct);

        return new FactoryWipeResultDto(
            true,
            "Server wiped. Complete setup again on this PC.",
            pairing,
            SetupRequired: true);
    }

    private static string NewPairingCode()
    {
        const string alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        var bytes = new byte[4];
        Random.Shared.NextBytes(bytes);
        var chars = new char[4];
        for (var i = 0; i < 4; i++)
            chars[i] = alphabet[bytes[i] % alphabet.Length];
        return $"WOS-{new string(chars)}";
    }
}

public sealed class AuthService : IAuthService
{
    private readonly WorkshopDbContext _db;
    private readonly TokenService _tokens;
    private readonly IAuditService _audit;
    private readonly JwtOptions _jwt;

    public AuthService(WorkshopDbContext db, TokenService tokens, IAuditService audit, Microsoft.Extensions.Options.IOptions<JwtOptions> jwt)
    {
        _db = db;
        _tokens = tokens;
        _audit = audit;
        _jwt = jwt.Value;
    }

    public async Task<AuthResponse> LoginAsync(LoginRequest request, string? ip, string? userAgent, CancellationToken ct = default)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        var user = await _db.Users.Include(u => u.Role).ThenInclude(r => r.Permissions)
            .FirstOrDefaultAsync(u => u.NormalizedEmail == email.ToUpperInvariant(), ct);

        var ok = user is not null && user.ArchivedAt is null && user.Status == UserStatus.Active && _tokens.VerifyPassword(user, request.Password);
        if (!ok || user is null)
        {
            await _audit.WriteAsync(null, "auth.login_failed", "User", email, ip: ip, userAgent: userAgent, ct: ct);
            throw new UnauthorizedAppException();
        }

        return await IssueSessionAsync(user, ip, userAgent, "auth.login", ct);
    }

    public async Task<AuthResponse> LoginWithPinAsync(PinLoginRequest request, string? ip, string? userAgent, CancellationToken ct = default)
    {
        var pin = (request.Pin ?? string.Empty).Trim();
        if (pin.Length is < 4 or > 8 || !pin.All(char.IsDigit))
            throw new UnauthorizedAppException();

        // Prefer the shop owner for single-PIN bench tablets; fall back to any active user with a PIN.
        var candidates = await _db.Users.Include(u => u.Role).ThenInclude(r => r.Permissions)
            .Where(u => u.ArchivedAt == null && u.Status == UserStatus.Active && u.PinHash != null)
            .OrderByDescending(u => u.IsOwner)
            .ThenBy(u => u.CreatedAt)
            .ToListAsync(ct);

        var user = candidates.FirstOrDefault(u => _tokens.VerifyPin(u, pin));
        if (user is null)
        {
            await _audit.WriteAsync(null, "auth.pin_login_failed", "User", "pin", ip: ip, userAgent: userAgent, ct: ct);
            throw new UnauthorizedAppException();
        }

        return await IssueSessionAsync(user, ip, userAgent, "auth.pin_login", ct);
    }

    public async Task SetPinAsync(Guid userId, SetPinRequest request, CancellationToken ct = default)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId && u.ArchivedAt == null, ct)
            ?? throw new UnauthorizedAppException();
        var pin = request.Pin?.Trim();
        if (string.IsNullOrEmpty(pin))
        {
            user.PinHash = null;
        }
        else
        {
            if (pin.Length is < 4 or > 8 || !pin.All(char.IsDigit))
                throw new ValidationAppException("PIN must be 4–8 digits.");
            user.PinHash = _tokens.HashPassword(user, pin);
        }
        user.UpdatedAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync(ct);
        await _audit.WriteAsync(userId, "auth.pin_set", "User", userId.ToString(), ct: ct);
    }

    private async Task<AuthResponse> IssueSessionAsync(
        AppUser user,
        string? ip,
        string? userAgent,
        string auditAction,
        CancellationToken ct)
    {
        user.LastLoginAt = DateTimeOffset.UtcNow;
        user.LastLoginIp = ip;
        var perms = GetPermissions(user);
        var (access, expires) = _tokens.CreateAccessToken(user, perms);
        var refresh = TokenService.CreateRefreshToken();
        _db.RefreshTokens.Add(new RefreshToken
        {
            UserId = user.Id,
            TokenHash = TokenService.HashToken(refresh),
            ExpiresAt = DateTimeOffset.UtcNow.AddDays(_jwt.RefreshTokenDays),
            CreatedByIp = ip
        });
        await _db.SaveChangesAsync(ct);
        await _audit.WriteAsync(user.Id, auditAction, "User", user.Id.ToString(), ip: ip, userAgent: userAgent, ct: ct);

        var business = await DbSeed.GetSettingAsync<BusinessProfileDto?>(_db, SettingKeys.BusinessProfile, null, ct);
        return new AuthResponse(access, refresh, expires, ToUserDto(user, perms, business));
    }

    public async Task<AuthResponse> RefreshAsync(string refreshToken, string? ip, CancellationToken ct = default)
    {
        var hash = TokenService.HashToken(refreshToken);
        var existing = await _db.RefreshTokens.Include(t => t.User).ThenInclude(u => u.Role).ThenInclude(r => r.Permissions)
            .FirstOrDefaultAsync(t => t.TokenHash == hash, ct);
        if (existing is null || !existing.IsActive || existing.User.Status != UserStatus.Active || existing.User.ArchivedAt is not null)
            throw new UnauthorizedAppException("Session expired. Sign in again.");

        existing.RevokedAt = DateTimeOffset.UtcNow;
        var user = existing.User;
        var perms = GetPermissions(user);
        var (access, expires) = _tokens.CreateAccessToken(user, perms);
        var next = TokenService.CreateRefreshToken();
        var nextHash = TokenService.HashToken(next);
        existing.ReplacedByTokenHash = nextHash;
        _db.RefreshTokens.Add(new RefreshToken
        {
            UserId = user.Id,
            TokenHash = nextHash,
            ExpiresAt = DateTimeOffset.UtcNow.AddDays(_jwt.RefreshTokenDays),
            CreatedByIp = ip
        });
        await _db.SaveChangesAsync(ct);
        var business = await DbSeed.GetSettingAsync<BusinessProfileDto?>(_db, SettingKeys.BusinessProfile, null, ct);
        return new AuthResponse(access, next, expires, ToUserDto(user, perms, business));
    }

    public async Task LogoutAsync(Guid userId, string? refreshToken, CancellationToken ct = default)
    {
        if (!string.IsNullOrWhiteSpace(refreshToken))
        {
            var hash = TokenService.HashToken(refreshToken);
            var row = await _db.RefreshTokens.FirstOrDefaultAsync(t => t.UserId == userId && t.TokenHash == hash, ct);
            if (row is not null) row.RevokedAt = DateTimeOffset.UtcNow;
        }
        else
        {
            var active = await _db.RefreshTokens.Where(t => t.UserId == userId && t.RevokedAt == null).ToListAsync(ct);
            foreach (var t in active) t.RevokedAt = DateTimeOffset.UtcNow;
        }
        await _db.SaveChangesAsync(ct);
        await _audit.WriteAsync(userId, "auth.logout", "User", userId.ToString(), ct: ct);
    }

    public async Task<UserDto> GetMeAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await _db.Users.Include(u => u.Role).ThenInclude(r => r.Permissions)
            .FirstOrDefaultAsync(u => u.Id == userId, ct) ?? throw new UnauthorizedAppException();
        var business = await DbSeed.GetSettingAsync<BusinessProfileDto?>(_db, SettingKeys.BusinessProfile, null, ct);
        return ToUserDto(user, GetPermissions(user), business);
    }

    public async Task ChangePasswordAsync(Guid userId, ChangePasswordRequest request, CancellationToken ct = default)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId && u.ArchivedAt == null, ct)
            ?? throw new UnauthorizedAppException();

        if (!_tokens.VerifyPassword(user, request.CurrentPassword ?? string.Empty))
            throw new ValidationAppException("Current password is incorrect.");

        var problem = PasswordRules.Validate(request.NewPassword);
        if (problem is not null) throw new ValidationAppException(problem);

        user.PasswordHash = _tokens.HashPassword(user, request.NewPassword);
        user.MustResetPassword = false;
        user.UpdatedAt = DateTimeOffset.UtcNow;
        await RevokeRefreshTokensAsync(user.Id, ct);
        await _db.SaveChangesAsync(ct);
        await _audit.WriteAsync(userId, "auth.password_change", "User", user.Id.ToString(), ct: ct);
    }

    private async Task RevokeRefreshTokensAsync(Guid userId, CancellationToken ct)
    {
        var active = await _db.RefreshTokens.Where(t => t.UserId == userId && t.RevokedAt == null).ToListAsync(ct);
        foreach (var t in active) t.RevokedAt = DateTimeOffset.UtcNow;
    }

    private static List<string> GetPermissions(AppUser user) =>
        user.IsOwner
            ? Domain.Security.PermissionKeys.AllKeys.ToList()
            : user.Role.Permissions.Select(p => p.PermissionKey).Distinct().ToList();

    private static UserDto ToUserDto(AppUser user, IReadOnlyList<string> perms, BusinessProfileDto? business) =>
        new(user.Id, user.Email, user.DisplayName, user.Role.Key, user.Role.Name, user.IsOwner, perms, user.Theme, business);
}

public sealed class SettingsService : ISettingsService
{
    private readonly WorkshopDbContext _db;
    private readonly IAuditService _audit;
    private readonly IIntegrationCredentialService _credentials;

    public SettingsService(WorkshopDbContext db, IAuditService audit, IIntegrationCredentialService credentials)
    {
        _db = db;
        _audit = audit;
        _credentials = credentials;
    }

    public Task<BusinessProfileDto> GetBusinessAsync(CancellationToken ct = default) =>
        DbSeed.GetSettingAsync(_db, SettingKeys.BusinessProfile, new BusinessProfileDto("Workshop", null, null, null, null, null, null, null, null, "#0F766E", true, 0.10m, "AUD", 110m), ct);

    public async Task<BusinessProfileDto> UpdateBusinessAsync(BusinessProfileDto profile, Guid actorId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(profile.Name)) throw new ValidationAppException("Business name is required.");
        var gstRate = profile.GstRate <= 0 ? 0.10m : profile.GstRate;
        profile = profile with { GstRate = gstRate };
        await DbSeed.SetSettingAsync(_db, SettingKeys.BusinessProfile, profile, actorId, ct);
        await DbSeed.SetSettingAsync(_db, SettingKeys.Gst,
            new { registered = profile.GstRegistered, rate = profile.GstRate, inclusive = profile.GstInclusive }, actorId, ct);

        // Keep pricing.settings Tax mirror in sync so quotes/preview always see the same GST.
        var pricing = await DbSeed.GetSettingAsync<PricingSettingsDto?>(_db, SettingKeys.PricingSettings, null, ct)
            ?? PricingCalculator.DefaultSettings();
        pricing = pricing with
        {
            Tax = new TaxPricingDto(profile.GstRegistered, profile.GstRate, profile.GstInclusive)
        };
        await DbSeed.SetSettingAsync(_db, SettingKeys.PricingSettings, pricing, actorId, ct);

        await _audit.WriteAsync(actorId, "settings.business.update", "Setting", SettingKeys.BusinessProfile, newValue: profile, ct: ct);
        return profile;
    }

    public async Task<IReadOnlyList<WorkshopOS.Contracts.Common.ModuleDto>> GetModulesAsync(CancellationToken ct = default)
    {
        var visibility = await DbSeed.GetSettingAsync(_db, SettingKeys.ModuleVisibility, new Dictionary<string, bool>(), ct);
        var style = await GetWorkshopStyleAsync(ct);
        var home = WorkshopStyles.IsHome(style.Style);
        // Custom PC Builds removed. POS defaults OFF until an admin enables it in Settings.
        WorkshopOS.Contracts.Common.ModuleDto[] modules =
        [
            new("dashboard", "Main", home ? "Home" : "Dashboard", 1, IsVisible(visibility, "dashboard"), true),
            new("repairs", "Main", "Repairs", 1, IsVisible(visibility, "repairs"), true),
            new("calendar", "Main", "Bookings", 1, IsVisible(visibility, "calendar"), true),
            new("customers", "Main", "Customers", 1, IsVisible(visibility, "customers"), true),
            new("quotes", "Main", "Quotes", 1, IsVisible(visibility, "quotes"), true),
            new("invoices", "Main", "Invoices", 1, IsVisible(visibility, "invoices"), true),
            new("expenses", "Main", "Expenses", 1, IsVisible(visibility, "expenses"), true),
            new("pos", "Main", "POS", 6, IsVisible(visibility, "pos", defaultVisible: false), true),
            new("inventory", "Main", home ? "Parts" : "Inventory", 1, IsVisible(visibility, "inventory"), true),
            new("purchasing", "Main", "Purchasing", 1, IsVisible(visibility, "purchasing"), true),
            new("used", "Main", "Refurbished", 1, IsVisible(visibility, "used"), true),
            new("donors", "Main", "Donors", 1, IsVisible(visibility, "donors"), true),
            new("loans", "Main", "Loaners", 1, false, true),
            new("warranty_claims", "Main", "Warranty claims", 1, IsVisible(visibility, "warranty_claims"), true),
            new("refunds", "Main", "Refunds", 1, IsVisible(visibility, "refunds"), true),
            new("website_inbox", "Main", "Website inbox", 1, IsVisible(visibility, "website_inbox"), true),
            new("fitment", "Main", "Part fitment", 1, IsVisible(visibility, "fitment"), true),
            new("reports", "Main", home ? "Money" : "Reports", 1, IsVisible(visibility, "reports"), true),
            new("ai", "More", "AI Analyst", 1, IsVisible(visibility, "ai"), true),
            new("knowledge", "More", "Knowledge", 1, IsVisible(visibility, "knowledge"), true),
            new("notifications", "System", "Notifications", 1, IsVisible(visibility, "notifications"), true),
            new("backups", "System", "Backups", 1, IsVisible(visibility, "backups"), true),
            new("users", "System", "Staff", 1, IsVisible(visibility, "users"), true),
            new("settings", "System", "Settings", 1, IsVisible(visibility, "settings"), true)
        ];
        return modules;
    }

    public Task<WorkshopStyleSettingsDto> GetWorkshopStyleAsync(CancellationToken ct = default) =>
        DbSeed.GetSettingAsync(_db, SettingKeys.WorkshopStyle,
            new WorkshopStyleSettingsDto(WorkshopStyles.FullShop, true), ct);

    public async Task<WorkshopStyleSettingsDto> UpdateWorkshopStyleAsync(
        UpdateWorkshopStyleRequest request, Guid actorId, CancellationToken ct = default)
    {
        var style = WorkshopStyles.Normalize(request.Style);
        var dto = new WorkshopStyleSettingsDto(style, request.ShowBeginnerTips);
        await DbSeed.SetSettingAsync(_db, SettingKeys.WorkshopStyle, dto, actorId, ct);

        if (WorkshopStyles.IsHome(style))
            await ApplyHomeModuleVisibilityAsync(_db, actorId, ct);
        else
            await ApplyFullShopModuleVisibilityAsync(_db, actorId, ct);

        await _audit.WriteAsync(actorId, "settings.workshop_style.update", "Setting", SettingKeys.WorkshopStyle,
            newValue: dto, ct: ct);
        return dto;
    }

    public async Task<HomeMoneySummaryDto> GetHomeMoneySummaryAsync(CancellationToken ct = default)
    {
        var now = DateTimeOffset.UtcNow;
        var monthStart = new DateTimeOffset(now.Year, now.Month, 1, 0, 0, 0, TimeSpan.Zero);
        var profile = await GetBusinessAsync(ct);

        var paid = await _db.Payments.AsNoTracking()
            .Where(p => p.PaidAt >= monthStart)
            .SumAsync(p => (decimal?)p.Amount, ct) ?? 0m;

        var outstanding = await _db.Invoices.AsNoTracking()
            .Where(i => i.ArchivedAt == null
                        && i.Status != "Cancelled"
                        && i.Status != "Draft"
                        && i.Total > i.AmountPaid)
            .SumAsync(i => (decimal?)(i.Total - i.AmountPaid), ct) ?? 0m;

        var partsCost = await _db.InventoryTransactions.AsNoTracking()
            .Include(t => t.Item)
            .Where(t => t.CreatedAt >= monthStart && t.QuantityDelta < 0)
            .SumAsync(t => (decimal?)(Math.Abs(t.QuantityDelta) * t.Item.Cost), ct) ?? 0m;

        var openJobs = await _db.RepairTickets.AsNoTracking()
            .Include(t => t.Status)
            .CountAsync(t => t.ArchivedAt == null && !t.Status.IsCompleted && !t.Status.IsCancelled, ct);

        var completed = await _db.RepairTickets.AsNoTracking()
            .Include(t => t.Status)
            .CountAsync(t => t.ArchivedAt == null && t.Status.IsCompleted && t.UpdatedAt >= monthStart, ct);

        return new HomeMoneySummaryDto(
            paid,
            outstanding,
            partsCost,
            paid - partsCost,
            openJobs,
            completed,
            string.IsNullOrWhiteSpace(profile.Currency) ? "AUD" : profile.Currency,
            monthStart.ToString("MMMM yyyy"));
    }

    /// <summary>Slim nav for home / side-hustle: jobs, customers, quotes, parts, money.</summary>
    internal static async Task ApplyHomeModuleVisibilityAsync(WorkshopDbContext db, Guid actorId, CancellationToken ct)
    {
        var homeOn = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "dashboard", "repairs", "calendar", "customers", "quotes", "inventory", "reports",
            "notifications", "backups", "settings"
        };
        var visibility = await DbSeed.GetSettingAsync(db, SettingKeys.ModuleVisibility, new Dictionary<string, bool>(), ct);
        foreach (var key in new[]
                 {
                     "dashboard", "repairs", "calendar", "customers", "quotes", "invoices", "expenses", "pos",
                     "inventory", "purchasing", "used", "donors", "loans", "warranty_claims", "refunds",
                     "website_inbox", "fitment", "reports", "ai", "knowledge", "notifications", "backups",
                     "users", "settings"
                 })
        {
            visibility[key] = homeOn.Contains(key);
        }
        await DbSeed.SetSettingAsync(db, SettingKeys.ModuleVisibility, visibility, actorId, ct);
    }

    /// <summary>Restore typical full-shop visibility (POS stays off until enabled).</summary>
    internal static async Task ApplyFullShopModuleVisibilityAsync(WorkshopDbContext db, Guid actorId, CancellationToken ct)
    {
        var visibility = await DbSeed.GetSettingAsync(db, SettingKeys.ModuleVisibility, new Dictionary<string, bool>(), ct);
        foreach (var key in new[]
                 {
                     "dashboard", "repairs", "calendar", "customers", "quotes", "invoices", "expenses",
                     "inventory", "purchasing", "used", "donors", "loans", "warranty_claims", "refunds",
                     "website_inbox", "fitment", "reports", "ai", "knowledge", "notifications", "backups",
                     "users", "settings"
                 })
        {
            visibility[key] = true;
        }
        visibility["pos"] = visibility.TryGetValue("pos", out var pos) && pos;
        visibility["loans"] = false;
        await DbSeed.SetSettingAsync(db, SettingKeys.ModuleVisibility, visibility, actorId, ct);
    }

    public async Task<IReadOnlyList<WorkshopOS.Contracts.Common.ModuleDto>> UpdateModulesAsync(
        UpdateModuleVisibilityRequest request, Guid actorId, CancellationToken ct = default)
    {
        var current = await DbSeed.GetSettingAsync(_db, SettingKeys.ModuleVisibility, new Dictionary<string, bool>(), ct);
        foreach (var (key, visible) in request.Visibility)
        {
            if (string.IsNullOrWhiteSpace(key)) continue;
            current[key.Trim().ToLowerInvariant()] = visible;
        }

        await DbSeed.SetSettingAsync(_db, SettingKeys.ModuleVisibility, current, actorId, ct);

        // Keep POS settings.Enabled in sync when pos visibility changes.
        if (current.TryGetValue("pos", out var posVisible))
        {
            var existingPos = await DbSeed.GetSettingAsync<PosSettingsStored?>(_db, SettingKeys.PosSettings, null, ct)
                ?? new PosSettingsStored(false, "None", null, null, null, null, null, DefaultDiscountPresets());
            if (existingPos.Enabled != posVisible)
            {
                await DbSeed.SetSettingAsync(_db, SettingKeys.PosSettings,
                    existingPos with { Enabled = posVisible }, actorId, ct);
            }
        }

        await _audit.WriteAsync(actorId, "settings.modules.update", "Setting", SettingKeys.ModuleVisibility, newValue: current, ct: ct);
        return await GetModulesAsync(ct);
    }

    public Task<PosSettingsDto> GetPosSettingsAsync(CancellationToken ct = default) =>
        GetPosSettingsInternalAsync(ct);

    public async Task<PosSettingsDto> UpdatePosSettingsAsync(UpdatePosSettingsRequest request, Guid actorId, CancellationToken ct = default)
    {
        var provider = NormalizeProvider(request.Provider);
        var existing = await DbSeed.GetSettingAsync<PosSettingsStored?>(_db, SettingKeys.PosSettings, null, ct)
            ?? new PosSettingsStored(false, "None", null, null, null, null, null, DefaultDiscountPresets());

        await _credentials.EnsureMigratedFromLegacySettingsAsync(ct);

        var clearSecrets = request.ClearApiKey;
        string? secretsJson = null;
        if (!string.IsNullOrWhiteSpace(request.ApiKey))
        {
            secretsJson = System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, string>
            {
                ["apiKey"] = request.ApiKey.Trim()
            });
        }

        var publicCfg = System.Text.Json.JsonSerializer.Serialize(new
        {
            enabled = request.Enabled,
            provider,
            merchantId = TrimOrNull(request.MerchantId),
            terminalId = TrimOrNull(request.TerminalId),
            providerLocationId = TrimOrNull(request.ProviderLocationId)
        });

        await _credentials.UpsertAsync(new WorkshopOS.Contracts.Finance.UpsertIntegrationCredentialRequest(
            "pos", "POS / payments", request.Enabled, publicCfg, secretsJson, clearSecrets), actorId, ct);

        var presets = NormalizeDiscountPresets(request.DiscountPresets ?? existing.DiscountPresets);

        // Never persist API keys in business_settings JSON — encrypted credentials store holds secrets.
        var stored = new PosSettingsStored(
            request.Enabled,
            provider,
            TrimOrNull(request.MerchantId),
            TrimOrNull(request.TerminalId),
            TrimOrNull(request.ProviderLocationId),
            ApiKey: null,
            TrimOrNull(request.ConnectionNotes),
            presets);

        await DbSeed.SetSettingAsync(_db, SettingKeys.PosSettings, stored, actorId, ct);

        var visibility = await DbSeed.GetSettingAsync(_db, SettingKeys.ModuleVisibility, new Dictionary<string, bool>(), ct);
        visibility["pos"] = request.Enabled;
        await DbSeed.SetSettingAsync(_db, SettingKeys.ModuleVisibility, visibility, actorId, ct);

        var secrets = await _credentials.GetSecretsMapAsync("pos", ct);
        var configured = secrets is not null && secrets.TryGetValue("apiKey", out var k) && !string.IsNullOrWhiteSpace(k);

        await _audit.WriteAsync(actorId, "settings.pos.update", "Setting", SettingKeys.PosSettings,
            newValue: new { stored.Enabled, stored.Provider, stored.MerchantId, stored.TerminalId, ApiKeyConfigured = configured },
            ct: ct);

        return ToPosDto(stored, configured);
    }

    private async Task<PosSettingsDto> GetPosSettingsInternalAsync(CancellationToken ct)
    {
        await _credentials.EnsureMigratedFromLegacySettingsAsync(ct);
        var stored = await DbSeed.GetSettingAsync<PosSettingsStored?>(_db, SettingKeys.PosSettings, null, ct);
        var secrets = await _credentials.GetSecretsMapAsync("pos", ct);
        var configured = secrets is not null && secrets.TryGetValue("apiKey", out var k) && !string.IsNullOrWhiteSpace(k)
                         || (stored is not null && !string.IsNullOrWhiteSpace(stored.ApiKey));

        if (stored is null)
        {
            var visibility = await DbSeed.GetSettingAsync(_db, SettingKeys.ModuleVisibility, new Dictionary<string, bool>(), ct);
            var enabled = visibility.TryGetValue("pos", out var v) && v;
            return new PosSettingsDto(enabled, "None", null, null, null, configured, null, DefaultDiscountPresets());
        }
        return ToPosDto(stored, configured);
    }

    private static PosSettingsDto ToPosDto(PosSettingsStored s, bool apiKeyConfigured) =>
        new(s.Enabled, s.Provider, s.MerchantId, s.TerminalId, s.ProviderLocationId,
            apiKeyConfigured, s.ConnectionNotes,
            NormalizeDiscountPresets(s.DiscountPresets));

    internal static IReadOnlyList<PosDiscountPresetDto> DefaultDiscountPresets() =>
    [
        new("staff", "Staff", 10m, true),
        new("family_friends", "Family & Friends", 15m, true),
        new("loyalty", "Loyalty", 5m, true),
        new("other", "Other (custom %)", 0m, true)
    ];

    private static IReadOnlyList<PosDiscountPresetDto> NormalizeDiscountPresets(IReadOnlyList<PosDiscountPresetDto>? presets)
    {
        if (presets is null || presets.Count == 0)
            return DefaultDiscountPresets();

        var cleaned = new List<PosDiscountPresetDto>();
        foreach (var p in presets)
        {
            if (string.IsNullOrWhiteSpace(p.Key) || string.IsNullOrWhiteSpace(p.Name)) continue;
            var pct = Math.Clamp(p.Percent, 0m, 100m);
            cleaned.Add(new PosDiscountPresetDto(
                p.Key.Trim().ToLowerInvariant().Replace(' ', '_'),
                p.Name.Trim(),
                Math.Round(pct, 2, MidpointRounding.AwayFromZero),
                p.IsActive));
        }
        return cleaned.Count == 0 ? DefaultDiscountPresets() : cleaned;
    }
    private static string NormalizeProvider(string? provider)
    {
        var p = (provider ?? "None").Trim();
        return p.ToLowerInvariant() switch
        {
            "none" or "" => "None",
            "manual" or "manualeftpos" or "manual_eftpos" => "ManualEftpos",
            "tyro" => "Tyro",
            "square" => "Square",
            "stripe" or "stripeterminal" or "stripe_terminal" => "StripeTerminal",
            "linkly" or "pc-eftpos" or "pceftpos" => "Linkly",
            _ => throw new ValidationAppException("Unknown payment provider. Use None, ManualEftpos, Tyro, Square, StripeTerminal, or Linkly.")
        };
    }

    private static string? TrimOrNull(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>Visibility map: missing key → defaultVisible (POS defaults off).</summary>
    private static bool IsVisible(Dictionary<string, bool> visibility, string key, bool defaultVisible = true) =>
        visibility.TryGetValue(key, out var visible) ? visible : defaultVisible;

    private sealed record PosSettingsStored(
        bool Enabled,
        string Provider,
        string? MerchantId,
        string? TerminalId,
        string? ProviderLocationId,
        string? ApiKey,
        string? ConnectionNotes,
        IReadOnlyList<PosDiscountPresetDto>? DiscountPresets = null);
}

public sealed class RoleService : IRoleService
{
    private readonly WorkshopDbContext _db;
    private readonly IAuditService _audit;
    public RoleService(WorkshopDbContext db, IAuditService audit)
    {
        _db = db;
        _audit = audit;
    }

    public async Task<IReadOnlyList<WorkshopOS.Contracts.Common.RoleDto>> ListRolesAsync(CancellationToken ct = default)
    {
        var roles = await _db.Roles.Include(r => r.Permissions).OrderBy(r => r.Name).ToListAsync(ct);
        return roles.Select(ToDto).ToList();
    }

    public Task<IReadOnlyList<WorkshopOS.Contracts.Common.PermissionDto>> ListPermissionsAsync(CancellationToken ct = default)
    {
        var list = Domain.Security.PermissionKeys.Catalogue
            .Select(p => new WorkshopOS.Contracts.Common.PermissionDto(p.Key, p.Group, p.Label))
            .ToList();
        return Task.FromResult<IReadOnlyList<WorkshopOS.Contracts.Common.PermissionDto>>(list);
    }

    public async Task<WorkshopOS.Contracts.Common.RoleDto> CreateAsync(
        WorkshopOS.Contracts.Common.CreateRoleRequest request, Guid actorId, CancellationToken ct = default)
    {
        var name = (request.Name ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(name))
            throw new ValidationAppException("Role name is required.");

        var key = NormalizeRoleKey(string.IsNullOrWhiteSpace(request.Key) ? name : request.Key);
        if (string.IsNullOrWhiteSpace(key) || key is "owner")
            throw new ValidationAppException("Choose a role key other than Owner.");
        if (await _db.Roles.AnyAsync(r => r.Key == key, ct))
            throw new ConflictAppException("A role with that key already exists.");

        var perms = SanitizePermissions(request.Permissions);
        var role = new AppRole
        {
            Key = key,
            Name = name,
            Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim(),
            IsSystem = false
        };
        _db.Roles.Add(role);
        await _db.SaveChangesAsync(ct);
        foreach (var perm in perms)
            _db.RolePermissions.Add(new RolePermission { RoleId = role.Id, PermissionKey = perm });
        await _db.SaveChangesAsync(ct);
        await _audit.WriteAsync(actorId, "role.create", "Role", role.Id.ToString(),
            newValue: new { role.Key, role.Name, Permissions = perms }, ct: ct);

        role = await _db.Roles.Include(r => r.Permissions).SingleAsync(r => r.Id == role.Id, ct);
        return ToDto(role);
    }

    public async Task<WorkshopOS.Contracts.Common.RoleDto> UpdateAsync(
        Guid id, WorkshopOS.Contracts.Common.UpdateRoleRequest request, Guid actorId, CancellationToken ct = default)
    {
        var role = await _db.Roles.Include(r => r.Permissions).FirstOrDefaultAsync(r => r.Id == id, ct)
            ?? throw new ValidationAppException("Role was not found.");
        if (string.Equals(role.Key, "owner", StringComparison.OrdinalIgnoreCase))
            throw new ValidationAppException("The Owner role cannot be edited.");

        if (!string.IsNullOrWhiteSpace(request.Name))
            role.Name = request.Name.Trim();
        if (request.Description is not null)
            role.Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();

        if (request.Permissions is not null)
        {
            var perms = SanitizePermissions(request.Permissions);
            if (string.Equals(role.Key, "administrator", StringComparison.OrdinalIgnoreCase) &&
                perms.Length < Domain.Security.PermissionKeys.AllKeys.Count)
            {
                // Allow trimming admin, but never leave it empty.
                if (perms.Length == 0)
                    throw new ValidationAppException("Administrator must keep at least one permission.");
            }
            _db.RolePermissions.RemoveRange(role.Permissions);
            foreach (var perm in perms)
                _db.RolePermissions.Add(new RolePermission { RoleId = role.Id, PermissionKey = perm });
        }

        await _db.SaveChangesAsync(ct);
        await _audit.WriteAsync(actorId, "role.update", "Role", role.Id.ToString(), newValue: request, ct: ct);
        role = await _db.Roles.Include(r => r.Permissions).SingleAsync(r => r.Id == role.Id, ct);
        return ToDto(role);
    }

    private static WorkshopOS.Contracts.Common.RoleDto ToDto(AppRole r) =>
        new(r.Id, r.Key, r.Name, r.Description,
            r.Permissions.Select(p => p.PermissionKey).OrderBy(x => x).ToArray(),
            r.IsSystem);

    private static string NormalizeRoleKey(string raw)
    {
        var sb = new System.Text.StringBuilder();
        foreach (var ch in raw.Trim().ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(ch)) sb.Append(ch);
            else if (ch is ' ' or '-' or '_') sb.Append('_');
        }
        var key = sb.ToString().Trim('_');
        while (key.Contains("__", StringComparison.Ordinal))
            key = key.Replace("__", "_", StringComparison.Ordinal);
        return key;
    }

    private static string[] SanitizePermissions(string[]? permissions) =>
        (permissions ?? [])
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Select(p => p.Trim())
            .Where(p => Domain.Security.PermissionKeys.AllKeys.Contains(p))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(p => p)
            .ToArray();
}

public sealed class StaffService : IStaffService
{
    private readonly WorkshopDbContext _db;
    private readonly TokenService _tokens;
    private readonly IAuditService _audit;

    public StaffService(WorkshopDbContext db, TokenService tokens, IAuditService audit)
    {
        _db = db;
        _tokens = tokens;
        _audit = audit;
    }

    public async Task<IReadOnlyList<StaffUserDto>> ListAsync(CancellationToken ct = default)
    {
        var users = await _db.Users.AsNoTracking()
            .Include(u => u.Role)
            .Where(u => u.ArchivedAt == null)
            .OrderBy(u => u.DisplayName)
            .ToListAsync(ct);
        return users.Select(ToDto).ToList();
    }

    public async Task<StaffUserDto> CreateAsync(CreateStaffUserRequest request, Guid actorId, CancellationToken ct = default)
    {
        var email = (request.Email ?? string.Empty).Trim().ToLowerInvariant();
        var display = (request.DisplayName ?? string.Empty).Trim();
        var roleKey = (request.RoleKey ?? string.Empty).Trim().ToLowerInvariant();

        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(display))
            throw new ValidationAppException("Email and display name are required.");
        if (string.IsNullOrWhiteSpace(roleKey) || roleKey == "owner")
            throw new ValidationAppException("Choose a role other than Owner. The shop owner is created during setup.");

        var problem = PasswordRules.Validate(request.Password);
        if (problem is not null) throw new ValidationAppException(problem);

        if (await _db.Users.AnyAsync(u => u.NormalizedEmail == email.ToUpperInvariant() && u.ArchivedAt == null, ct))
            throw new ConflictAppException("A user with that email already exists.");

        var role = await _db.Roles.FirstOrDefaultAsync(r => r.Key == roleKey, ct)
            ?? throw new ValidationAppException("Unknown role.");

        var locationId = await _db.Locations.AsNoTracking()
            .Where(l => l.IsDefault)
            .Select(l => (Guid?)l.Id)
            .FirstOrDefaultAsync(ct)
            ?? await _db.Locations.AsNoTracking().Select(l => (Guid?)l.Id).FirstOrDefaultAsync(ct);

        var user = new AppUser
        {
            Email = email,
            NormalizedEmail = email.ToUpperInvariant(),
            UserName = email,
            NormalizedUserName = email.ToUpperInvariant(),
            DisplayName = display,
            Phone = string.IsNullOrWhiteSpace(request.Phone) ? null : request.Phone.Trim(),
            RoleId = role.Id,
            Role = role,
            LocationId = locationId,
            IsOwner = false,
            Status = UserStatus.Active
        };
        user.PasswordHash = _tokens.HashPassword(user, request.Password);
        _db.Users.Add(user);
        await _db.SaveChangesAsync(ct);
        await _audit.WriteAsync(actorId, "staff.create", "User", user.Id.ToString(), newValue: new { user.Email, role.Key }, ct: ct);
        return ToDto(user);
    }

    public async Task<StaffUserDto> UpdateAsync(Guid id, UpdateStaffUserRequest request, Guid actorId, CancellationToken ct = default)
    {
        var user = await _db.Users.Include(u => u.Role)
            .FirstOrDefaultAsync(u => u.Id == id && u.ArchivedAt == null, ct)
            ?? throw new ValidationAppException("User was not found.");

        if (!string.IsNullOrWhiteSpace(request.DisplayName))
            user.DisplayName = request.DisplayName.Trim();

        if (request.Phone is not null)
            user.Phone = string.IsNullOrWhiteSpace(request.Phone) ? null : request.Phone.Trim();

        if (!string.IsNullOrWhiteSpace(request.RoleKey))
        {
            var roleKey = request.RoleKey.Trim().ToLowerInvariant();
            if (roleKey == "owner" || user.IsOwner)
                throw new ValidationAppException("Owner role cannot be reassigned through staff settings.");
            var role = await _db.Roles.FirstOrDefaultAsync(r => r.Key == roleKey, ct)
                ?? throw new ValidationAppException("Unknown role.");
            user.RoleId = role.Id;
            user.Role = role;
        }

        if (!string.IsNullOrWhiteSpace(request.Status))
        {
            if (!Enum.TryParse<UserStatus>(request.Status, ignoreCase: true, out var status))
                throw new ValidationAppException("Status must be Active or Suspended.");
            if (user.IsOwner && status != UserStatus.Active)
                throw new ValidationAppException("The owner account cannot be suspended.");
            user.Status = status;
        }

        user.UpdatedAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync(ct);
        await _audit.WriteAsync(actorId, "staff.update", "User", user.Id.ToString(), newValue: request, ct: ct);
        return ToDto(user);
    }

    public async Task ResetPasswordAsync(Guid id, ResetStaffPasswordRequest request, Guid actorId, CancellationToken ct = default)
    {
        var user = await _db.Users.Include(u => u.Role)
            .FirstOrDefaultAsync(u => u.Id == id && u.ArchivedAt == null, ct)
            ?? throw new ValidationAppException("User was not found.");

        var problem = PasswordRules.Validate(request.NewPassword);
        if (problem is not null) throw new ValidationAppException(problem);

        user.PasswordHash = _tokens.HashPassword(user, request.NewPassword);
        user.MustResetPassword = false;
        user.UpdatedAt = DateTimeOffset.UtcNow;

        var active = await _db.RefreshTokens.Where(t => t.UserId == user.Id && t.RevokedAt == null).ToListAsync(ct);
        foreach (var t in active) t.RevokedAt = DateTimeOffset.UtcNow;

        await _db.SaveChangesAsync(ct);
        await _audit.WriteAsync(actorId, "staff.password_reset", "User", user.Id.ToString(),
            newValue: new { user.Email }, ct: ct);
    }

    private static StaffUserDto ToDto(AppUser user) =>
        new(user.Id, user.Email, user.DisplayName, user.Phone, user.Role.Key, user.Role.Name,
            user.Status.ToString(), user.IsOwner, user.LastLoginAt, user.CreatedAt);
}

public sealed class SearchService : ISearchService
{
    private readonly WorkshopDbContext _db;
    public SearchService(WorkshopDbContext db) => _db = db;

    public async Task<WorkshopOS.Contracts.Common.SearchResponse> SearchAsync(string query, CancellationToken ct = default)
    {
        var q = query?.Trim() ?? string.Empty;
        var commands = MatchCommands(q);

        if (q.Length < 2)
        {
            return new WorkshopOS.Contracts.Common.SearchResponse(q,
            [
                new("Commands", commands),
                new("Repairs", Array.Empty<WorkshopOS.Contracts.Common.SearchHitDto>()),
                new("Customers", Array.Empty<WorkshopOS.Contracts.Common.SearchHitDto>()),
                new("Devices", Array.Empty<WorkshopOS.Contracts.Common.SearchHitDto>())
            ]);
        }

        var term = q.ToLowerInvariant();
        var repairs = await _db.RepairTickets.AsNoTracking()
            .Where(r => r.ArchivedAt == null && (
                r.TicketNumber.ToLower().Contains(term) ||
                r.Customer.DisplayName.ToLower().Contains(term) ||
                r.ReportedIssue.ToLower().Contains(term)))
            .OrderByDescending(r => r.CreatedAt).Take(8)
            .Select(r => new WorkshopOS.Contracts.Common.SearchHitDto(r.Id.ToString(), r.TicketNumber, r.Customer.DisplayName + " · " + r.Status.Name, $"/repairs/{r.Id}"))
            .ToListAsync(ct);

        var customers = await _db.Customers.AsNoTracking()
            .Where(c => c.ArchivedAt == null && (
                c.DisplayName.ToLower().Contains(term) ||
                (c.Phone != null && c.Phone.ToLower().Contains(term)) ||
                (c.Email != null && c.Email.ToLower().Contains(term))))
            .OrderBy(c => c.DisplayName).Take(8)
            .Select(c => new WorkshopOS.Contracts.Common.SearchHitDto(c.Id.ToString(), c.DisplayName, c.Phone ?? c.Email, $"/customers/{c.Id}"))
            .ToListAsync(ct);

        var devices = await _db.Devices.AsNoTracking()
            .Where(d => d.ArchivedAt == null && (
                d.Brand.ToLower().Contains(term) ||
                d.Model.ToLower().Contains(term) ||
                (d.Serial != null && d.Serial.ToLower().Contains(term)) ||
                (d.Imei != null && d.Imei.ToLower().Contains(term))))
            .OrderBy(d => d.Brand).Take(8)
            .Select(d => new WorkshopOS.Contracts.Common.SearchHitDto(d.Id.ToString(), (d.Brand + " " + d.Model).Trim(),
                (d.Imei ?? d.Serial ?? d.Customer.DisplayName), $"/customers/{d.CustomerId}"))
            .ToListAsync(ct);

        var invoices = await _db.Invoices.AsNoTracking()
            .Where(i => i.ArchivedAt == null && (
                i.Number.ToLower().Contains(term) ||
                i.Customer.DisplayName.ToLower().Contains(term)))
            .OrderByDescending(i => i.CreatedAt).Take(6)
            .Select(i => new WorkshopOS.Contracts.Common.SearchHitDto(i.Id.ToString(), i.Number,
                i.Customer.DisplayName + " · " + i.Status, "/invoices"))
            .ToListAsync(ct);

        var quotes = await _db.Quotes.AsNoTracking()
            .Where(x => x.ArchivedAt == null && (
                x.Number.ToLower().Contains(term) ||
                x.Customer.DisplayName.ToLower().Contains(term)))
            .OrderByDescending(x => x.CreatedAt).Take(6)
            .Select(x => new WorkshopOS.Contracts.Common.SearchHitDto(x.Id.ToString(), x.Number,
                x.Customer.DisplayName + " · " + x.Status, $"/quotes/{x.Id}"))
            .ToListAsync(ct);

        var products = await _db.InventoryItems.AsNoTracking()
            .Where(i => i.ArchivedAt == null && (
                i.Sku.ToLower().Contains(term) ||
                i.Name.ToLower().Contains(term) ||
                (i.Barcode != null && i.Barcode.ToLower().Contains(term))))
            .OrderBy(i => i.Name).Take(8)
            .Select(i => new WorkshopOS.Contracts.Common.SearchHitDto(i.Id.ToString(), i.Name,
                i.Sku + " · OH " + (i.QuantityOnHand - i.QuantityReserved), "/inventory"))
            .ToListAsync(ct);

        var bookings = await _db.Bookings.AsNoTracking()
            .Where(b => b.Status != "Cancelled" && (
                (b.Customer != null && b.Customer.DisplayName.ToLower().Contains(term)) ||
                (b.Notes != null && b.Notes.ToLower().Contains(term)) ||
                b.Type.ToLower().Contains(term)))
            .OrderByDescending(b => b.StartsAt).Take(6)
            .Select(b => new WorkshopOS.Contracts.Common.SearchHitDto(b.Id.ToString(),
                b.Type + " · " + b.StartsAt.ToString("g"),
                b.Customer != null ? b.Customer.DisplayName : b.Notes, "/calendar"))
            .ToListAsync(ct);

        var used = await _db.UsedDevices.AsNoTracking()
            .Where(u => u.ArchivedAt == null && (
                u.Summary.ToLower().Contains(term) ||
                (u.Serial != null && u.Serial.ToLower().Contains(term)) ||
                (u.Imei != null && u.Imei.ToLower().Contains(term)) ||
                (u.Brand != null && u.Brand.ToLower().Contains(term))))
            .OrderByDescending(u => u.CreatedAt).Take(6)
            .Select(u => new WorkshopOS.Contracts.Common.SearchHitDto(u.Id.ToString(), u.Summary,
                u.Status + (u.Imei != null ? " · " + u.Imei : ""), "/used"))
            .ToListAsync(ct);

        var suppliers = await _db.Suppliers.AsNoTracking()
            .Where(s => s.ArchivedAt == null && (
                s.Name.ToLower().Contains(term) ||
                (s.Email != null && s.Email.ToLower().Contains(term))))
            .OrderBy(s => s.Name).Take(6)
            .Select(s => new WorkshopOS.Contracts.Common.SearchHitDto(s.Id.ToString(), s.Name, s.Email, "/purchasing"))
            .ToListAsync(ct);

        var staff = await _db.Users.AsNoTracking()
            .Where(u => u.ArchivedAt == null && (
                u.DisplayName.ToLower().Contains(term) ||
                u.Email.ToLower().Contains(term)))
            .OrderBy(u => u.DisplayName).Take(6)
            .Select(u => new WorkshopOS.Contracts.Common.SearchHitDto(u.Id.ToString(), u.DisplayName, u.Email, "/settings/users"))
            .ToListAsync(ct);

        return new WorkshopOS.Contracts.Common.SearchResponse(q,
        [
            new("Commands", commands),
            new("Repairs", repairs),
            new("Customers", customers),
            new("Devices", devices),
            new("Invoices", invoices),
            new("Quotes", quotes),
            new("Products", products),
            new("Bookings", bookings),
            new("Refurbished", used),
            new("Suppliers", suppliers),
            new("Staff", staff)
        ]);
    }

    private static IReadOnlyList<WorkshopOS.Contracts.Common.SearchHitDto> MatchCommands(string q)
    {
        (string Id, string Title, string Route, string[] Aliases)[] all =
        [
            ("cmd:new-repair", "New Repair", "/repairs/new", ["new repair", "repair", "ticket", "intake"]),
            ("cmd:new-customer", "New Customer", "/customers/new", ["new customer", "customer", "add customer"]),
            ("cmd:new-booking", "New Booking", "/calendar", ["new booking", "booking", "appointment", "calendar"]),
            ("cmd:create-quote", "Create Quote", "/quotes", ["create quote", "quote", "new quote"]),
            ("cmd:create-invoice", "Create Invoice", "/invoices", ["create invoice", "invoice"]),
            ("cmd:pos", "Open POS", "/pos", ["pos", "point of sale", "register", "till", "checkout"]),
            ("cmd:special-order", "Special Order (Purchasing)", "/purchasing", ["special order", "purchase", "po"]),
            ("cmd:trade-in", "Trade-In / Refurbished", "/used", ["trade-in", "trade in", "buyback", "refurbished"]),
            ("cmd:stock", "Stock Adjustment", "/inventory", ["stock", "inventory", "adjust", "sku"])
        ];
        if (string.IsNullOrWhiteSpace(q))
            return all.Take(6).Select(c => new WorkshopOS.Contracts.Common.SearchHitDto(c.Id, c.Title, "Command", c.Route)).ToList();
        var term = q.Trim().ToLowerInvariant();
        return all
            .Where(c => c.Title.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                        c.Aliases.Any(a => a.Contains(term) || term.Contains(a)))
            .Select(c => new WorkshopOS.Contracts.Common.SearchHitDto(c.Id, c.Title, "Command", c.Route))
            .ToList();
    }
}
