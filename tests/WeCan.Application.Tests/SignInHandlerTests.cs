using WeCan.Application.Features.Login.GetSignInPage;
using WeCan.Application.Features.Login.Sessions;
using WeCan.Application.Features.Login.SignIn;
using WeCan.Application.RateLimiting;
using WeCan.Domain.Features.Login;
using WeCan.Domain.Features.Users;
using Xunit;

namespace WeCan.Application.Tests;

public sealed class SignInHandlerTests
{
    private const string Address = "203.0.113.7";
    private const string Password = "correct horse battery staple";
    private static readonly Guid Account = Guid.Parse("0c8f1f2e-1d5a-4a4e-9b8e-3f2a1c0d9e01");

    private sealed class Limits : ISharedRateLimits
    {
        public List<(string Limit, string Partition)> Counted { get; } = [];
        public HashSet<string> Exhausted { get; } = [];

        public Task<TimeSpan?> TryAcquireAsync(SharedLimit limit, string partition, CancellationToken cancellationToken)
        {
            Counted.Add((limit.Name, partition));
            return Task.FromResult<TimeSpan?>(Exhausted.Contains(limit.Name) ? TimeSpan.FromSeconds(125) : null);
        }

        public async Task<SharedLimitUsage> AcquireAsync(SharedLimit limit, string partition,
            CancellationToken cancellationToken) =>
            new(Counted.Count, await TryAcquireAsync(limit, partition, cancellationToken));
    }

    private sealed class Credentials(PasswordCheck result) : IPasswordCredentials
    {
        public List<(string Key, string Password)> Checked { get; } = [];

        public Task<PasswordCheck> CheckAsync(string emailLookupKey, string password, CancellationToken cancellationToken)
        {
            Checked.Add((emailLookupKey, password));
            return Task.FromResult(result);
        }
    }

    private sealed class Events : ILoginEvents
    {
        public List<(string Type, Guid? User, DateTimeOffset At)> Recorded { get; } = [];

        public Task RecordAsync(string eventType, Guid? userId, DateTimeOffset occurredAt,
            CancellationToken cancellationToken)
        {
            Recorded.Add((eventType, userId, occurredAt));
            return Task.CompletedTask;
        }
    }

    private static readonly SignInDevice Device = new("wecan-app", ["profile:read", "offline_access"], "iPhone");

    private static (SignInHandler Handler, Limits Limits, Credentials Credentials, Events Events) Create(
        PasswordCheck check, DeviceSessionFakes.Sessions? sessions = null)
    {
        var limits = new Limits();
        var credentials = new Credentials(check);
        var events = new Events();
        var clock = new RegistrationFakes.Clock();
        return (new SignInHandler(limits, credentials, events,
            DeviceSessionFakes.Admission(sessions ?? new DeviceSessionFakes.Sessions(), events, clock), clock), limits,
            credentials, events);
    }

    private static SignInCommand Command(string? email = " Person@Example.COM", string? password = Password) =>
        new(email, password, Address, Device);

