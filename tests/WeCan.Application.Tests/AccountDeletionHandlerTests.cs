using WeCan.Application.Features.Login.Sessions;
using WeCan.Application.Features.Login.SignIn;
using WeCan.Application.Features.Users.AccountDeletion;
using WeCan.Application.Features.Users.CancelAccountDeletion;
using WeCan.Application.Features.Users.CompleteAccountDeletions;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Application.Features.Users.RequestAccountDeletion;
using WeCan.Domain.Features.Login;
using WeCan.Domain.Features.Users;
using Xunit;

namespace WeCan.Application.Tests;

public sealed class AccountDeletionHandlerTests
{
    private static readonly Guid Account = Guid.Parse("8091a2b3-c4d5-4e6f-9a7b-8c9d0e1f2a08");
    private static readonly Guid Session = Guid.Parse("91a2b3c4-d5e6-4f7a-8b8c-9d0e1f2a3b09");
    private static readonly SignInDevice Device = new("wecan-app", ["profile:read"], "iPhone");
    private static readonly DateTimeOffset DueAt = RegistrationFakes.Now.AddDays(30);

    private sealed class Caller(CallerIdentity? identity) : ICurrentCaller
    {
        public CallerIdentity? GetIdentity() => identity;
    }

    private sealed class LoginEventLog : ILoginEvents
    {
        public List<string> Recorded { get; } = [];

        public Task RecordAsync(string eventType, Guid? userId, DateTimeOffset occurredAt,
            CancellationToken cancellationToken)
        {
            Recorded.Add(eventType);
            return Task.CompletedTask;
        }
    }

    private static RequestAccountDeletionHandler Request(AccountDeletionFakes.Deletions deletions,
        AccountDeletionFakes.Apple apple, AccountDeletionFakes.Mail mail, AccountDeletionFakes.Events events,
        CallerIdentity? identity = null) =>
        new(new Caller(identity ?? new CallerIdentity.Account(Account, Session)), deletions,
            new ScheduledDeletions(apple, new DeletionNotices(mail, events), events), new RegistrationFakes.Clock());

    [Fact]
    public async Task ARecentSignInSchedulesDeletionRevokesAppleAndSendsANoticeAsync()
    {
        var deletions = new AccountDeletionFakes.Deletions
        {
            RequestOutcome = new DeletionRequestOutcome.Scheduled(DueAt, "person@example.com", 2),
        };
        var apple = new AccountDeletionFakes.Apple(AppleRevocation.Revoked);
        var mail = new AccountDeletionFakes.Mail();
        var events = new AccountDeletionFakes.Events();

        var result = await Request(deletions, apple, mail, events).HandleAsync(CancellationToken.None);

        Assert.Equal(new RequestAccountDeletionResult.Scheduled(DueAt, AppleRevocation.Revoked), result);
        Assert.Equal((Account, Session, RegistrationFakes.Now - AccountDeletionRules.RecentSignIn),
            Assert.Single(deletions.Requests));
        Assert.Equal(Account, Assert.Single(apple.Revoked));
        Assert.Equal(("person@example.com", DeletionNotice.Requested, DueAt), Assert.Single(mail.Sent));
        Assert.Equal([(AccountEvents.AppleAccessRevoked, Account), (AccountEvents.DeletionNotified, Account)],
            events.Recorded);
    }

    [Theory]
    [InlineData(AppleRevocation.NotLinked)]
    [InlineData(AppleRevocation.NotRevoked)]
    public async Task AppleThatIsNotRevokedNeverStopsTheDeletionAsync(AppleRevocation outcome)
    {
        var events = new AccountDeletionFakes.Events();
        var mail = new AccountDeletionFakes.Mail(accept: false);

        var result = await Request(new AccountDeletionFakes.Deletions(), new AccountDeletionFakes.Apple(outcome),
            mail, events).HandleAsync(CancellationToken.None);

        Assert.Equal(outcome, Assert.IsType<RequestAccountDeletionResult.Scheduled>(result).Apple);
        Assert.Single(mail.Sent);
        Assert.Empty(events.Recorded);
    }

