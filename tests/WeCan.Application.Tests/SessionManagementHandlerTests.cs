using WeCan.Application.Features.Login.ListSessions;
using WeCan.Application.Features.Login.Sessions;
using WeCan.Application.Features.Login.SignIn;
using WeCan.Application.Features.Login.SignOutCurrentSession;
using WeCan.Application.Features.Login.SignOutOtherSessions;
using WeCan.Application.Features.Login.SignOutSession;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Application.Features.Users.AccountPage;
using WeCan.Domain.Features.Login;
using Xunit;

namespace WeCan.Application.Tests;

public sealed class SessionManagementHandlerTests
{
    private static readonly Guid Account = Guid.Parse("5d6e7f80-91a2-4bc3-8d4e-5f6a7b8c9d05");
    private static readonly Guid Current = Guid.Parse("6e7f8091-a2b3-4cd4-8e5f-6a7b8c9d0e06");
    private static readonly Guid Other = Guid.Parse("7f8091a2-b3c4-4de5-8f6a-7b8c9d0e1f07");
    private static readonly SignInDevice Device = new("wecan-app", ["profile:read"], "iPhone");

    private sealed class Caller(CallerIdentity? identity) : ICurrentCaller
    {
        public CallerIdentity? GetIdentity() => identity;
    }

    private sealed class Events : ILoginEvents
    {
        public List<string> Recorded { get; } = [];

        public Task RecordAsync(string eventType, Guid? userId, DateTimeOffset occurredAt,
            CancellationToken cancellationToken)
        {
            Recorded.Add(eventType);
            return Task.CompletedTask;
        }
    }

    private static Caller Signed() => new(new CallerIdentity.Account(Account, Current));

    private static Caller External() => new(new CallerIdentity.External("https://identity.example.invalid", "alice"));

    [Fact]
    public async Task ListMarksTheCallingDeviceAsync()
    {
        var sessions = new DeviceSessionFakes.Sessions
        {
            Listed = [new ActiveSession(Current, "iPhone", RegistrationFakes.Now, RegistrationFakes.Now)]
        };

        var result = await new ListSessionsHandler(Signed(), sessions, new RegistrationFakes.Clock())
            .HandleAsync(CancellationToken.None);

        var found = Assert.IsType<ListSessionsResult.Found>(result);
        Assert.Equal(Current, found.CurrentSessionId);
        Assert.Single(found.Sessions);
    }

    [Fact]
    public async Task ListRefusesExternalTokensAndInactiveAccountsAsync()
    {
        var sessions = new DeviceSessionFakes.Sessions();
        var clock = new RegistrationFakes.Clock();
        Assert.IsType<ListSessionsResult.Forbidden>(
            await new ListSessionsHandler(External(), sessions, clock).HandleAsync(CancellationToken.None));
        Assert.IsType<ListSessionsResult.Forbidden>(
            await new ListSessionsHandler(new Caller(null), sessions, clock).HandleAsync(CancellationToken.None));

        sessions.Listed = null;
        Assert.IsType<ListSessionsResult.Forbidden>(
            await new ListSessionsHandler(Signed(), sessions, clock).HandleAsync(CancellationToken.None));
    }

    [Fact]
    public async Task SignOutTargetsOneSessionOfTheCallersAccountAsync()
    {
        var sessions = new DeviceSessionFakes.Sessions();
        var handler = new SignOutSessionHandler(Signed(), sessions, new RegistrationFakes.Clock());

        Assert.IsType<SignOutSessionResult.SignedOut>(await handler.HandleAsync(Other, CancellationToken.None));
        Assert.Equal((Account, (SignOutScope)new SignOutScope.One(Other)), Assert.Single(sessions.SignOuts));

        sessions.SignedOutCount = 0;
        Assert.IsType<SignOutSessionResult.NotFound>(await handler.HandleAsync(Other, CancellationToken.None));
        sessions.SignedOutCount = null;
        Assert.IsType<SignOutSessionResult.Forbidden>(await handler.HandleAsync(Other, CancellationToken.None));
    }

