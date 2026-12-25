using System.Text;
using WeCan.Domain.Features.Events;
using Xunit;

namespace WeCan.Domain.Tests;

public sealed class VenueCorrectionTests
{
    [Theory]
    [InlineData("The boat house", "The Boat-House.")]
    [InlineData("the  boat house , lakeside", "The Boat House (Lakeside)")]
    [InlineData("Himalayan Java, Thamel", "HIMALAYAN JAVA - Thamel")]
    [InlineData("Community Hall North Gate", "Community hall, north gate")]
    [InlineData("Hall 2, Lakeside", "Hall-2 Lakeside")]
    [InlineData("Hall 2B", "Hall 2 b")]
    [InlineData("Gate 1/2", "Gate 1, 2")]
    [InlineData("Ｈａｌｌ ２", "Hall 2")]
    [InlineData("पोखरा सभागृह", "पोखरा सभा गृह")]
    [InlineData("सभागृह उत्तरी ढोका", "सभागृह, उत्तरी ढोका।")]
    [InlineData(null, null)]
    public void AnotherWayOfWritingItIsTheSameVenue(string? approved, string? wanted)
    {
        Assert.True(VenueCorrection.Is(approved, wanted));
        Assert.True(VenueCorrection.Is(wanted, approved));
    }

    // The invisible joiners of Nepali only change how letters are drawn.
    [Fact]
    public void AJoinerIsTheSameVenue() => Assert.True(VenueCorrection.Is("पश्चिम गेट", "पश्\u200dचिम गेट"));

    [Fact]
    public void AnotherFormOfTheSameLettersIsTheSameVenue() =>
        Assert.True(VenueCorrection.Is("Café 7", "Café 7".Normalize(NormalizationForm.FormD)));

    [Theory]
    [InlineData("north", "south")]
    [InlineData("east", "west")]
    [InlineData("northeast", "northwest")]
    [InlineData("left", "right")]
    [InlineData("upper", "lower")]
    [InlineData("inner", "outer")]
    [InlineData("front", "back")]
    [InlineData("first", "third")]
    [InlineData("gate", "exit")]
    [InlineData("hall", "mall")]
    [InlineData("uttar", "dakshin")]
    [InlineData("purba", "paschim")]
    [InlineData("mathi", "tala")]
    [InlineData("उत्तर", "दक्षिण")]
    [InlineData("उत्तरी", "दक्षिणी")]
    [InlineData("पूर्व", "पश्चिम")]
    [InlineData("पूर्वी", "पश्चिमी")]
    [InlineData("दायाँ", "बायाँ")]
    [InlineData("माथिल्लो", "तल्लो")]
    [InlineData("भित्री", "बाहिरी")]
    [InlineData("अगाडि", "पछाडि")]
    [InlineData("पहिलो", "दोस्रो")]
    [InlineData("ढोका", "गेट")]
    [InlineData("प्रवेशद्वार", "निकासद्वार")]
    public void AnotherDirectionOrEntranceIsAnotherVenue(string word, string other)
    {
        Assert.False(VenueCorrection.Is($"Community Hall, {word} side", $"Community Hall, {other} side"));
        Assert.False(VenueCorrection.Is($"सामुदायिक सभागृह {other} तर्फ", $"सामुदायिक सभागृह {word} तर्फ"));
    }

    [Theory]
    [InlineData("The boat house", "The old bridge")]
    [InlineData("The boat house", "The boat house, north side")]
    [InlineData("The boat house, north side", "The boat house")]
    [InlineData("North gate, east hall", "East gate, north hall")]
    [InlineData("Hall 2, Lakeside", "Hall 3, Lakeside")]
    [InlineData("Hall 1, 2", "Hall 12")]
    [InlineData("House 12/3", "House 1/23")]
    [InlineData("Floor -1", "Floor 1")]
    [InlineData("Floor −1", "Floor 1")]
    [InlineData("Gate →", "Gate ←")]
    [InlineData("Hall २, Lakeside", "Hall ३, Lakeside")]
    [InlineData("Community hall, gate A", "Community hall, gate B")]
    [InlineData("सामुदायिक भवन, गेट क", "सामुदायिक भवन, गेट ख")]
    [InlineData("Java", "Lava")]
    // Nobody can tell a wrong letter from another name, so a corrected spelling waits as well.
    [InlineData("Himalayan Java, Thamel", "Himalyan Java, Thamel")]
    [InlineData("The boat house", null)]
    [InlineData(null, "The boat house")]
    public void AnythingElseIsAnotherVenue(string? approved, string? wanted) =>
        Assert.False(VenueCorrection.Is(approved, wanted));
}
