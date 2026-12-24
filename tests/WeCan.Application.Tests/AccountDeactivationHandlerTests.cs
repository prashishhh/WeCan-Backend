using WeCan.Application.Features.Login.Sessions;
using WeCan.Application.Features.Login.SignIn;
using WeCan.Application.Features.Users.AccountDeactivation;
using WeCan.Application.Features.Users.DeactivateAccount;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Application.Features.Users.ReactivateAccount;
using WeCan.Domain.Features.Login;
using WeCan.Domain.Features.Users;
using Xunit;

namespace WeCan.Application.Tests;

public sealed class AccountDeactivationHandlerTests
{
    private static readonly Guid Account = Guid.Parse("c4d5e6f7-a8b9-4c0d-8e1f-2a3b4c5d6e12");
    private static readonly Guid Session = Guid.Parse("d5e6f7a8-b9c0-4d1e-8f2a-3b4c5d6e7f13");
    private static readonly SignInDevice Device = new("wecan-app", ["profile:read"], "iPhone");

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

    private static DeactivateAccountHandler Deactivate(AccountDeletionFakes.Deactivations deactivations,
        AccountDeletionFakes.DeactivationMail mail, AccountDeletionFakes.Events events,
        CallerIdentity? identity = null) =>
        new(new Caller(identity ?? new CallerIdentity.Account(Account, Session)), deactivations,
            new DeactivationNotices(mail, events), new RegistrationFakes.Clock());

    [Fact]
    public async Task ARecentSignInDeactivatesAndSendsANoticeAsync()
    {
        var deactivations = new AccountDeletionFakes.Deactivations();
        var mail = new AccountDeletionFakes.DeactivationMail();
        var events = new AccountDeletionFakes.Events();

        var result = await Deactivate(deactivations, mail, events).HandleAsync(CancellationToken.None);

        Assert.IsType<DeactivateAccountResult.Deactivated>(result);
        Assert.Equal((Account, Session, RegistrationFakes.Now - AccountDeactivationRules.RecentSignIn),
            Assert.Single(deactivations.Requests));
        Assert.Equal(("person@example.com", DeactivationNotice.Deactivated), Assert.Single(mail.Sent));
        Assert.Equal((AccountEvents.DeactivationNotified, Account), Assert.Single(events.Recorded));
    }

    [Fact]
    public async Task AFailedNoticeIsNotRecordedAsync()
    {
        var events = new AccountDeletionFakes.Events();

        var result = await Deactivate(new AccountDeletionFakes.Deactivations(),
            new AccountDeletionFakes.DeactivationMail(accept: false), events).HandleAsync(CancellationToken.None);

        Assert.IsType<DeactivateAccountResult.Deactivated>(result);
        Assert.Empty(events.Recorded);
    }

    [Fact]
    public async Task AnOldSignInMustSignInAgainAsync()
    {
        var deactivations = new AccountDeletionFakes.Deactivations { Outcome = new DeactivationOutcome.SignInTooOld() };
        var mail = new AccountDeletionFakes.DeactivationMail();

        var result = await Deactivate(deactivations, mail, new AccountDeletionFakes.Events())
            .HandleAsync(CancellationToken.None);

        Assert.IsType<DeactivateAccountResult.RecentSignInRequired>(result);
        Assert.Empty(mail.Sent);
    }

    [Fact]
    public async Task AnInactiveAccountOrAnotherCallerIsForbiddenAsync()
    {
        var deactivations = new AccountDeletionFakes.Deactivations { Outcome = new DeactivationOutcome.Unavailable() };
        Assert.IsType<DeactivateAccountResult.Forbidden>(await Deactivate(deactivations,
            new AccountDeletionFakes.DeactivationMail(), new AccountDeletionFakes.Events())
            .HandleAsync(CancellationToken.None));

        var unused = new AccountDeletionFakes.Deactivations();
        Assert.IsType<DeactivateAccountResult.Forbidden>(await Deactivate(unused,
            new AccountDeletionFakes.DeactivationMail(), new AccountDeletionFakes.Events(),
            new CallerIdentity.External("https://id.example.invalid", "alice")).HandleAsync(CancellationToken.None));
        Assert.Empty(unused.Requests);
    }

