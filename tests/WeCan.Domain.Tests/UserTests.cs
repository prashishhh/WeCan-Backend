using WeCan.Domain.Features.Users;
using Xunit;

namespace WeCan.Domain.Tests;

public sealed class UserTests
{
    [Fact]
    public void InvalidUsersAreRejected()
    {
        Assert.Throws<ArgumentException>(() => new User(Guid.Empty, "Alice", false));
        Assert.Throws<ArgumentException>(() => new User(Guid.NewGuid(), " ", false));
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void SuspensionControlsProfileAccess(bool suspended, bool allowed) =>
        Assert.Equal(allowed, new User(Guid.NewGuid(), "Alice", suspended).CanReadProfile);
}
