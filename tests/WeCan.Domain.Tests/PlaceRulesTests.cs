using WeCan.Domain.Features.Places;
using Xunit;

namespace WeCan.Domain.Tests;

/// <summary>Codes and limits of places.</summary>
public sealed class PlaceRulesTests
{
    [Fact]
    public void AStateIsReadByItsExactCode()
    {
        Assert.All(Enum.GetValues<PlaceState>(), state => Assert.Equal(state, PlaceRules.State(PlaceRules.Code(state))));
        Assert.Null(PlaceRules.State("Listed"));
        Assert.Null(PlaceRules.State(null));
        Assert.Equal(["openstreetmap", "wecan"], Enum.GetValues<PlaceSource>().Select(PlaceRules.Code));
    }

    [Fact]
    public void AnOriginIsReadByItsExactCode()
    {
        Assert.All(Enum.GetValues<PlacePhotoOrigin>(),
            origin => Assert.Equal(origin, PlaceRules.PhotoOrigin(PlaceRules.Code(origin))));
        Assert.Null(PlaceRules.PhotoOrigin("google_maps"));
        Assert.Null(PlaceRules.PhotoOrigin(null));
    }

    [Theory]
    [InlineData(" https://example.com/a b ", "https://example.com/a%20b")]
    [InlineData("http://example.com", null)]
    [InlineData("javascript:alert(1)", null)]
    [InlineData("https://user@example.com", null)]
    [InlineData("https://localhost/a", null)]
    [InlineData("https://127.0.0.1/a", null)]
    [InlineData("/a", null)]
    [InlineData(null, null)]
    public void ACreditLinksToAPublicHttpsPage(string? address, string? expected) =>
        Assert.Equal(expected, PlaceRules.CreditUrl(address));

    [Theory]
    [InlineData(90, 180, true)]
    [InlineData(-90, -180, true)]
    [InlineData(90.1, 0, false)]
    [InlineData(0, -180.1, false)]
    public void APositionLiesOnTheEarth(double latitude, double longitude, bool isPosition) =>
        Assert.Equal(isPosition, PlaceRules.IsPosition((decimal)latitude, (decimal)longitude));
}
