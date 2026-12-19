using WeCan.Domain.Features.Users;
using Xunit;

namespace WeCan.Domain.Tests;

public sealed class UserTests
{
    [Fact]
    public void InvalidUsersAreRejected()
    {
        Assert.Throws<ArgumentException>(() => new User(Guid.Empty, "Alice", AccountStatus.Active));
        Assert.Throws<ArgumentException>(() => new User(Guid.NewGuid(), " ", AccountStatus.Active));
    }

    [Theory]
    [InlineData(AccountStatus.Active, true)]
    [InlineData(AccountStatus.Suspended, false)]
    [InlineData(AccountStatus.Deactivated, false)]
    [InlineData(AccountStatus.PendingDeletion, false)]
    [InlineData(AccountStatus.Deleted, false)]
    [InlineData(AccountStatus.Banned, false)]
    [InlineData((AccountStatus)0, false)]
    public void OnlyActiveAccountsCanReadProfiles(AccountStatus status, bool allowed)
    {
        var user = new User(Guid.NewGuid(), "Alice", status);
        Assert.Equal(status, user.Status);
        Assert.Equal(allowed, user.CanReadProfile);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void SuspensionControlsProfileAccess(bool suspended, bool allowed) =>
        Assert.Equal(allowed, new User(Guid.NewGuid(), "Alice", AccountStatus.Active, suspended).CanReadProfile);
}