    [Fact]
    public async Task SignOutRefusesWithoutALookupWhenNothingCanMatchAsync()
    {
        var sessions = new DeviceSessionFakes.Sessions();
        var clock = new RegistrationFakes.Clock();

        Assert.IsType<SignOutSessionResult.NotFound>(
            await new SignOutSessionHandler(Signed(), sessions, clock).HandleAsync(Guid.Empty, CancellationToken.None));
        Assert.IsType<SignOutSessionResult.Forbidden>(
            await new SignOutSessionHandler(External(), sessions, clock).HandleAsync(Other, CancellationToken.None));
        Assert.Empty(sessions.SignOuts);
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            new SignOutSessionHandler(Signed(), sessions, clock).HandleAsync(Other, new CancellationToken(true)));
    }

    [Fact]
    public async Task SignOutCurrentEndsTheTokensOwnSessionAsync()
    {
        var sessions = new DeviceSessionFakes.Sessions();
        var clock = new RegistrationFakes.Clock();

        Assert.IsType<SignOutSessionResult.SignedOut>(
            await new SignOutCurrentSessionHandler(Signed(), sessions, clock).HandleAsync(CancellationToken.None));
        Assert.Equal((Account, (SignOutScope)new SignOutScope.One(Current)), Assert.Single(sessions.SignOuts));
        Assert.IsType<SignOutSessionResult.Forbidden>(
            await new SignOutCurrentSessionHandler(External(), sessions, clock).HandleAsync(CancellationToken.None));
    }

    [Fact]
    public async Task SignOutOthersKeepsTheCallingDeviceAsync()
    {
        var sessions = new DeviceSessionFakes.Sessions { SignedOutCount = 3 };
        var clock = new RegistrationFakes.Clock();

        var result = await new SignOutOtherSessionsHandler(Signed(), sessions, clock)
            .HandleAsync(CancellationToken.None);

        Assert.Equal(new SignOutOtherSessionsResult.SignedOut(3), result);
        Assert.Equal((Account, (SignOutScope)new SignOutScope.AllExcept(Current)), Assert.Single(sessions.SignOuts));
        Assert.IsType<SignOutOtherSessionsResult.Forbidden>(
            await new SignOutOtherSessionsHandler(External(), sessions, clock).HandleAsync(CancellationToken.None));
    }

    [Fact]
    public async Task NewSessionIsAnnouncedByEmailOnceAcceptedAsync()
    {
        var mail = new DeviceSessionFakes.Mail();
        var events = new Events();

        await DeviceSessionFakes.Admission(new DeviceSessionFakes.Sessions(), events, new RegistrationFakes.Clock(), mail)
            .AdmitAsync(Account, Device, replacing: null, "stamp-1", CancellationToken.None);

        Assert.Equal(("person@example.invalid", "iPhone", RegistrationFakes.Now), Assert.Single(mail.Sent));
        Assert.Equal([LoginEvents.Succeeded, LoginEvents.NewDeviceNotified], events.Recorded);
    }

    [Fact]
    public async Task FailedOrSkippedNoticeNeverChangesTheSignInAsync()
    {
        var clock = new RegistrationFakes.Clock();
        var rejected = new DeviceSessionFakes.Mail(accepted: false);
        var events = new Events();
        var result = await DeviceSessionFakes.Admission(new DeviceSessionFakes.Sessions(), events, clock, rejected)
            .AdmitAsync(Account, Device, replacing: null, "stamp-1", CancellationToken.None);
        Assert.IsType<SignInResult.SignedIn>(result);
        Assert.Single(rejected.Sent);
        Assert.Equal([LoginEvents.Succeeded], events.Recorded);

        var unconfirmed = new DeviceSessionFakes.Mail();
        var withoutAddress = new DeviceAdmission(new DeviceSessionFakes.Sessions(), new Events(),
            new DeviceSessionFakes.Emails(address: null), unconfirmed, new AccountDeletionFakes.Deletions(),
            new AccountDeletionFakes.Deactivations(),
            new AccountPageOpening(new AccountPageFakes.Visits(), clock), clock);
        Assert.IsType<SignInResult.SignedIn>(
            await withoutAddress.AdmitAsync(Account, Device, replacing: null, "stamp-1", CancellationToken.None));
        Assert.Empty(unconfirmed.Sent);

        // At the device limit no session starts, so nothing is announced.
        var full = new DeviceSessionFakes.Mail();
        var sessions = new DeviceSessionFakes.Sessions { Outcome = new SessionAdmission.LimitReached([]) };
        await DeviceSessionFakes.Admission(sessions, new Events(), clock, full)
            .AdmitAsync(Account, Device, replacing: null, "stamp-1", CancellationToken.None);
        Assert.Empty(full.Sent);
    }
}
