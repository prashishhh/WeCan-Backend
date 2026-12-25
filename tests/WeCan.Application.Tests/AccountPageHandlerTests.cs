using WeCan.Application.Features.Login.VerifyPasswordResetOtp;
using WeCan.Application.Features.Users.AccountDeletion;
using WeCan.Application.Features.Users.AccountPage;
using WeCan.Application.Features.Users.DeleteAccountOnPage;
using WeCan.Application.Features.Users.KeepAccountOnPage;
using WeCan.Application.Features.Users.SendAppeal;
using WeCan.Application.Features.Users.VerifyAccountCode;
using WeCan.Domain.Features.Moderation;
using WeCan.Domain.Features.Users;
using Xunit;

namespace WeCan.Application.Tests;

public sealed class AccountPageHandlerTests
{
    private static readonly Guid Account = Guid.Parse("3d1f6c52-9a40-4c1e-8f27-5b0c9d8e7a11");
    private static readonly ProvenAccount Proven = new(Account, "stamp-1");
    private static readonly RegistrationFakes.Clock Clock = new();

    private static async Task<string> OpenAsync(AccountPageFakes.Visits visits)
    {
        var visit = await new AccountPageOpening(visits, Clock).OpenAsync(Proven, CancellationToken.None);
        return visit!.Token;
    }

    private static DeleteAccountOnPageHandler Delete(AccountPageFakes.Visits visits,
        AccountDeletionFakes.Deletions deletions, AccountDeletionFakes.Apple? apple = null,
        AccountDeletionFakes.Mail? mail = null)
    {
        var events = new AccountDeletionFakes.Events();
        return new(deletions, new ScheduledDeletions(apple ?? new AccountDeletionFakes.Apple(),
            new DeletionNotices(mail ?? new AccountDeletionFakes.Mail(), events), events),
            new AccountPageOpening(visits, Clock), Clock);
    }

    [Fact]
    public async Task ADeletedAccountHasNoPageAsync()
    {
        var visits = new AccountPageFakes.Visits { Standing = null };

        Assert.Null(await new AccountPageOpening(visits, Clock).OpenAsync(Proven, CancellationToken.None));
        Assert.Empty(visits.Created);
    }

    [Fact]
    public async Task ABannedPersonDeletesTheAccountOnceAsync()
    {
        var visits = new AccountPageFakes.Visits { Standing = AccountPageFakes.Banned };
        var deletions = new AccountDeletionFakes.Deletions();
        var apple = new AccountDeletionFakes.Apple(AppleRevocation.Revoked);
        var mail = new AccountDeletionFakes.Mail();
        var token = await OpenAsync(visits);
        var handler = Delete(visits, deletions, apple, mail);

        var scheduled = Assert.IsType<AccountPageResult.DeletionScheduled>(
            await handler.HandleAsync(token, confirmed: true, CancellationToken.None));

        Assert.Equal(RegistrationFakes.Now.AddDays(30), scheduled.DeletesAt);
        Assert.Equal((Account, "stamp-1"), Assert.Single(deletions.ProvenRequests));
        Assert.Equal(Account, Assert.Single(apple.Revoked));
        Assert.Equal(DeletionNotice.Requested, Assert.Single(mail.Sent).Notice);
        // The proof is used up.
        Assert.IsType<AccountPageResult.Expired>(
            await handler.HandleAsync(token, confirmed: true, CancellationToken.None));
        Assert.Single(deletions.ProvenRequests);
    }

