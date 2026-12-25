using WeCan.Domain.Features.Events;
using Xunit;

namespace WeCan.Domain.Tests;

public sealed class VenueCorrectionTests
{
    [Theory]
    [InlineData("The boat house", "The Boat-House.")]
    [InlineData("The boat house", "The boat hose")]
    [InlineData("Himalayan Java, Thamel", "Himalyan Java Thamel")]
    [InlineData("Hall 2, Lakeside", "Hall 2 Lakeside")]
    [InlineData("पोखरा सभागृह", "पोखरा सभा गृह")]
    [InlineData(null, null)]
    public void ASmallCorrectionIsTheSameVenue(string? approved, string? wanted) =>
        Assert.True(VenueCorrection.Is(approved, wanted));

    [Theory]
    [InlineData("The boat house", "The old bridge")]
    [InlineData("The boat house", "The boat house, north side")]
    [InlineData("Hall 2, Lakeside", "Hall 3, Lakeside")]
    [InlineData("Hall २, Lakeside", "Hall ३, Lakeside")]
    [InlineData("Community hall, gate A", "Community hall, gate B")]
    [InlineData("Java", "Lava")]
    [InlineData("The boat house", null)]
    [InlineData(null, "The boat house")]
    public void AnythingElseIsAnotherVenue(string? approved, string? wanted) =>
        Assert.False(VenueCorrection.Is(approved, wanted));
}
