using WeCan.Domain.Features.Profiles;
using Xunit;

namespace WeCan.Domain.Tests;

public sealed class BioTests
{
    private const string Plain = "I enjoy trekking and good coffee.";

    [Fact]
    public void LengthIsCountedInVisibleCharacters()
    {
        Assert.Null(Bio.TryCreate(new string('a', Bio.MinLength - 1)));
        Assert.NotNull(Bio.TryCreate(new string('a', Bio.MinLength)));
        Assert.NotNull(Bio.TryCreate(new string('a', Bio.MaxLength)));
        Assert.Null(Bio.TryCreate(new string('a', Bio.MaxLength + 1)));

        // A family emoji is one visible character made of several joined ones.
        Assert.Null(Bio.TryCreate(string.Concat(Enumerable.Repeat("👨‍👩‍👧", Bio.MinLength - 1))));
        Assert.NotNull(Bio.TryCreate(string.Concat(Enumerable.Repeat("👨‍👩‍👧", Bio.MinLength))));
    }

    [Fact]
    public void PaddingAndStackedMarksDoNotCheatTheLimits()
    {
        Assert.Null(Bio.TryCreate("hello" + new string(' ', 30) + "you"));
        Assert.Null(Bio.TryCreate(new string('a', Bio.MinLength) + new string('\u0301', Bio.StoredMaxLength)));
    }

    [Fact]
    public void TextIsTrimmedAndLineBreaksAreMadeEqual() =>
        Assert.Equal("I enjoy trekking.\nCoffee after.", Bio.TryCreate("  I enjoy trekking.\r\nCoffee after. ")!.Value);

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    [InlineData("I enjoy trekking \u202E and coffee.")]
    [InlineData("I enjoy trekking \u200B and coffee.")]
    [InlineData("I enjoy trekking \0 and coffee.")]
    [InlineData("I enjoy trekking \t and coffee.")]
    [InlineData("I enjoy trekking \uD800 and coffee.")]
    [InlineData("I enjoy trekking \uE000 and coffee.")]
    public void InvisibleAndBrokenCharactersAreRefused(string? text) => Assert.Null(Bio.TryCreate(text));

    [Theory]
    [InlineData(Plain)]
    [InlineData("मलाई पदयात्रा, चिया र नयाँ साथी मन पर्छ।")]
    [InlineData("Living in Pokhara from 2019-2024, now in Kathmandu.")]
    [InlineData("Ran 5 km, 10 km and 21 km races. Next is 42 km!")]
    [InlineData("Born to hike.me and my dog love the hills.")]
    [InlineData("Looking for 2-3 people to play 5 a side football.")]
    [InlineData("I work 9.30 to 5.30 and write C#/.NET code all day.")]
    public void OrdinaryTextIsNotTakenForContactDetails(string text) =>
        Assert.False(Bio.TryCreate(text)!.HasContactDetails());

    [Theory]
    [InlineData("Call me on 9841234567 after six.")]
    [InlineData("Call me on +977 98-4123-4567 after six.")]
    [InlineData("Call me on (01) 423 4567 8 after six.")]
    [InlineData("Call me on 9 8 4 1 2 3 4 5 6 7 after six.")]
    [InlineData("मलाई ९८४१२३४५६७ मा फोन गर्नुहोस्।")]
    [InlineData("Call me on ９８４１２３４５６７ after six.")]
    [InlineData("Call me on 98\u200D41\u200C234567 after six.")]
    [InlineData("Write to asha@example.com any time.")]
    [InlineData("Write to asha @ example.com any time.")]
    [InlineData("See https://example.org for my photos.")]
    [InlineData("See WWW.Example.travel for my photos.")]
    [InlineData("My photos are on example.com.np today.")]
    [InlineData("Find me at t.me/asha for a chat.")]
    [InlineData("Find me at instagram．com for a chat.")]
    public void ContactDetailsAreFound(string text) => Assert.True(Bio.TryCreate(text)!.HasContactDetails());
}
