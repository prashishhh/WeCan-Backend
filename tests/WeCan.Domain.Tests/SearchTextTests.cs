using WeCan.Domain.Text;
using Xunit;

namespace WeCan.Domain.Tests;

/// <summary>The rules of a search text.</summary>
public sealed class SearchTextTests
{
    [Theory]
    [InlineData("tea", true)]
    [InlineData("ma", true)]
    [InlineData("मा", true)]
    [InlineData("5k run", true)]
    [InlineData("म", false)]
    [InlineData("a", false)]
    [InlineData("a1", false)]
    [InlineData("--", false)]
    [InlineData("   ", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    [InlineData("tea\u0000", false)]
    [InlineData("tea\r\nhouse", false)]
    public void ItNeedsTwoLetters(string? text, bool valid) =>
        Assert.Equal(valid, SearchText.TryCreate(text) is not null);

    [Fact]
    public void ItIsTrimmedNormalizedAndLimited()
    {
        Assert.Equal("caf\u00e9", SearchText.TryCreate("  cafe\u0301 ")!.Value);
        Assert.NotNull(SearchText.TryCreate(new string('a', SearchText.MaxLength)));
        Assert.Null(SearchText.TryCreate(new string('a', SearchText.MaxLength + 1)));
        Assert.Null(SearchText.TryCreate("tea " + '\ud800'));
        Assert.DoesNotContain("tea", SearchText.TryCreate("tea")!.ToString(), StringComparison.Ordinal);
    }
}
