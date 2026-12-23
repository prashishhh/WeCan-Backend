using WeCan.Domain.Features.Registration;
using WeCan.Domain.Features.Users;
using Xunit;

namespace WeCan.Domain.Tests;

public sealed class NameChangeRulesTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 1, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void ANameNeverChangedMayChangeAtOnce()
    {
        Assert.Null(NameChangeRules.NextDisplayNameChange(null, Now));
        Assert.Null(NameChangeRules.NextUsernameChange(null, Now));
    }

    [Fact]
    public void TheDisplayNameWaitsFourteenDaysAndTheUsernameThirty()
    {
        Assert.Equal(Now + TimeSpan.FromDays(14), NameChangeRules.NextDisplayNameChange(Now, Now));
        Assert.Equal(Now + TimeSpan.FromDays(30), NameChangeRules.NextUsernameChange(Now, Now));
        Assert.Equal(Now + TimeSpan.FromDays(14),
            NameChangeRules.NextDisplayNameChange(Now, Now + TimeSpan.FromDays(14) - TimeSpan.FromTicks(10)));
        Assert.Null(NameChangeRules.NextDisplayNameChange(Now, Now + TimeSpan.FromDays(14)));
        Assert.Null(NameChangeRules.NextUsernameChange(Now, Now + TimeSpan.FromDays(30)));
    }

    [Fact]
    public void AGivenUpUsernameIsHeldThirtyDaysApartFromTheDeletionHold()
    {
        Assert.Equal(Now + TimeSpan.FromDays(30), NameChangeRules.RenamedUsernameReleaseAt(Now));
        Assert.NotEqual(AccountDeletionRules.UsernameReleaseAt(Now), NameChangeRules.RenamedUsernameReleaseAt(Now));
    }

    [Theory]
    [InlineData("  Asha  ", "Asha")]
    [InlineData("प्रकाश", "प्रकाश")]
    [InlineData("Runner 🏃‍♀️", "Runner 🏃‍♀️")]
    public void ADisplayNameChangeFollowsTheRegistrationRules(string input, string expected) =>
        Assert.Equal(expected, PersonalDetails.NormalizeDisplayName(input));

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    [InlineData("Admin\u202Eevil")]
    [InlineData("\u200Dx")]
    public void AnInvalidDisplayNameIsRefused(string? input) =>
        Assert.Null(PersonalDetails.NormalizeDisplayName(input));

    [Fact]
    public void ADisplayNameHasAtMostFiftyVisibleCharacters()
    {
        Assert.NotNull(PersonalDetails.NormalizeDisplayName(new string('a', 50)));
        Assert.Null(PersonalDetails.NormalizeDisplayName(new string('a', 51)));
    }
}