    private static (ReactivateAccountHandler Handler, DeviceSessionFakes.Sessions Sessions,
        AccountDeletionFakes.DeactivationMail Mail) Reactivate(AccountDeletionFakes.Deactivations deactivations)
    {
        var sessions = new DeviceSessionFakes.Sessions();
        var mail = new AccountDeletionFakes.DeactivationMail();
        var clock = new RegistrationFakes.Clock();
        var admission = DeviceSessionFakes.Admission(sessions, new LoginEventLog(), clock,
            deactivations: deactivations);
        return (new ReactivateAccountHandler(deactivations, admission,
            new DeactivationNotices(mail, new AccountDeletionFakes.Events()), clock), sessions, mail);
    }

    [Fact]
    public async Task ReactivatingNotifiesAndSignsInAsync()
    {
        var token = DeviceSessions.NewSelectionToken();
        var deactivations = new AccountDeletionFakes.Deactivations
        {
            ReactivateOutcome = new ReactivationOutcome.Reactivated(Account, "person@example.com", "stamp-1"),
        };
        var (handler, sessions, mail) = Reactivate(deactivations);

        var result = await handler.HandleAsync(new ReactivateAccountCommand(token, Device), CancellationToken.None);

        Assert.IsType<SignInResult.SignedIn>(result);
        Assert.Equal(token, Assert.Single(deactivations.Reactivations));
        Assert.Equal(("person@example.com", DeactivationNotice.Reactivated), Assert.Single(mail.Sent));
        var admitted = Assert.Single(sessions.Admitted);
        Assert.Equal((Account, "stamp-1"), (admitted.UserId, admitted.CredentialStamp));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-token")]
    public async Task AMalformedChoiceNeverReachesTheDatabaseAsync(string? token)
    {
        var deactivations = new AccountDeletionFakes.Deactivations();
        var (handler, sessions, _) = Reactivate(deactivations);

        var result = await handler.HandleAsync(new ReactivateAccountCommand(token, Device), CancellationToken.None);

        Assert.IsType<SignInResult.SelectionExpired>(result);
        Assert.Empty(deactivations.Reactivations);
        Assert.Empty(sessions.Admitted);
    }

    [Fact]
    public async Task AnUsedOrExpiredChoiceSignsNobodyInAsync()
    {
        var (handler, sessions, mail) = Reactivate(new AccountDeletionFakes.Deactivations());

        var result = await handler.HandleAsync(
            new ReactivateAccountCommand(DeviceSessions.NewSelectionToken(), Device), CancellationToken.None);

        Assert.IsType<SignInResult.SelectionExpired>(result);
        Assert.Empty(sessions.Admitted);
        Assert.Empty(mail.Sent);
    }

    [Fact]
    public async Task ADeactivatedAccountIsOfferedTheChoiceInsteadOfASessionAsync()
    {
        var deactivations = new AccountDeletionFakes.Deactivations { Deactivated = true };
        var sessions = new DeviceSessionFakes.Sessions { Outcome = new SessionAdmission.AccountUnavailable() };
        var events = new LoginEventLog();
        var admission = DeviceSessionFakes.Admission(sessions, events, new RegistrationFakes.Clock(),
            deactivations: deactivations);

        var result = await admission.AdmitAsync(Account, Device, replacing: null, "stamp-1", CancellationToken.None);

        var offered = Assert.IsType<SignInResult.Deactivated>(result);
        Assert.True(DeviceSessions.IsWellFormedSelectionToken(offered.ReactivationToken));
        Assert.DoesNotContain(offered.ReactivationToken, offered.ToString(), StringComparison.Ordinal);
        Assert.Equal((Account, offered.ReactivationToken, "stamp-1",
            RegistrationFakes.Now + AccountDeactivationRules.ReactivationChoiceLifetime), Assert.Single(deactivations.Choices));
        Assert.Empty(events.Recorded);
    }
}
