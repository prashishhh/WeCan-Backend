using WeCan.Domain.Features.Registration;
using Xunit;

namespace WeCan.Domain.Tests;

public sealed class PhoneDeliveryRulesTests
{
    [Theory]
    [InlineData("+9779841234567", 977, "+977 ******67")]
    [InlineData("+12015550123", 1, "+1 ******23")]
    [InlineData("+447400123456", 44, "+44 ******56")]
    public void PhoneKeepsE164AndMasksAllButTheLastTwoDigits(string e164, int countryCode, string masked)
    {
        var phone = PhoneDestination.TryCreate(e164, countryCode);
        Assert.NotNull(phone);
        Assert.Equal(e164, phone.Number);
        Assert.Equal(e164, phone.LookupKey);
        Assert.Equal(countryCode, phone.CountryCode);
        Assert.Equal(masked, phone.Masked);
    }

    [Fact]
    public void MaskHidesTheLengthOfTheNumber() => Assert.Equal(
        PhoneDestination.TryCreate("+97798412345", 977)!.Masked.Length,
        PhoneDestination.TryCreate("+9779841234567", 977)!.Masked.Length);

    [Theory]
    [InlineData(null, 977)]
    [InlineData("", 977)]
    [InlineData("+", 977)]
    [InlineData("9779841234567", 977)]
    [InlineData("+09841234567", 977)]
    [InlineData("+977 9841234567", 977)]
    [InlineData("+977-9841234567", 977)]
    [InlineData("+9779841234567", 91)]
    [InlineData("+9779841234567", 0)]
    [InlineData("+9779841234567", 1000)]
    [InlineData("+977123", 977)]
    [InlineData("+9771234567890123", 977)]
    [InlineData("+977９８４１２３４５６７", 977)]
    public void PhoneRejectsAnythingButCanonicalE164(string? e164, int countryCode) =>
        Assert.Null(PhoneDestination.TryCreate(e164, countryCode));

    [Fact]
    public void PhoneAcceptsTheLongestE164Number() =>
        Assert.NotNull(PhoneDestination.TryCreate("+" + new string('9', PhoneDestination.MaxDigits), 99));

    [Theory]
    [InlineData(10, 4, null)]
    [InlineData(10, 5, 50)]
    [InlineData(10, 6, null)]
    [InlineData(10, 8, 80)]
    [InlineData(10, 9, null)]
    [InlineData(10, 10, 100)]
    [InlineData(10, 11, null)]
    [InlineData(1000, 500, 50)]
    [InlineData(1000, 800, 80)]
    [InlineData(1000, 1000, 100)]
    [InlineData(7, 4, 50)]
    [InlineData(7, 6, 80)]
    [InlineData(7, 7, 100)]
    [InlineData(3, 2, 50)]
    [InlineData(3, 3, 100)]
    [InlineData(1, 1, 100)]
    public void BudgetAlertsFireOnTheMessageThatReachesEachThreshold(int dailyLimit, int messageNumber, int? expected) =>
        Assert.Equal(expected, MessageBudget.AlertReachedBy(messageNumber, dailyLimit));

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(10)]
    [InlineData(999)]
    public void EachBudgetAlertFiresAtMostOncePerWindow(int dailyLimit)
    {
        var alerts = Enumerable.Range(1, dailyLimit + 5)
            .Select(message => MessageBudget.AlertReachedBy(message, dailyLimit))
            .OfType<int>()
            .ToArray();
        Assert.Equal(alerts.Distinct().Count(), alerts.Length);
        Assert.Equal(100, alerts[^1]);
    }

    [Fact]
    public void BudgetNeedsACapOfAtLeastOne() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => MessageBudget.AlertReachedBy(1, 0));

    [Fact]
    public void BudgetWindowIsOneDay() => Assert.Equal(TimeSpan.FromDays(1), MessageBudget.Window);
}