    [Fact]
    public async Task AnOldSignInMustSignInAgainAndChangesNothingAsync()
    {
        var deletions = new AccountDeletionFakes.Deletions { RequestOutcome = new DeletionRequestOutcome.SignInTooOld() };
        var apple = new AccountDeletionFakes.Apple();
        var mail = new AccountDeletionFakes.Mail();

        var result = await Request(deletions, apple, mail, new AccountDeletionFakes.Events())
            .HandleAsync(CancellationToken.None);

        Assert.IsType<RequestAccountDeletionResult.RecentSignInRequired>(result);
        Assert.Empty(apple.Revoked);
        Assert.Empty(mail.Sent);
    }

    [Fact]
    public async Task AnInactiveAccountOrSessionIsForbiddenAsync()
    {
        var deletions = new AccountDeletionFakes.Deletions { RequestOutcome = new DeletionRequestOutcome.Unavailable() };
        var apple = new AccountDeletionFakes.Apple();

        var result = await Request(deletions, apple, new AccountDeletionFakes.Mail(), new AccountDeletionFakes.Events())
            .HandleAsync(CancellationToken.None);

        Assert.IsType<RequestAccountDeletionResult.Forbidden>(result);
        Assert.Empty(apple.Revoked);
    }

    [Fact]
    public async Task OnlyWeCanAccountTokensMayAskAsync()
    {
        var deletions = new AccountDeletionFakes.Deletions();

        var result = await Request(deletions, new AccountDeletionFakes.Apple(), new AccountDeletionFakes.Mail(),
            new AccountDeletionFakes.Events(), new CallerIdentity.External("https://id.example.invalid", "alice"))
            .HandleAsync(CancellationToken.None);

        Assert.IsType<RequestAccountDeletionResult.Forbidden>(result);
        Assert.Empty(deletions.Requests);
    }

    private static (CancelAccountDeletionHandler Handler, DeviceSessionFakes.Sessions Sessions,
        AccountDeletionFakes.Mail Mail) Cancel(AccountDeletionFakes.Deletions deletions)
    {
        var sessions = new DeviceSessionFakes.Sessions();
        var mail = new AccountDeletionFakes.Mail();
        var clock = new RegistrationFakes.Clock();
        var admission = DeviceSessionFakes.Admission(sessions, new LoginEventLog(), clock, deletions: deletions);
        return (new CancelAccountDeletionHandler(deletions, admission,
            new DeletionNotices(mail, new AccountDeletionFakes.Events()), clock), sessions, mail);
    }

