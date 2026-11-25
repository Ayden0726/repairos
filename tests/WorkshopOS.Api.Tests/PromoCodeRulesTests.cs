using FluentAssertions;
using WorkshopOS.Application.Common;
using WorkshopOS.Infrastructure.Services;

namespace WorkshopOS.Api.Tests;

public sealed class PromoCodeRulesTests
{
    [Theory]
    [InlineData("summer10", "SUMMER10")]
    [InlineData("  mate_5 ", "MATE_5")]
    public void Normalize_uppercases_and_trims(string raw, string expected) =>
        PromoCodeService.NormalizeCode(raw).Should().Be(expected);

    [Theory]
    [InlineData("")]
    [InlineData("A")]
    [InlineData("has space")]
    public void Normalize_rejects_bad_codes(string raw)
    {
        var act = () => PromoCodeService.NormalizeCode(raw);
        act.Should().Throw<ValidationAppException>();
    }
}
