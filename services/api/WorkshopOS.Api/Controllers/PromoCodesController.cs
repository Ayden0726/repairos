using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WorkshopOS.Application.Abstractions;
using WorkshopOS.Contracts.Operations;

namespace WorkshopOS.Api.Controllers;

[ApiController]
[Route("api/promos")]
[Authorize]
public sealed class PromoCodesController : ControllerBase
{
    private readonly IPromoCodeService _promos;
    public PromoCodesController(IPromoCodeService promos) => _promos = promos;

    [HttpGet]
    [Authorize(Policy = "perm:settings.manage")]
    public Task<IReadOnlyList<PromoCodeDto>> List(CancellationToken ct) => _promos.ListAsync(ct);

    [HttpPut]
    [Authorize(Policy = "perm:settings.manage")]
    public Task<IReadOnlyList<PromoCodeDto>> Replace([FromBody] ReplacePromoCodesRequest request, CancellationToken ct) =>
        _promos.ReplaceAsync(request, UserId(), ct);

    private Guid UserId() => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub")!);
}
