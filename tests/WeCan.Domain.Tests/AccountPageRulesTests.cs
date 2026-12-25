using WeCan.Domain.Features.Moderation;
using WeCan.Domain.Features.Users;
using Xunit;

namespace WeCan.Domain.Tests;

public sealed class AccountPageRulesTests
{
    [Theory]
    [InlineData(AccountStatus.Active, true)]
    [InlineData(AccountStatus.Suspended, true)]
    [InlineData(AccountStatus.Banned, true)]
    [InlineData(AccountStatus.Deactivated, true)]
    [InlineData(AccountStatus.PendingDeletion, false)]
    [InlineData(AccountStatus.Deleted, false)]
    public void ARestrictionNeverStopsADeletion(AccountStatus status, bool allowed) =>
        Assert.Equal(allowed, AccountPageRules.MayAskForDeletion(status));

    [Fact]
    public void AnAppealIsTrimmedAndBounded()
    {
        Assert.Equal("Please look again.\nThank you.", AppealText.TryCreate(" Please look again.\nThank you. ")!.Value);
        Assert.NotNull(AppealText.TryCreate(new string('a', AppealText.MaxLength)));
        Assert.Null(AppealText.TryCreate(new string('a', AppealText.MaxLength + 1)));
        Assert.Null(AppealText.TryCreate(" \n "));
        Assert.Null(AppealText.TryCreate(null));
    }
}
