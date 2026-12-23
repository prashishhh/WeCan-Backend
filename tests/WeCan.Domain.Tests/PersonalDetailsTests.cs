using WeCan.Domain.Features.Registration;
using Xunit;

namespace WeCan.Domain.Tests;

public sealed class PersonalDetailsTests
{
    private static readonly DateOnly Today = new(2026, 2, 28);
    private static readonly DateOnly Adult = new(2008, 2, 28);

    [Fact]
    public void RequiresEighteenthBirthdayIncludingLeapDay()
    {
        var leapDay = new DateOnly(2008, 2, 29);
        Assert.NotNull(PersonalDetails.TryCreate("A", "B", Adult, Today));
        Assert.True(PersonalDetails.IsUnderage(leapDay, Today));
        Assert.Null(PersonalDetails.TryCreate("A", "B", leapDay, Today));
        Assert.NotNull(PersonalDetails.TryCreate("A", "B", leapDay, Today.AddDays(1)));
        Assert.Null(PersonalDetails.TryCreate("A", "B", Today.AddDays(1), Today));
        Assert.Null(PersonalDetails.TryCreate("A", "B", DateOnly.MinValue, Today));
    }

    [Fact]
    public void PreservesDistinctNamesAndCountsGraphemes()
    {
        var display = string.Concat(Enumerable.Repeat("👩🏽‍🚀", 50));
        var full = new string('a', 149) + "e\u0301";
        var details = Assert.IsType<PersonalDetails>(PersonalDetails.TryCreate($" {full} ", display, Adult, Today));
        Assert.Equal(full.Normalize(), details.FullName);
        Assert.Equal(display, details.DisplayName);
        Assert.Null(PersonalDetails.TryCreate(full + "a", display, Adult, Today));
        Assert.Null(PersonalDetails.TryCreate(full, display + "a", Adult, Today));
        Assert.NotNull(PersonalDetails.TryCreate("सपना", "नमस्ते 🌿", Adult, Today));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    [InlineData("\u0301")]
    [InlineData("\u200D")]
    [InlineData("\u3164")]
    [InlineData("a\u200Bb")]
    [InlineData("a\u202Eb")]
    [InlineData("a\0b")]
    [InlineData("a\nb")]
    public void RejectsMissingOrInvisibleNamesWithoutFallback(string? value)
    {
        Assert.Null(PersonalDetails.TryCreate(value, "Public", Adult, Today));
        Assert.Null(PersonalDetails.TryCreate("Private", value, Adult, Today));
    }
}
