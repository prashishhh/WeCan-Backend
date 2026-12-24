using WeCan.Domain.Features.Safety;
using Xunit;

namespace WeCan.Domain.Tests;

public sealed class BannedWordListTests
{
    // Harmless stand-ins with the same shapes as real entries: a word, a phrase, a Nepali word and a short word.
    private static readonly BannedWordList List = new(["turnip", "cold soup", "मूली", "ham", "--"]);

    [Theory]
    [InlineData("I sell TURNIP here")]
    [InlineData("Turnip!")]
    [InlineData("t u r n i p")]
    [InlineData("T.u-r_n*i p")]
    [InlineData("ｔｕｒｎｉｐ")]
    [InlineData("túrnïp")]
    [InlineData("tur\u200Dnip")]
    [InlineData("Free cold   SOUP today")]
    [InlineData("cold\nsoup")]
    [InlineData("मलाई मूली मन पर्छ")]
    [InlineData("मुलि")]
    [InlineData("h a m")]
    public void BannedWordsAreFoundInEveryDisguise(string text) =>
        Assert.False(List.Allows(text));

    [Theory]
    [InlineData("")]
    [InlineData("I enjoy trekking and good coffee.")]
    [InlineData("Turnips and hamlets, champions and shame")]
    [InlineData("cold winters, hot soup")]
    [InlineData("मूलीहरू")]
    [InlineData("A b c of h and m")]
    [InlineData("--")]
    public void OnlyWholeWordsCount(string text) => Assert.True(List.Allows(text));

    [Fact]
    public void AnEmptyListAllowsEverything() => Assert.True(new BannedWordList([]).Allows("turnip"));
}
