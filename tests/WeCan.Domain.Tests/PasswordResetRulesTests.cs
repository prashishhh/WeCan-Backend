using WeCan.Domain.Features.Login;
using Xunit;

namespace WeCan.Domain.Tests;

public sealed class PasswordResetRulesTests
{
    [Fact]
    public void CodesAndTokensLastTenMinutes()
    {
        Assert.Equal(TimeSpan.FromMinutes(10), PasswordResetRules.CodeLifetime);
        Assert.Equal(TimeSpan.FromMinutes(10), PasswordResetRules.TokenLifetime);
    }

    [Fact]
    public void GeneratedTokensAreWellFormedAndUnique()
    {
        var tokens = Enumerable.Range(0, 100).Select(_ => PasswordResetRules.GenerateToken()).ToArray();
        Assert.All(tokens, token => Assert.True(PasswordResetRules.IsWellFormedToken(token)));
        Assert.All(tokens, token => Assert.Matches("^[A-Za-z0-9_-]{43}$", token));
        Assert.Equal(tokens.Length, tokens.Distinct(StringComparer.Ordinal).Count());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA+")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA/")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA ")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAé")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA٣")]
    public void MalformedTokensAreRefused(string? token) =>
        Assert.False(PasswordResetRules.IsWellFormedToken(token));
}
