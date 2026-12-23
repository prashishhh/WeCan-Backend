using WeCan.Application.Features.Login.CheckSession;
using WeCan.Application.Features.Login.RenewSession;
using WeCan.Application.Features.Login.ReplaceDevice;
using WeCan.Application.Features.Login.Sessions;
using WeCan.Application.Features.Login.SignIn;
using WeCan.Domain.Features.Login;
using Xunit;

namespace WeCan.Application.Tests;

public sealed class DeviceSessionHandlerTests
{
    private static readonly Guid Account = Guid.Parse("0c8f1f2e-1d5a-4a4e-9b8e-3f2a1c0d9e01");
    private static readonly Guid Chosen = Guid.Parse("1d9f2a3b-2e6b-4b5f-8c9d-4e5f6a7b8c02");
    private static readonly SignInDevice Device = new("wecan-app", ["profile:read"], "Android device");

    private sealed class Events : ILoginEvents
    {
        public List<(string Type, Guid? User)> Recorded { get; } = [];

        public Task RecordAsync(string eventType, Guid? userId, DateTimeOffset occurredAt,
            CancellationToken cancellationToken)
        {
            Recorded.Add((eventType, userId));
            return Task.CompletedTask;
        }
    }

    private static ActiveSession[] Full() => Enumerable.Range(0, DeviceSessions.MaxActive)
        .Select(index => new ActiveSession(Guid.NewGuid(), "iPhone", RegistrationFakes.Now.AddDays(-index),
            RegistrationFakes.Now.AddHours(-index))).ToArray();

    [Fact]
    public async Task AdmissionStartsASessionForTheRequestAsync()
    {
        var sessions = new DeviceSessionFakes.Sessions();
        var events = new Events();

        var result = await DeviceSessionFakes.Admission(sessions, events, new RegistrationFakes.Clock())
            .AdmitAsync(Account, Device, replacing: null, "stamp-1", CancellationToken.None);

        Assert.IsType<SignInResult.SignedIn>(result);
        var admitted = Assert.Single(sessions.Admitted);
        Assert.Equal(Account, admitted.UserId);
        Assert.Equal("wecan-app", admitted.ClientId);
        Assert.Equal(Device.Scopes, admitted.Scopes);
        Assert.Equal("Android device", admitted.DeviceLabel);
        Assert.Equal(RegistrationFakes.Now, admitted.Now);
        Assert.Null(admitted.Replacing);
        Assert.Equal([(LoginEvents.Succeeded, (Guid?)Account), (LoginEvents.NewDeviceNotified, Account)],
            events.Recorded);
    }

    [Fact]
    public async Task FullAccountGetsAShortLivedChoiceInsteadOfASessionAsync()
    {
        var full = Full();
        var sessions = new DeviceSessionFakes.Sessions { Outcome = new SessionAdmission.LimitReached(full) };
        var events = new Events();

        var result = await DeviceSessionFakes.Admission(sessions, events, new RegistrationFakes.Clock())
            .AdmitAsync(Account, Device, replacing: null, "stamp-1", CancellationToken.None);

        var choice = Assert.IsType<SignInResult.DeviceLimitReached>(result);
        Assert.Equal(full, choice.Sessions);
        Assert.True(DeviceSessions.IsWellFormedSelectionToken(choice.SelectionToken));
        var stored = Assert.Single(sessions.Selections);
        Assert.Equal((Account, choice.SelectionToken, RegistrationFakes.Now.AddMinutes(5)), stored);
        Assert.Equal([(LoginEvents.DeviceLimitReached, (Guid?)Account)], events.Recorded);
    }

    [Fact]
    public async Task AccountThatStoppedBeingActiveIsRefusedAsync()
    {
        var sessions = new DeviceSessionFakes.Sessions { Outcome = new SessionAdmission.AccountUnavailable() };

        var result = await DeviceSessionFakes.Admission(sessions, new Events(), new RegistrationFakes.Clock())
            .AdmitAsync(Account, Device, replacing: null, "stamp-1", CancellationToken.None);

        Assert.IsType<SignInResult.AccountUnavailable>(result);
    }

