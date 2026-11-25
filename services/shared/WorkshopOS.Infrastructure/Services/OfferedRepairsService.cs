using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using WorkshopOS.Application.Abstractions;
using WorkshopOS.Contracts.Operations;
using WorkshopOS.Infrastructure.Persistence;

namespace WorkshopOS.Infrastructure.Services;

public sealed class OfferedRepairsService : IOfferedRepairsService
{
    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private readonly WorkshopDbContext _db;
    private readonly IAuditService _audit;

    public OfferedRepairsService(WorkshopDbContext db, IAuditService audit)
    {
        _db = db;
        _audit = audit;
    }

    public async Task<OfferedRepairsDto> GetAsync(CancellationToken ct = default)
    {
        return await DbSeed.GetSettingAsync(
            _db, SettingKeys.OfferedRepairs, new OfferedRepairsDto(Array.Empty<OfferedDeviceDto>()), ct);
    }

    public async Task<OfferedRepairsDto> SaveAsync(OfferedRepairsDto request, Guid actorId, CancellationToken ct = default)
    {
        var devices = (request.Devices ?? Array.Empty<OfferedDeviceDto>())
            .Where(d => !string.IsNullOrWhiteSpace(d.Brand) && !string.IsNullOrWhiteSpace(d.Model))
            .Select(d => new OfferedDeviceDto(
                d.Brand.Trim(),
                d.Model.Trim(),
                (d.ServiceIds ?? Array.Empty<Guid>()).Distinct().ToList()))
            .ToList();

        var known = await _db.ServicePricings.AsNoTracking()
            .Where(s => s.ArchivedAt == null)
            .Select(s => s.Id)
            .ToListAsync(ct);
        var knownSet = known.ToHashSet();
        devices = devices
            .Select(d => new OfferedDeviceDto(d.Brand, d.Model, d.ServiceIds.Where(knownSet.Contains).ToList()))
            .ToList();

        var saved = new OfferedRepairsDto(devices);
        await DbSeed.SetSettingAsync(_db, SettingKeys.OfferedRepairs, saved, actorId, ct);
        await _audit.WriteAsync(actorId, "offered-repairs.save", "Setting", SettingKeys.OfferedRepairs, ct: ct);
        return saved;
    }

    public async Task<OfferedDeviceServicesDto> ForDeviceAsync(string? brand, string? model, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(brand) || string.IsNullOrWhiteSpace(model))
            return new OfferedDeviceServicesDto(false, Array.Empty<CatalogueServiceDto>());

        var all = await GetAsync(ct);
        var devices = all.Devices ?? Array.Empty<OfferedDeviceDto>();
        var match = devices.FirstOrDefault(d =>
            string.Equals(d.Brand, brand.Trim(), StringComparison.OrdinalIgnoreCase) &&
            string.Equals(d.Model, model.Trim(), StringComparison.OrdinalIgnoreCase));
        if (match is null)
            return new OfferedDeviceServicesDto(false, Array.Empty<CatalogueServiceDto>());

        if (match.ServiceIds.Count == 0)
            return new OfferedDeviceServicesDto(true, Array.Empty<CatalogueServiceDto>());

        var ids = match.ServiceIds.ToHashSet();
        var rows = await _db.ServicePricings.AsNoTracking()
            .Include(s => s.ServiceCategory)
            .Where(s => s.ArchivedAt == null && s.IsActive && ids.Contains(s.Id))
            .OrderBy(s => s.SortOrder).ThenBy(s => s.Name)
            .ToListAsync(ct);
        return new OfferedDeviceServicesDto(true, rows.Select(ServiceCatalogueService.MapService).ToList());
    }
}
