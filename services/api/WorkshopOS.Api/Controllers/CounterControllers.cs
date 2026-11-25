using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WorkshopOS.Application.Abstractions;
using WorkshopOS.Contracts.Operations;

namespace WorkshopOS.Api.Controllers;

[ApiController]
[Route("api/offered-repairs")]
public sealed class OfferedRepairsController : ControllerBase
{
    private readonly IOfferedRepairsService _offered;
    public OfferedRepairsController(IOfferedRepairsService offered) => _offered = offered;

    [HttpGet]
    [Authorize(Policy = "perm:tickets.view")]
    public Task<OfferedRepairsDto> Get(CancellationToken ct) => _offered.GetAsync(ct);

    [HttpGet("for-device")]
    [Authorize(Policy = "perm:tickets.view")]
    public Task<OfferedDeviceServicesDto> ForDevice([FromQuery] string? brand, [FromQuery] string? model, CancellationToken ct) =>
        _offered.ForDeviceAsync(brand, model, ct);

    [HttpPut]
    [Authorize(Policy = "perm:settings.manage")]
    public Task<OfferedRepairsDto> Save([FromBody] OfferedRepairsDto request, CancellationToken ct) =>
        _offered.SaveAsync(request, UserId(), ct);

    private Guid UserId() => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub")!);
}

[ApiController]
[Route("api/counter")]
public sealed class CounterController : ControllerBase
{
    private readonly IShopFloorService _floor;
    public CounterController(IShopFloorService floor) => _floor = floor;

    [HttpGet("lookup")]
    [Authorize(Policy = "perm:tickets.view")]
    public Task<RepairLookupDto> Lookup([FromQuery] string code, CancellationToken ct) =>
        _floor.LookupAsync(code, ct);

    [HttpGet("repairs/{id:guid}/pickup")]
    [Authorize(Policy = "perm:tickets.view")]
    public Task<PickupBalanceDto> Pickup(Guid id, CancellationToken ct) =>
        _floor.PickupAsync(id, ct);

    [HttpPost("repairs/{id:guid}/tray")]
    [Authorize(Policy = "perm:tickets.edit")]
    public Task<PickupBalanceDto> Tray(Guid id, [FromBody] SetTrayRequest request, CancellationToken ct) =>
        _floor.SetTrayAsync(id, request.TrayCode, UserId(), ct);

    [HttpPost("repairs/{id:guid}/handover")]
    [Authorize(Policy = "perm:tickets.edit")]
    public Task<PickupBalanceDto> Handover(Guid id, CancellationToken ct) =>
        _floor.HandoverAsync(id, UserId(), ct);

    [HttpPost("repairs/{id:guid}/ready-message")]
    [Authorize(Policy = "perm:tickets.edit")]
    public Task<ReadyMessageDto> Ready(Guid id, CancellationToken ct) =>
        _floor.SendReadyAsync(id, UserId(), ct);

    [HttpGet("repairs/{id:guid}/messages")]
    [Authorize(Policy = "perm:tickets.view")]
    public Task<IReadOnlyList<ShopMessageDto>> Messages(Guid id, CancellationToken ct) =>
        _floor.MessagesAsync(id, ct);

    [HttpPost("quotes/{quoteId:guid}/lines/{lineId:guid}/received")]
    [Authorize(Policy = "perm:quotes.manage")]
    public async Task<IActionResult> Received(Guid quoteId, Guid lineId, CancellationToken ct)
    {
        await _floor.MarkPartReceivedAsync(quoteId, lineId, UserId(), ct);
        return NoContent();
    }

    private Guid UserId() => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub")!);
}