    [Fact]
    public async Task ChoiceSignsOutTheChosenDeviceForTheTokensAccountAsync()
    {
        var sessions = new DeviceSessionFakes.Sessions();
        var token = DeviceSessions.NewSelectionToken();
        sessions.Open[token] = Account;
        var clock = new RegistrationFakes.Clock();
        var handler = new ReplaceDeviceHandler(sessions, DeviceSessionFakes.Admission(sessions, new Events(), clock), clock);

        var result = await handler.HandleAsync(new ReplaceDeviceCommand(token, Chosen, Device), CancellationToken.None);

        Assert.IsType<SignInResult.SignedIn>(result);
        var admitted = Assert.Single(sessions.Admitted);
        Assert.Equal(Account, admitted.UserId);
        Assert.Equal(Chosen, admitted.Replacing);

        // The token works once.
        var again = await handler.HandleAsync(new ReplaceDeviceCommand(token, Chosen, Device), CancellationToken.None);
        Assert.IsType<SignInResult.SelectionExpired>(again);
        Assert.Single(sessions.Admitted);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("short", true)]
    [InlineData("valid", false)]
    public async Task MalformedOrMissingChoiceChangesNothingAsync(string? token, bool withSession)
    {
        var sessions = new DeviceSessionFakes.Sessions();
        var clock = new RegistrationFakes.Clock();
        var handler = new ReplaceDeviceHandler(sessions, DeviceSessionFakes.Admission(sessions, new Events(), clock), clock);
        var value = token == "valid" ? DeviceSessions.NewSelectionToken() : token;
        if (value is not null)
        {
            sessions.Open[value] = Account;
        }

        var result = await handler.HandleAsync(new ReplaceDeviceCommand(value, withSession ? Chosen : null, Device),
            CancellationToken.None);

        Assert.IsType<SignInResult.SelectionExpired>(result);
        Assert.Empty(sessions.Admitted);
    }

    [Fact]
    public async Task RenewalCapsTheRefreshTokenAtTheSessionsEndAsync()
    {
        var sessions = new DeviceSessionFakes.Sessions();
        var handler = new RenewSessionHandler(sessions, new RegistrationFakes.Clock());

        sessions.RenewedUntil = RegistrationFakes.Now.AddDays(80);
        Assert.Equal(TimeSpan.FromDays(30), await handler.HandleAsync(Chosen, Account, CancellationToken.None));

        sessions.RenewedUntil = RegistrationFakes.Now.AddDays(3);
        Assert.Equal(TimeSpan.FromDays(3), await handler.HandleAsync(Chosen, Account, CancellationToken.None));

        sessions.RenewedUntil = null;
        Assert.Null(await handler.HandleAsync(Chosen, Account, CancellationToken.None));
        Assert.Null(await handler.HandleAsync(Guid.Empty, Account, CancellationToken.None));
    }

    [Fact]
    public async Task RequestCheckAsksAboutTheTokensOwnSessionAtTheCurrentTimeAsync()
    {
        var sessions = new DeviceSessionFakes.Sessions { Live = true };
        var handler = new CheckSessionHandler(sessions, new RegistrationFakes.Clock());

        Assert.True(await handler.HandleAsync(Chosen, Account, CancellationToken.None));
        Assert.Equal((Chosen, Account, RegistrationFakes.Now), Assert.Single(sessions.Checked));

        sessions.Live = false;
        Assert.False(await handler.HandleAsync(Chosen, Account, CancellationToken.None));
    }

    [Fact]
    public async Task RequestCheckRefusesEmptyIdentifiersWithoutALookupAsync()
    {
        var sessions = new DeviceSessionFakes.Sessions { Live = true };
        var handler = new CheckSessionHandler(sessions, new RegistrationFakes.Clock());

        Assert.False(await handler.HandleAsync(Guid.Empty, Account, CancellationToken.None));
        Assert.False(await handler.HandleAsync(Chosen, Guid.Empty, CancellationToken.None));
        Assert.Empty(sessions.Checked);
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            handler.HandleAsync(Chosen, Account, new CancellationToken(true)));
    }

    [Fact]
    public void LimitsMatchTheAgreedPolicy()
    {
        Assert.Equal(5, DeviceSessions.MaxActive);
        Assert.Equal(TimeSpan.FromDays(30), DeviceSessions.IdleLifetime);
        Assert.Equal(TimeSpan.FromDays(90), DeviceSessions.AbsoluteLifetime);
        Assert.Null(DeviceSessions.RefreshLifetime(RegistrationFakes.Now, RegistrationFakes.Now));
    }
}
