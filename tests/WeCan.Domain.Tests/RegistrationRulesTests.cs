using WeCan.Domain.Features.Registration;
using Xunit;

namespace WeCan.Domain.Tests;

public sealed class RegistrationRulesTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(" Alice.Smith+tag@Example.COM ", "Alice.Smith+tag@example.com", "ALICE.SMITH+TAG@EXAMPLE.COM", "A***@example.com")]
    [InlineData("b@mail.example.org", "b@mail.example.org", "B@MAIL.EXAMPLE.ORG", "b***@mail.example.org")]
    public void EmailKeepsMailboxSpellingAndLowercasesDomain(string input, string address, string key, string masked)
    {
        var email = EmailDestination.TryCreate(input);
        Assert.NotNull(email);
        Assert.Equal(address, email.Address);
        Assert.Equal(key, email.LookupKey);
        Assert.Equal(masked, email.Masked);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("no-at-sign")]
    [InlineData("@example.com")]
    [InlineData("person@")]
    [InlineData("a@b@example.com")]
    [InlineData("in valid@example.com")]
    [InlineData("person@localhost")]
    [InlineData("person@-bad.com")]
    [InlineData("person@bad..com")]
    [InlineData("person@exa_mple.com")]
    [InlineData("pérson@example.com")]
    [InlineData("person\u0000@example.com")]
    public void EmailRejectsUnusableInput(string? input) => Assert.Null(EmailDestination.TryCreate(input));

    [Fact]
    public void EmailEnforcesLengthLimits()
    {
        Assert.NotNull(EmailDestination.TryCreate(new string('a', 64) + "@example.com"));
        Assert.Null(EmailDestination.TryCreate(new string('a', 65) + "@example.com"));
        var longest = "a@" + string.Join('.', Enumerable.Repeat(new string('b', 50), 4)) + ".bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
        Assert.Equal(EmailDestination.MaxLength, longest.Length);
        Assert.NotNull(EmailDestination.TryCreate(longest));
        Assert.Null(EmailDestination.TryCreate(longest + "b"));
    }

    [Fact]
    public void CodesAreSixDigits()
    {
        var codes = Enumerable.Range(0, 200).Select(_ => OneTimeCode.Generate()).ToArray();
        Assert.All(codes, code => Assert.Matches("^[0-9]{6}$", code));
        Assert.True(codes.Distinct().Count() > 150);
        Assert.Equal(TimeSpan.FromMinutes(5), OneTimeCode.Lifetime);
    }

    [Fact]
    public void FirstSendIsAllowed() => Assert.Null(SendQuota.RetryAfter([], Now));

    [Theory]
    [InlineData(0, 60)]
    [InlineData(59, 1)]
    [InlineData(60, null)]
    public void CooldownLastsSixtySeconds(int secondsAgo, int? wait)
    {
        var result = SendQuota.RetryAfter([Now.AddSeconds(-secondsAgo)], Now);
        Assert.Equal(wait is null ? null : TimeSpan.FromSeconds(wait.Value), result);
    }

    [Fact]
    public void FifthSendInAnHourBlocksUntilTheOldestLeaves()
    {
        var sends = Enumerable.Range(1, 5).Select(i => Now.AddMinutes(-10 * i)).ToArray();
        Assert.Equal(TimeSpan.FromMinutes(10), SendQuota.RetryAfter(sends, Now));
        Assert.Null(SendQuota.RetryAfter(sends[..4], Now));
        Assert.Null(SendQuota.RetryAfter(sends, Now.AddMinutes(10)));
    }

    [Fact]
    public void TenthSendInADayBlocksUntilTheOldestLeaves()
    {
        var sends = Enumerable.Range(1, 10).Select(i => Now.AddHours(-2 * i)).ToArray();
        Assert.Equal(TimeSpan.FromHours(4), SendQuota.RetryAfter(sends, Now));
        Assert.Null(SendQuota.RetryAfter(sends[..9], Now));
        Assert.Null(SendQuota.RetryAfter(sends.Append(Now.AddHours(-25)).ToArray()[..9], Now));
    }

    [Fact]
    public void LongestWaitWins()
    {
        var sends = Enumerable.Range(0, 10).Select(i => Now.AddMinutes(-i * 5 - 1))
            .Concat([Now.AddHours(-23)]).ToArray();
        Assert.Equal(sends.Order().Skip(1).First() + SendQuota.Day - Now, SendQuota.RetryAfter(sends, Now));
    }

    [Fact]
    public void DraftsLiveTwentyFourHours() => Assert.Equal(TimeSpan.FromHours(24), PendingRegistration.Lifetime);

    [Theory]
    [InlineData("000000", true)]
    [InlineData("123456", true)]
    [InlineData("12345", false)]
    [InlineData("1234567", false)]
    [InlineData("12 456", false)]
    [InlineData("١٢٣٤٥٦", false)]
    [InlineData(null, false)]
    public void CodesMustBeSixAsciiDigits(string? code, bool expected) =>
        Assert.Equal(expected, OneTimeCode.IsWellFormed(code));

    [Fact]
    public void CodesAllowFiveWrongGuesses() => Assert.Equal(5, OneTimeCode.MaxFailedAttempts);

    [Fact]
    public void TokensAreRandomAndUrlSafe()
    {
        var tokens = Enumerable.Range(0, 50).Select(_ => RegistrationToken.Generate()).ToArray();
        Assert.Equal(50, tokens.Distinct(StringComparer.Ordinal).Count());
        Assert.All(tokens, token => Assert.Matches("^[A-Za-z0-9_-]{43}$", token));
    }

    [Fact]
    public void TokensLastThirtyMinutes() =>
        Assert.Equal(Now.AddMinutes(30), RegistrationToken.ExpiresAt(Now, Now.AddHours(24)));

    [Fact]
    public void TokensNeverOutliveTheDraft() =>
        Assert.Equal(Now.AddMinutes(2), RegistrationToken.ExpiresAt(Now, Now.AddMinutes(2)));

    [Theory]
    [InlineData("3f2b8c1e-5a7d-4e2f-9b1c-0d6e8f4a2b7c", true)]
    [InlineData("tap_1", true)]
    [InlineData("", false)]
    [InlineData("has space", false)]
    [InlineData("a:b", false)]
    [InlineData(null, false)]
    public void IdempotencyKeysAreShortAsciiTokens(string? key, bool expected) =>
        Assert.Equal(expected, IdempotencyKey.IsWellFormed(key));

    [Fact]
    public void IdempotencyKeysAreLimitedTo128Characters()
    {
        Assert.True(IdempotencyKey.IsWellFormed(new string('a', 128)));
        Assert.False(IdempotencyKey.IsWellFormed(new string('a', 129)));
    }
}
