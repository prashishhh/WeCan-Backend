using WeCan.Application.Features.Login.GetSignInPage;
using WeCan.Application.Features.Login.Sessions;
using WeCan.Application.Features.Login.SignIn;
using WeCan.Application.Features.Login.SignInMethods;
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

        public Task ResetAsync(SharedLimit limit, string partition, CancellationToken cancellationToken)
        {
            Reset.Add((limit.Name, partition));
            return Task.CompletedTask;
        }

        public List<(string Limit, string Partition)> Reset { get; } = [];
    }

    private sealed class Credentials(PasswordCheck result) : IPasswordCredentials
    {
        public List<(string Key, string Password)> Checked { get; } = [];

        public List<LoginNameKind> Kinds { get; } = [];

        public Task<PasswordCheck> CheckAsync(LoginName name, string password, CancellationToken cancellationToken)
        {
            Checked.Add((name.LookupKey, password));
            Kinds.Add(name.Kind);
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
        PasswordCheck check, DeviceSessionFakes.Sessions? sessions = null, SignInMethodFakes.Links? links = null,
        SignInMethodFakes.Mail? mail = null, AccountPageFakes.Visits? visits = null)
    {
        var limits = new Limits();
        var credentials = new Credentials(check);
        var events = new Events();
        var clock = new RegistrationFakes.Clock();
        return (new SignInHandler(
            new PasswordGate(limits, credentials, new RegistrationFakes.PhoneNumbers(), events, clock),
            DeviceSessionFakes.Admission(sessions ?? new DeviceSessionFakes.Sessions(), events, clock, visits: visits),
            links ?? new SignInMethodFakes.Links(), new RegistrationFakes.Hasher(),
            SignInMethodFakes.Notices(mail ?? new SignInMethodFakes.Mail(), events), clock), limits, credentials,
            events);
    }

    private static SignInCommand Command(string? email = " Person@Example.COM", string? password = Password) =>
        new(email, password, Address, Device);

    [Fact]
    public async Task ActiveAccountWithTheRightPasswordSignsInAsync()
    {
        var (handler, limits, credentials, events) = Create(new PasswordCheck.Matched(Account, AccountStatus.Active, "stamp-1"));

        var result = await handler.HandleAsync(Command(), CancellationToken.None);

        var signedIn = Assert.IsType<SignInResult.SignedIn>(result);
        Assert.Equal(Account, signedIn.UserId);
        Assert.Equal(DeviceSessionFakes.SessionId, signedIn.SessionId);
        Assert.Equal(DeviceSessionFakes.AuthorizationId, signedIn.AuthorizationId);
        // The lookup key is the same for every spelling of the address.
        Assert.Equal(("PERSON@EXAMPLE.COM", Password), Assert.Single(credentials.Checked));
        Assert.Equal(LoginNameKind.Email, Assert.Single(credentials.Kinds));
        Assert.Equal([("login-address", Address), ("login-email", "PERSON@EXAMPLE.COM")], limits.Counted);
        Assert.Equal([(LoginEvents.Succeeded, (Guid?)Account, RegistrationFakes.Now),
            (LoginEvents.NewDeviceNotified, Account, RegistrationFakes.Now)], events.Recorded);
    }

    [Fact]
    public async Task PhoneNumberSignsInWithItsOwnLimitAsync()
    {
        var (handler, limits, credentials, _) = Create(new PasswordCheck.Matched(Account, AccountStatus.Active, "stamp-1"));

        var result = await handler.HandleAsync(Command(" +977 984-123-4567 "), CancellationToken.None);

        Assert.IsType<SignInResult.SignedIn>(result);
        // Every spelling of the number is one lookup key and one count.
        Assert.Equal(("+9779841234567", Password), Assert.Single(credentials.Checked));
        Assert.Equal(LoginNameKind.Phone, Assert.Single(credentials.Kinds));
        Assert.Equal([("login-address", Address), ("login-phone", "+9779841234567")], limits.Counted);
    }

    [Fact]
    public async Task PhoneLimitStopsEvenTheRightPasswordAsync()
    {
        var (handler, limits, credentials, _) = Create(new PasswordCheck.Matched(Account, AccountStatus.Active, "stamp-1"));
        limits.Exhausted.Add("login-phone");

        var result = await handler.HandleAsync(Command("+9779841234567"), CancellationToken.None);

        Assert.IsType<SignInResult.Limited>(result);
        Assert.Empty(credentials.Checked);
    }

    [Theory]
    [InlineData("9841234567")]
    [InlineData("+1 201 555 0123")]
    [InlineData("person")]
    [InlineData("person@")]
    public async Task UnusableNameChecksNothingAndCountsNoAccountAsync(string login)
    {
        var (handler, limits, credentials, events) = Create(new PasswordCheck.Matched(Account, AccountStatus.Active, "stamp-1"));

        var result = await handler.HandleAsync(Command(login), CancellationToken.None);

        Assert.IsType<SignInResult.InvalidCredentials>(result);
        Assert.Empty(credentials.Checked);
        Assert.Equal([("login-address", Address)], limits.Counted);
        Assert.Equal((LoginEvents.Failed, (Guid?)null, RegistrationFakes.Now), Assert.Single(events.Recorded));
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
    [InlineData(AccountStatus.Deleted)]
    [InlineData(AccountStatus.Banned)]
    public async Task OnlyActiveAccountsSignInAsync(AccountStatus status)
    {
        var (handler, _, _, events) = Create(new PasswordCheck.Matched(Account, status, "stamp-1"));

        var result = await handler.HandleAsync(Command(), CancellationToken.None);

        Assert.IsType<SignInResult.AccountUnavailable>(result);
        Assert.Equal((LoginEvents.Refused, (Guid?)Account, RegistrationFakes.Now), Assert.Single(events.Recorded));
    }

    [Fact]
    public async Task ARestrictedPersonGetsTheAccountPageAndNoSessionAsync()
    {
        var sessions = new DeviceSessionFakes.Sessions();
        var visits = new AccountPageFakes.Visits { Standing = AccountPageFakes.Banned };
        var (handler, _, _, events) = Create(new PasswordCheck.Matched(Account, AccountStatus.Banned, "stamp-1"),
            sessions, visits: visits);

        var restricted = Assert.IsType<SignInResult.Restricted>(
            await handler.HandleAsync(Command(), CancellationToken.None));

        Assert.Equal(AccountPageFakes.Banned, restricted.Visit.Standing);
        Assert.Equal((Account, restricted.Visit.Token, "stamp-1", RegistrationFakes.Now.AddMinutes(15)),
            Assert.Single(visits.Created));
        Assert.Equal((LoginEvents.Refused, (Guid?)Account, RegistrationFakes.Now), Assert.Single(events.Recorded));
        Assert.Empty(sessions.Admitted);
    }

    [Fact]
    public async Task NetworkLimitStopsTheAttemptBeforeAnythingElseAsync()
    {
        var (handler, limits, credentials, events) = Create(new PasswordCheck.Matched(Account, AccountStatus.Active, "stamp-1"));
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
        var (handler, limits, credentials, _) = Create(new PasswordCheck.Matched(Account, AccountStatus.Active, "stamp-1"));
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
        var (handler, limits, credentials, events) = Create(new PasswordCheck.Matched(Account, AccountStatus.Active, "stamp-1"));

        var result = await handler.HandleAsync(Command(email, password), CancellationToken.None);

        Assert.IsType<SignInResult.InvalidCredentials>(result);
        Assert.Equal([("login-address", Address)], limits.Counted);
        Assert.Empty(credentials.Checked);
        Assert.Equal((LoginEvents.Failed, (Guid?)null, RegistrationFakes.Now), Assert.Single(events.Recorded));
    }

    [Fact]
    public async Task OverlongPasswordIsNeverHashedAsync()
    {
        var (handler, _, credentials, _) = Create(new PasswordCheck.Matched(Account, AccountStatus.Active, "stamp-1"));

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
        Assert.Equal(new SharedLimit("login-phone", 10, TimeSpan.FromMinutes(15)), SignInHandler.PerPhone);
    }

    [Theory]
    [InlineData(" Person@Example.COM ", "Person@example.com")]
    [InlineData("+977 984-123-4567", "+9779841234567")]
    [InlineData("not-an-address", null)]
    [InlineData("9841234567", null)]
    [InlineData("person@", null)]
    [InlineData(null, null)]
    public async Task SignInPageFillsInOnlyAWellFormedHintAsync(string? hint, string? expected)
    {
        var page = await new GetSignInPageHandler(new RegistrationFakes.PhoneNumbers())
            .HandleAsync(new GetSignInPageQuery(hint), CancellationToken.None);

        Assert.Equal(expected, page.Login);
    }

    private static readonly byte[] LinkBinding = [.. Enumerable.Repeat((byte)9, 32)];

    [Fact]
    public async Task ARightPasswordAcceptsTheLinkOfferBeforeAdmissionAndSendsANoticeAsync()
    {
        var links = new SignInMethodFakes.Links(new LinkOfferOutcome.Linked(ExternalProvider.Google,
            "person@example.invalid"));
        var mail = new SignInMethodFakes.Mail();
        var sessions = new DeviceSessionFakes.Sessions();
        var (handler, _, _, events) = Create(new PasswordCheck.Matched(Account, AccountStatus.Active, "stamp-1"),
            sessions, links, mail);
        var offer = ExternalSignInRules.GenerateSecret();

        var result = await handler.HandleAsync(Command() with { Link = new LinkOffer(offer, LinkBinding) },
            CancellationToken.None);

        Assert.IsType<SignInResult.SignedIn>(result);
        var accepted = Assert.Single(links.Accepted);
        Assert.Equal(Account, accepted.User);
        Assert.Equal(System.Text.Encoding.UTF8.GetBytes("link-offer:" + offer), accepted.Verifier);
        Assert.Equal(LinkBinding, accepted.Binding);
        Assert.Equal([("person@example.invalid", "Google", true)], mail.Sent);
        Assert.Contains(events.Recorded, recorded => recorded.Type == LoginEvents.SignInMethodNotified);
        Assert.Single(sessions.Admitted);
    }

    [Fact]
    public async Task AWrongPasswordOrAnInactiveAccountNeverTouchesTheLinkOfferAsync()
    {
        var offer = new LinkOffer(ExternalSignInRules.GenerateSecret(), LinkBinding);
        foreach (PasswordCheck check in new PasswordCheck[]
                 {
                     new PasswordCheck.WrongPassword(Account), new PasswordCheck.NoMatch(null),
                     new PasswordCheck.Matched(Account, AccountStatus.Suspended, "stamp-1")
                 })
        {
            var links = new SignInMethodFakes.Links(new LinkOfferOutcome.Linked(ExternalProvider.Google, "a@b.invalid"));
            var (handler, _, _, _) = Create(check, links: links);

            await handler.HandleAsync(Command() with { Link = offer }, CancellationToken.None);

            Assert.Empty(links.Accepted);
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("short")]
    public async Task AMalformedOfferIsIgnoredAndTheSignInGoesOnAsync(string? token)
    {
        var links = new SignInMethodFakes.Links();
        var mail = new SignInMethodFakes.Mail();
        var (handler, _, _, _) = Create(new PasswordCheck.Matched(Account, AccountStatus.Active, "stamp-1"),
            links: links, mail: mail);

        var result = await handler.HandleAsync(Command() with { Link = new LinkOffer(token, LinkBinding) },
            CancellationToken.None);

        Assert.IsType<SignInResult.SignedIn>(result);
        Assert.Empty(links.Accepted);
        Assert.Empty(mail.Sent);
    }

    [Fact]
    public async Task AnOfferThatLinksNothingSendsNoNoticeAsync()
    {
        var mail = new SignInMethodFakes.Mail();
        var (handler, _, _, _) = Create(new PasswordCheck.Matched(Account, AccountStatus.Active, "stamp-1"),
            links: new SignInMethodFakes.Links(new LinkOfferOutcome.NotLinked()), mail: mail);

        var result = await handler.HandleAsync(Command() with
        {
            Link = new LinkOffer(ExternalSignInRules.GenerateSecret(), LinkBinding)
        }, CancellationToken.None);

        Assert.IsType<SignInResult.SignedIn>(result);
        Assert.Empty(mail.Sent);
        Assert.Equal(nameof(SignInCommand), (Command() with { Link = new LinkOffer("x", LinkBinding) }).ToString());
    }
}