    [Fact]
    public async Task WithoutTheTickNothingIsDeletedAndThePageStaysOpenAsync()
    {
        var visits = new AccountPageFakes.Visits { Standing = AccountPageFakes.Banned };
        var deletions = new AccountDeletionFakes.Deletions();
        var token = await OpenAsync(visits);

        var again = Assert.IsType<AccountPageResult.NotConfirmed>(
            await Delete(visits, deletions).HandleAsync(token, confirmed: false, CancellationToken.None));

        Assert.Empty(deletions.ProvenRequests);
        Assert.NotEqual(token, again.Visit.Token);
        Assert.Equal(Proven, visits.Open[again.Visit.Token]);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-token")]
    public async Task AMissingProofChangesNothingAsync(string? token)
    {
        var visits = new AccountPageFakes.Visits { Standing = AccountPageFakes.Banned };
        var deletions = new AccountDeletionFakes.Deletions();

        Assert.IsType<AccountPageResult.Expired>(
            await Delete(visits, deletions).HandleAsync(token, confirmed: true, CancellationToken.None));
        Assert.IsType<AccountPageResult.Expired>(
            await new SendAppealHandler(visits, new AccountPageOpening(visits, Clock), Clock)
                .HandleAsync(token, "Please look again.", CancellationToken.None));
        Assert.Empty(deletions.ProvenRequests);
        Assert.Empty(visits.Appeals);
    }

    [Fact]
    public async Task KeepingTheAccountTellsWhetherARestrictionIsInForceAsync()
    {
        var visits = new AccountPageFakes.Visits { Standing = AccountPageFakes.Banned };
        var events = new AccountDeletionFakes.Events();
        var mail = new AccountDeletionFakes.Mail();
        var deletions = new AccountDeletionFakes.Deletions
        {
            CancelOutcome = new DeletionCancelOutcome.Cancelled(Account, "person@example.com", "stamp-1")
        };
        var handler = new KeepAccountOnPageHandler(deletions, visits, new AccountPageOpening(visits, Clock),
            new DeletionNotices(mail, events), Clock);

        Assert.Equal(new AccountPageResult.Kept(Restricted: true),
            await handler.HandleAsync(await OpenAsync(visits), CancellationToken.None));
        Assert.Equal(DeletionNotice.Cancelled, Assert.Single(mail.Sent).Notice);

        visits.Standing = new AccountStanding(AccountStatus.Active, DeletesAt: null, Restriction: null);
        Assert.Equal(new AccountPageResult.Kept(Restricted: false),
            await handler.HandleAsync(await OpenAsync(visits), CancellationToken.None));

        deletions.CancelOutcome = new DeletionCancelOutcome.Expired();
        Assert.IsType<AccountPageResult.Expired>(
            await handler.HandleAsync(await OpenAsync(visits), CancellationToken.None));
        Assert.Equal(2, mail.Sent.Count);
    }

    [Fact]
    public async Task AnAppealIsCleanedAndSavedAsync()
    {
        var visits = new AccountPageFakes.Visits { Standing = AccountPageFakes.Banned };
        var handler = new SendAppealHandler(visits, new AccountPageOpening(visits, Clock), Clock);

        Assert.IsType<AccountPageResult.AppealSent>(
            await handler.HandleAsync(await OpenAsync(visits), "  It was not me.  ", CancellationToken.None));
        Assert.Equal((Account, "It was not me."), Assert.Single(visits.Appeals));

        // Sent already, from another window: the page only shows what is true now.
        visits.TakesAppeals = false;
        Assert.IsType<AccountPageResult.Opened>(
            await handler.HandleAsync(await OpenAsync(visits), "It was not me.", CancellationToken.None));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public async Task AnEmptyAppealIsNotSavedAsync(string? text)
    {
        var visits = new AccountPageFakes.Visits { Standing = AccountPageFakes.Banned };
        var handler = new SendAppealHandler(visits, new AccountPageOpening(visits, Clock), Clock);

        Assert.IsType<AccountPageResult.UnusableAppeal>(
            await handler.HandleAsync(await OpenAsync(visits), text, CancellationToken.None));
        Assert.IsType<AccountPageResult.UnusableAppeal>(await handler.HandleAsync(await OpenAsync(visits),
            new string('x', AppealText.MaxLength + 1), CancellationToken.None));
        Assert.Empty(visits.Appeals);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ACodeOpensThePageOnlyWhenItsPassIsUsedUpAsync(bool live)
    {
        var visits = new AccountPageFakes.Visits { Standing = AccountPageFakes.Banned };
        var codes = new Codes(live ? Account : null);
        var handler = new VerifyAccountCodeHandler(
            new VerifyPasswordResetOtpHandler(codes, new RegistrationFakes.Hasher(), Clock), codes,
            new RegistrationFakes.Hasher(), new AccountPageOpening(visits, Clock), Clock);

        var result = await handler.HandleAsync(Guid.NewGuid(), " 012345 ", CancellationToken.None);

        Assert.Equal(codes.Issued, codes.Used);
        if (live)
        {
            Assert.Equal(AccountPageFakes.Banned, Assert.IsType<AccountPageResult.Opened>(result).Visit.Standing);
            // Nothing binds this proof to a password, because none was entered.
            Assert.Null(Assert.Single(visits.Created).Stamp);
        }
        else
        {
            Assert.IsType<AccountPageResult.CodeRejected>(result);
            Assert.Empty(visits.Created);
        }
    }

    [Fact]
    public void TheProofNeverReachesALogLine()
    {
        Assert.Equal(nameof(AccountPageVisit), new AccountPageVisit("secret", AccountPageFakes.Banned).ToString());
        Assert.Equal(nameof(ProvenAccount), Proven.ToString());
    }

    private sealed class Codes(Guid? account) : IPasswordResetVerifications
    {
        public byte[]? Issued { get; private set; }

        public byte[]? Used { get; private set; }

        public Task<bool> VerifyAsync(ResetCodeAttempt attempt, CancellationToken cancellationToken)
        {
            Issued = attempt.TokenVerifier;
            return Task.FromResult(true);
        }

        public Task<Guid?> UseTokenAsync(byte[] tokenVerifier, DateTimeOffset now, CancellationToken cancellationToken)
        {
            Used = tokenVerifier;
            return Task.FromResult(account);
        }
    }
}
