using WeCan.Domain.Features.Users;
using Xunit;

namespace WeCan.Domain.Tests;

public sealed class AccountDeletionRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void TheWindowsMatchThePublishedPolicy()
    {
        Assert.Equal(TimeSpan.FromDays(30), AccountDeletionRules.RecoveryWindow);
        Assert.Equal(TimeSpan.FromDays(90), AccountDeletionRules.UsernameHold);
        Assert.Equal(TimeSpan.FromMinutes(10), AccountDeletionRules.RecentSignIn);
        Assert.Equal(TimeSpan.FromMinutes(5), AccountDeletionRules.CancelChoiceLifetime);
    }

    [Fact]
    public void DeletionFallsDueThirtyDaysAfterTheRequest() =>
        Assert.Equal(new DateTimeOffset(2027, 1, 22, 10, 0, 0, TimeSpan.Zero), AccountDeletionRules.DueAt(Now));

    [Fact]
    public void TheUsernameIsReleasedNinetyDaysAfterDeletion() =>
        Assert.Equal(new DateTimeOffset(2027, 3, 23, 10, 0, 0, TimeSpan.Zero),
            AccountDeletionRules.UsernameReleaseAt(Now));

    [Fact]
    public void TheDatabaseScheduleUsesTheSameWindow() =>
        // Migration 017 checks deletion_due_at = deletion_requested_at + interval '720 hours'.
        Assert.Equal(720, AccountDeletionRules.RecoveryWindow.TotalHours);
}

public sealed class AccountDeactivationRulesTests
{
    [Fact]
    public void DeactivationAsksForTheSameRecentSignInAsDeletion()
    {
        Assert.Equal(AccountDeletionRules.RecentSignIn, AccountDeactivationRules.RecentSignIn);
        Assert.Equal(TimeSpan.FromMinutes(5), AccountDeactivationRules.ReactivationChoiceLifetime);
    }
}