    [Fact]
    public async Task KeepingTheAccountCancelsNotifiesAndSignsInAsync()
    {
        var token = DeviceSessions.NewSelectionToken();
        var deletions = new AccountDeletionFakes.Deletions
        {
            CancelOutcome = new DeletionCancelOutcome.Cancelled(Account, "person@example.com", "stamp-1"),
        };
        var (handler, sessions, mail) = Cancel(deletions);

        var result = await handler.HandleAsync(new CancelAccountDeletionCommand(token, Device), CancellationToken.None);

        Assert.IsType<SignInResult.SignedIn>(result);
        Assert.Equal(token, Assert.Single(deletions.Cancels));
        Assert.Equal(DeletionNotice.Cancelled, Assert.Single(mail.Sent).Notice);
        var admitted = Assert.Single(sessions.Admitted);
        Assert.Equal((Account, "stamp-1"), (admitted.UserId, admitted.CredentialStamp));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-token")]
    public async Task AMalformedChoiceNeverReachesTheDatabaseAsync(string? token)
    {
        var deletions = new AccountDeletionFakes.Deletions();
        var (handler, sessions, mail) = Cancel(deletions);

        var result = await handler.HandleAsync(new CancelAccountDeletionCommand(token, Device), CancellationToken.None);

        Assert.IsType<SignInResult.SelectionExpired>(result);
        Assert.Empty(deletions.Cancels);
        Assert.Empty(sessions.Admitted);
        Assert.Empty(mail.Sent);
    }

    [Fact]
    public async Task AnUsedOrExpiredChoiceSignsNobodyInAsync()
    {
        var deletions = new AccountDeletionFakes.Deletions { CancelOutcome = new DeletionCancelOutcome.Expired() };
        var (handler, sessions, mail) = Cancel(deletions);

        var result = await handler.HandleAsync(
            new CancelAccountDeletionCommand(DeviceSessions.NewSelectionToken(), Device), CancellationToken.None);

        Assert.IsType<SignInResult.SelectionExpired>(result);
        Assert.Empty(sessions.Admitted);
        Assert.Empty(mail.Sent);
    }

    [Fact]
    public async Task EachCompletedDeletionGetsAFinalNoticeAsync()
    {
        var other = Guid.Parse("a2b3c4d5-e6f7-4a8b-9c9d-0e1f2a3b4c10");
        var deletions = new AccountDeletionFakes.Deletions
        {
            Due = [new CompletedDeletion(Account, "person@example.com"), new CompletedDeletion(other, null)],
        };
        var mail = new AccountDeletionFakes.Mail();
        var events = new AccountDeletionFakes.Events();

        var count = await new CompleteAccountDeletionsHandler(deletions, new DeletionNotices(mail, events),
            new RegistrationFakes.Clock()).HandleAsync(CancellationToken.None);

        Assert.Equal(2, count);
        Assert.Equal(("person@example.com", DeletionNotice.Completed, RegistrationFakes.Now), Assert.Single(mail.Sent));
        Assert.Equal((AccountEvents.DeletionNotified, Account), Assert.Single(events.Recorded));
    }

    [Fact]
    public async Task APendingAccountIsOfferedTheChoiceInsteadOfASessionAsync()
    {
        var deletions = new AccountDeletionFakes.Deletions { Pending = DueAt };
        var sessions = new DeviceSessionFakes.Sessions { Outcome = new SessionAdmission.AccountUnavailable() };
        var events = new LoginEventLog();
        var admission = DeviceSessionFakes.Admission(sessions, events, new RegistrationFakes.Clock(),
            deletions: deletions);

        var result = await admission.AdmitAsync(Account, Device, replacing: null, "stamp-1", CancellationToken.None);

        var pending = Assert.IsType<SignInResult.DeletionPending>(result);
        Assert.Equal(DueAt, pending.DeletesAt);
        Assert.True(DeviceSessions.IsWellFormedSelectionToken(pending.CancelToken));
        Assert.DoesNotContain(pending.CancelToken, pending.ToString(), StringComparison.Ordinal);
        var choice = Assert.Single(deletions.Choices);
        Assert.Equal((Account, pending.CancelToken, "stamp-1",
            RegistrationFakes.Now + AccountDeletionRules.CancelChoiceLifetime), choice);
        Assert.Empty(events.Recorded);
    }

    [Fact]
    public async Task AnotherUnavailableAccountIsStillRefusedAsync()
    {
        var deletions = new AccountDeletionFakes.Deletions { Pending = null };
        var sessions = new DeviceSessionFakes.Sessions { Outcome = new SessionAdmission.AccountUnavailable() };
        var events = new LoginEventLog();
        var admission = DeviceSessionFakes.Admission(sessions, events, new RegistrationFakes.Clock(),
            deletions: deletions);

        var result = await admission.AdmitAsync(Account, Device, replacing: null, "stamp-1", CancellationToken.None);

        Assert.IsType<SignInResult.AccountUnavailable>(result);
        Assert.Empty(deletions.Choices);
        Assert.Equal([LoginEvents.Refused], events.Recorded);
    }
}
