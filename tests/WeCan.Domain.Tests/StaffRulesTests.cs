using WeCan.Domain.Features.Staff;
using Xunit;

namespace WeCan.Domain.Tests;

public sealed class StaffRulesTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void EveryRoleHasOneCode()
    {
        foreach (var role in Enum.GetValues<StaffRole>())
        {
            Assert.Equal(role, StaffRules.Role(StaffRules.Code(role)));
        }

        foreach (var unknown in new[] { null, "", "Manager", "admin", "1" })
        {
            Assert.Null(StaffRules.Role(unknown));
        }

        Assert.Throws<ArgumentOutOfRangeException>(() => StaffRules.Code((StaffRole)3));
    }

    [Fact]
    public void EveryStateHasItsOwnCode()
    {
        Assert.Equal(["invited", "active", "closed"], Enum.GetValues<StaffStatus>().Select(StaffRules.Code));
        Assert.Throws<ArgumentOutOfRangeException>(() => StaffRules.Code((StaffStatus)0));
    }

    [Fact]
    public void AConfirmationLastsTenMinutes()
    {
        Assert.True(StaffRules.IsConfirmed(Now, Now));
        Assert.True(StaffRules.IsConfirmed(Now, Now.AddMinutes(10).AddTicks(-1)));
        Assert.False(StaffRules.IsConfirmed(Now, Now.AddMinutes(10)));
    }

    [Fact]
    public void ANameIsOneCleanLine()
    {
        Assert.Equal("Sita Rai", StaffName.TryCreate("  Sita Rai ")!.Value);
        Assert.Equal("सीता राई", StaffName.TryCreate("सीता राई")!.Value);
        Assert.NotNull(StaffName.TryCreate(new string('a', 80)));
        foreach (var refused in new[] { null, " ", new string('a', 81), "Sita\nRai", "Sita\u202eRai" })
        {
            Assert.Null(StaffName.TryCreate(refused));
        }
    }

    [Fact]
    public void AReasonIsRequiredAndBounded()
    {
        Assert.Equal("Line one\nLine two", ActionReason.TryCreate("Line one\r\nLine two")!.Value);
        Assert.NotNull(ActionReason.TryCreate(new string('a', 500)));
        foreach (var refused in new[] { null, "", "  ", new string('a', 501), "a\u0000" })
        {
            Assert.Null(ActionReason.TryCreate(refused));
        }
    }
}
