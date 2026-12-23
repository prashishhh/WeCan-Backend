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
}
