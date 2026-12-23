using WeCan.Domain.Features.Registration;
using Xunit;

namespace WeCan.Domain.Tests;

public sealed class UsernameTests
{
    [Fact]
    public void TrimsAndFoldsAsciiWithinTheInclusiveLengthLimits()
    {
        Assert.Equal("a_1", Username.TryCreate(" A_1 ")?.Value);
        Assert.Equal("alice.smith", Username.TryCreate("Alice.Smith")?.Value);
        Assert.Equal(new string('a', 30), Username.TryCreate(new string('A', 30))?.Value);
        Assert.Null(Username.TryCreate(new string('a', 31)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("ab")]
    [InlineData(".alice")]
    [InlineData("alice.")]
    [InlineData("alice..smith")]
    [InlineData("a b")]
    [InlineData("a-b")]
    [InlineData("aKb")]
    [InlineData("नाम")]
    [InlineData(" Admin ")]
    [InlineData("administrator")]
    [InlineData("SUPPORT")]
    [InlineData("wecan")]
    [InlineData("official")]
    [InlineData("moderator")]
    [InlineData("security")]
    [InlineData("help")]
    public void InvalidOrReservedNamesAreRejected(string? input) => Assert.Null(Username.TryCreate(input));

    [Theory]
    [InlineData("Éva Smith", "evasmith")]
    [InlineData("李", "river.trail")]
    [InlineData("सपना", "river.trail")]
    [InlineData("Admin", "admin.trail")]
    [InlineData("A", "a.trail")]
    [InlineData("abcdefghijklmnopqrstuvwxyzabcdefghijklmnopqrstuvwxyz", "abcdefghijklmnopqrstuvwx.trail")]
    public void SuggestionsAreBoundedDistinctAndValid(string name, string first)
    {
        var values = UsernameSuggestions.Candidates(name).Select(candidate => candidate.Value).ToArray();
        Assert.Equal(first, values[0]);
        Assert.InRange(values.Length, UsernameSuggestions.ResultLimit, 30);
        Assert.Equal(values.Length, values.Distinct(StringComparer.Ordinal).Count());
        Assert.All(values, value => Assert.Equal(value, Username.TryCreate(value)?.Value));
    }
}
