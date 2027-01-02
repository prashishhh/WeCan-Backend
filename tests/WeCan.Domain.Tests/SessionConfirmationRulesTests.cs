using WeCan.Domain.Features.Login;
using WeCan.Domain.Features.Users;
using Xunit;

namespace WeCan.Domain.Tests;

public sealed class SessionConfirmationRulesTests
{
    [Fact]
    public void AConfirmationCountsAsLongAsASignInForEveryChange() =>
        Assert.All([SignInMethodRules.RecentSignIn, AccountDeletionRules.RecentSignIn,
            AccountDeactivationRules.RecentSignIn],
            recent => Assert.Equal(SessionConfirmationRules.RecentConfirmation, recent));
}