    [Fact]
    public async Task ActiveAccountWithTheRightPasswordSignsInAsync()
    {
        var (handler, limits, credentials, events) = Create(new PasswordCheck.Matched(Account, AccountStatus.Active));

        var result = await handler.HandleAsync(Command(), CancellationToken.None);

        var signedIn = Assert.IsType<SignInResult.SignedIn>(result);
        Assert.Equal(Account, signedIn.UserId);
        Assert.Equal(DeviceSessionFakes.SessionId, signedIn.SessionId);
        Assert.Equal(DeviceSessionFakes.AuthorizationId, signedIn.AuthorizationId);
        // The lookup key is the same for every spelling of the address.
        Assert.Equal(("PERSON@EXAMPLE.COM", Password), Assert.Single(credentials.Checked));
        Assert.Equal([("login-address", Address), ("login-email", "PERSON@EXAMPLE.COM")], limits.Counted);
        Assert.Equal([(LoginEvents.Succeeded, (Guid?)Account, RegistrationFakes.Now),
            (LoginEvents.NewDeviceNotified, Account, RegistrationFakes.Now)], events.Recorded);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WrongPasswordAndUnknownAddressLookTheSameAsync(bool accountExists)
    {
        PasswordCheck check = accountExists ? new PasswordCheck.WrongPassword(Account) : new PasswordCheck.NoMatch(null);
        var (handler, _, _, events) = Create(check);

        var result = await handler.HandleAsync(Command(), CancellationToken.None);

        Assert.IsType<SignInResult.InvalidCredentials>(result);
        Assert.Equal((LoginEvents.Failed, accountExists ? Account : (Guid?)null, RegistrationFakes.Now),
            Assert.Single(events.Recorded));
    }

    [Theory]
    [InlineData(AccountStatus.Suspended)]
    [InlineData(AccountStatus.Deactivated)]
    [InlineData(AccountStatus.PendingDeletion)]
    [InlineData(AccountStatus.Deleted)]
    [InlineData(AccountStatus.Banned)]
    public async Task OnlyActiveAccountsSignInAsync(AccountStatus status)
    {
        var (handler, _, _, events) = Create(new PasswordCheck.Matched(Account, status));

        var result = await handler.HandleAsync(Command(), CancellationToken.None);

        Assert.IsType<SignInResult.AccountUnavailable>(result);
        Assert.Equal((LoginEvents.Refused, (Guid?)Account, RegistrationFakes.Now), Assert.Single(events.Recorded));
    }

    [Fact]
    public async Task NetworkLimitStopsTheAttemptBeforeAnythingElseAsync()
    {
        var (handler, limits, credentials, events) = Create(new PasswordCheck.Matched(Account, AccountStatus.Active));
        limits.Exhausted.Add("login-address");

        var result = await handler.HandleAsync(Command(), CancellationToken.None);

        Assert.Equal(TimeSpan.FromSeconds(125), Assert.IsType<SignInResult.Limited>(result).RetryAfter);
        Assert.Equal([("login-address", Address)], limits.Counted);
        Assert.Empty(credentials.Checked);
        Assert.Equal((LoginEvents.Limited, (Guid?)null, RegistrationFakes.Now), Assert.Single(events.Recorded));
    }

    [Fact]
    public async Task EmailLimitStopsEvenTheRightPasswordAsync()
    {
        var (handler, limits, credentials, _) = Create(new PasswordCheck.Matched(Account, AccountStatus.Active));
        limits.Exhausted.Add("login-email");

        var result = await handler.HandleAsync(Command(), CancellationToken.None);

        Assert.IsType<SignInResult.Limited>(result);
        Assert.Empty(credentials.Checked);
    }

    [Theory]
    [InlineData(null, Password)]
    [InlineData("", Password)]
    [InlineData("not-an-address", Password)]
    [InlineData("person@example.com", null)]
    [InlineData("person@example.com", "")]
    public async Task MalformedInputChecksNothingButCountsTheNetworkAsync(string? email, string? password)
    {
        var (handler, limits, credentials, events) = Create(new PasswordCheck.Matched(Account, AccountStatus.Active));

        var result = await handler.HandleAsync(Command(email, password), CancellationToken.None);

        Assert.IsType<SignInResult.InvalidCredentials>(result);
        Assert.Equal([("login-address", Address)], limits.Counted);
        Assert.Empty(credentials.Checked);
        Assert.Equal((LoginEvents.Failed, (Guid?)null, RegistrationFakes.Now), Assert.Single(events.Recorded));
    }

    [Fact]
    public async Task OverlongPasswordIsNeverHashedAsync()
    {
        var (handler, _, credentials, _) = Create(new PasswordCheck.Matched(Account, AccountStatus.Active));

        var result = await handler.HandleAsync(Command(password: new string('x', LoginLimits.MaxPasswordLength + 1)),
            CancellationToken.None);

        Assert.IsType<SignInResult.InvalidCredentials>(result);
        Assert.Empty(credentials.Checked);
    }

    [Fact]
    public void LimitsMatchTheAgreedPolicy()
    {
        Assert.Equal(new SharedLimit("login-address", 20, TimeSpan.FromMinutes(15)), SignInHandler.PerAddress);
        Assert.Equal(new SharedLimit("login-email", 10, TimeSpan.FromMinutes(15)), SignInHandler.PerEmail);
    }

    [Theory]
    [InlineData(" Person@Example.COM ", "Person@example.com")]
    [InlineData("not-an-address", null)]
    [InlineData(null, null)]
    public async Task SignInPageFillsInOnlyAWellFormedHintAsync(string? hint, string? expected)
    {
        var page = await new GetSignInPageHandler().HandleAsync(new GetSignInPageQuery(hint), CancellationToken.None);

        Assert.Equal(expected, page.Email);
    }
}
