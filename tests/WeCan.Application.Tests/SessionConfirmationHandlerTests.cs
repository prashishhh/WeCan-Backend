using System.Text;
using WeCan.Application.Features.Login.CompleteSessionConfirmation;
using WeCan.Application.Features.Login.ConfirmSession;
using WeCan.Application.Features.Login.ExternalSignIn;
using WeCan.Application.Features.Login.Sessions;
using WeCan.Application.Features.Login.SignIn;
using WeCan.Application.Features.Login.StartSessionConfirmation;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Application.RateLimiting;
using WeCan.Domain.Features.Login;
using WeCan.Domain.Features.Users;
using Xunit;
using Hasher = WeCan.Application.Tests.RegistrationFakes.Hasher;

namespace WeCan.Application.Tests;

public sealed class SessionConfirmationHandlerTests
{
    private const string Challenge = "E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM";
    private const string Verifier = "dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk";
    private static readonly Guid Account = Guid.Parse("5d6e7f80-91a2-4bc3-8d4e-5f6a7b8c9d15");
    private static readonly Guid Stranger = Guid.Parse("5d6e7f80-91a2-4bc3-8d4e-5f6a7b8c9d16");
    private static readonly Guid Session = Guid.Parse("6e7f8091-a2b3-4cd4-8e5f-6a7b8c9d0e17");

    private sealed class Caller(CallerIdentity? identity) : ICurrentCaller
    {
        public CallerIdentity? GetIdentity() => identity;
    }

    private sealed class Confirmations : ISessionConfirmations
    {
        public bool Startable { get; set; } = true;
        public Guid? Open { get; set; } = Account;
        public bool Approvable { get; set; } = true;
        public SessionConfirmationOutcome Outcome { get; set; } = SessionConfirmationOutcome.Confirmed;
        public List<NewSessionConfirmation> Started { get; } = [];
        public List<SessionApproval> Approved { get; } = [];
        public List<SessionConfirmationAttempt> Attempts { get; } = [];

        public Task<bool> StartAsync(NewSessionConfirmation confirmation, CancellationToken cancellationToken)
        {
            Started.Add(confirmation);
            return Task.FromResult(Startable);
        }

        public Task<Guid?> FindOpenAsync(byte[] confirmationVerifier, DateTimeOffset now,
            CancellationToken cancellationToken) => Task.FromResult(Open);

        public Task<bool> ApproveAsync(SessionApproval approval, CancellationToken cancellationToken)
        {
            Approved.Add(approval);
            return Task.FromResult(Approvable);
        }

        public Task<SessionConfirmationOutcome> CompleteAsync(SessionConfirmationAttempt attempt,
            CancellationToken cancellationToken)
        {
            Attempts.Add(attempt);
            return Task.FromResult(Outcome);
        }
    }

    private sealed class Page(PasswordCheck? check = null, ExternalIdentity? identity = null, Guid? linked = null)
        : ISharedRateLimits, IPasswordCredentials, IExternalSignInTickets, IExternalAccounts, ILoginEvents
    {
        public bool Limited { get; set; }
        public int Checked { get; private set; }
        public List<string> Recorded { get; } = [];

        public ConfirmSessionHandler Handler(Confirmations confirmations)
        {
            var clock = new RegistrationFakes.Clock();
            return new ConfirmSessionHandler(confirmations,
                new PasswordGate(this, this, new RegistrationFakes.PhoneNumbers(), this, clock), this, this, this,
                new Hasher(), clock);
        }

        public Task<TimeSpan?> TryAcquireAsync(SharedLimit limit, string partition,
            CancellationToken cancellationToken) =>
            Task.FromResult<TimeSpan?>(Limited ? TimeSpan.FromMinutes(3) : null);

        public Task<SharedLimitUsage> AcquireAsync(SharedLimit limit, string partition,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task ResetAsync(SharedLimit limit, string partition, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<PasswordCheck> CheckAsync(LoginName name, string password, CancellationToken cancellationToken)
        {
            Checked++;
            return Task.FromResult(check!);
        }

        public Task CreateAsync(NewExternalTicket ticket, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<ExternalIdentity?> ConsumeAsync(byte[] ticketVerifier, byte[] requestBinding, DateTimeOffset now,
            CancellationToken cancellationToken) => Task.FromResult(identity);

        public Task<ExternalResolution> ResolveAsync(ExternalIdentity person, ProviderSignUp signUp,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException("A confirmation never signs in or up.");

        public Task<Guid?> FindLinkedAsync(ExternalIdentity person, CancellationToken cancellationToken) =>
            Task.FromResult(linked);

        public Task RecordAsync(string eventType, Guid? userId, DateTimeOffset occurredAt,
            CancellationToken cancellationToken)
        {
            Recorded.Add(eventType);
            return Task.CompletedTask;
        }
    }

    private static readonly ExternalIdentity Google = new(ExternalProvider.Google, "subject", "a@example.invalid");

    private static Caller Signed() => new(new CallerIdentity.Account(Account, Session));

    private static ConfirmSessionCommand Command(ConfirmationProof? proof, string? confirmation = null,
        string? challenge = Challenge) => new(confirmation ?? ExternalSignInRules.GenerateSecret(), challenge, proof);

    private static ConfirmationProof.Password Password() => new("a@example.com", "a long password", "203.0.113.7");

    private static ConfirmationProof.Provider Provider() => new(ExternalSignInRules.GenerateSecret(), new byte[32]);

    private static PasswordCheck.Matched Matched(Guid user) => new(user, AccountStatus.Active, "stamp");

    [Fact]
    public async Task StartKeepsOnlyAVerifierAsync()
    {
        var confirmations = new Confirmations();

        var result = await new StartSessionConfirmationHandler(Signed(), confirmations, new Hasher(),
            new RegistrationFakes.Clock()).HandleAsync(CancellationToken.None);

        var started = Assert.IsType<StartSessionConfirmationResult.Started>(result);
        var stored = Assert.Single(confirmations.Started);
        Assert.Equal((Account, Session), (stored.UserId, stored.SessionId));
        Assert.Equal(Encoding.UTF8.GetBytes("session-confirmation:" + started.Confirmation),
            stored.ConfirmationVerifier);
        Assert.Equal(RegistrationFakes.Now + SessionConfirmationRules.ConfirmationLifetime, started.ExpiresAt);
        Assert.DoesNotContain(started.Confirmation, started.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task OnlyALiveSessionOfWeCanStartsOrCompletesAsync()
    {
        var confirmations = new Confirmations
        {
            Startable = false,
            Outcome = SessionConfirmationOutcome.Unavailable
        };
        var external = new Caller(new CallerIdentity.External("https://identity.example.invalid", "alice"));
        var clock = new RegistrationFakes.Clock();
        var command = new CompleteSessionConfirmationCommand(ExternalSignInRules.GenerateSecret(), Verifier);

        Assert.IsType<StartSessionConfirmationResult.Forbidden>(await new StartSessionConfirmationHandler(external,
            confirmations, new Hasher(), clock).HandleAsync(CancellationToken.None));
        Assert.IsType<CompleteSessionConfirmationResult.Forbidden>(await new CompleteSessionConfirmationHandler(
            external, confirmations, new Hasher(), clock).HandleAsync(command, CancellationToken.None));
        Assert.Empty(confirmations.Started);
        Assert.Empty(confirmations.Attempts);
        Assert.IsType<StartSessionConfirmationResult.Forbidden>(await new StartSessionConfirmationHandler(Signed(),
            confirmations, new Hasher(), clock).HandleAsync(CancellationToken.None));
        Assert.IsType<CompleteSessionConfirmationResult.Forbidden>(await new CompleteSessionConfirmationHandler(
            Signed(), confirmations, new Hasher(), clock).HandleAsync(command, CancellationToken.None));
    }

    [Fact]
    public async Task TheRightPasswordGivesACodeBoundToTheChallengeAsync()
    {
        var confirmations = new Confirmations();
        var page = new Page(Matched(Account));

        var result = await page.Handler(confirmations).HandleAsync(Command(Password()), CancellationToken.None);

        var confirmed = Assert.IsType<ConfirmSessionResult.Confirmed>(result);
        var approval = Assert.Single(confirmations.Approved);
        Assert.Equal((Account, Challenge), (approval.UserId, approval.CodeChallenge));
        Assert.Equal(Encoding.UTF8.GetBytes("confirmation-code:" + confirmed.Code), approval.CodeVerifier);
        Assert.Equal(RegistrationFakes.Now + SessionConfirmationRules.CodeLifetime, approval.CodeExpiresAt);
        Assert.Empty(page.Recorded);
    }

    [Fact]
    public async Task AnythingElseGivesNoCodeAsync()
    {
        var confirmations = new Confirmations();
        async Task<ConfirmSessionResult> AnswerAsync(Page page, ConfirmSessionCommand command) =>
            await page.Handler(confirmations).HandleAsync(command, CancellationToken.None);

        Assert.IsType<ConfirmSessionResult.Open>(await AnswerAsync(new Page(), Command(null)));
        Assert.IsType<ConfirmSessionResult.Open>(await AnswerAsync(new Page(), Command(Provider())));
        Assert.IsType<ConfirmSessionResult.InvalidCredentials>(await AnswerAsync(
            new Page(new PasswordCheck.WrongPassword(Account)), Command(Password())));
        Assert.IsType<ConfirmSessionResult.OtherAccount>(await AnswerAsync(new Page(Matched(Stranger)),
            Command(Password())));
        Assert.IsType<ConfirmSessionResult.OtherAccount>(await AnswerAsync(new Page(identity: Google),
            Command(Provider())));
        Assert.IsType<ConfirmSessionResult.OtherAccount>(await AnswerAsync(new Page(identity: Google,
            linked: Stranger), Command(Provider())));
        Assert.IsType<ConfirmSessionResult.Limited>(await AnswerAsync(new Page { Limited = true },
            Command(Password())));
        Assert.Empty(confirmations.Approved);
    }

    [Fact]
    public async Task AClosedConfirmationChecksNoPasswordAsync()
    {
        var page = new Page(Matched(Account));

        Assert.IsType<ConfirmSessionResult.Expired>(await page.Handler(new Confirmations { Open = null })
            .HandleAsync(Command(Password()), CancellationToken.None));
        Assert.IsType<ConfirmSessionResult.Expired>(await page.Handler(new Confirmations())
            .HandleAsync(Command(Password(), "nonsense"), CancellationToken.None));
        Assert.IsType<ConfirmSessionResult.Expired>(await page.Handler(new Confirmations())
            .HandleAsync(Command(Password(), challenge: null), CancellationToken.None));
        Assert.Equal(0, page.Checked);

        // It was open, and closed while the password was checked.
        Assert.IsType<ConfirmSessionResult.Expired>(await page.Handler(new Confirmations { Approvable = false })
            .HandleAsync(Command(Password()), CancellationToken.None));
    }

    [Fact]
    public async Task ALinkedProviderGivesACodeAsync()
    {
        var page = new Page(identity: Google, linked: Account);

        Assert.IsType<ConfirmSessionResult.Confirmed>(await page.Handler(new Confirmations())
            .HandleAsync(Command(Provider()), CancellationToken.None));
        Assert.Equal([LoginEvents.ExternalAuthenticated], page.Recorded);
    }

    [Fact]
    public async Task CompletingTellsUntilWhenAsync()
    {
        var confirmations = new Confirmations();
        var handler = new CompleteSessionConfirmationHandler(Signed(), confirmations, new Hasher(),
            new RegistrationFakes.Clock());
        var code = ExternalSignInRules.GenerateSecret();

        var result = await handler.HandleAsync(new CompleteSessionConfirmationCommand(code, Verifier),
            CancellationToken.None);

        Assert.Equal(RegistrationFakes.Now + SessionConfirmationRules.RecentConfirmation,
            Assert.IsType<CompleteSessionConfirmationResult.Confirmed>(result).Until);
        var attempt = Assert.Single(confirmations.Attempts);
        Assert.Equal((Account, Session, Verifier), (attempt.UserId, attempt.SessionId, attempt.PkceVerifier));
        Assert.Equal(Encoding.UTF8.GetBytes("confirmation-code:" + code), attempt.CodeVerifier);
    }

    [Theory]
    [InlineData(null, Verifier)]
    [InlineData("nonsense", Verifier)]
    [InlineData("dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk", "short")]
    [InlineData("dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk", null)]
    public async Task AMalformedCodeIsNotLookedUpAsync(string? code, string? verifier)
    {
        var confirmations = new Confirmations();

        Assert.IsType<CompleteSessionConfirmationResult.Rejected>(await new CompleteSessionConfirmationHandler(
            Signed(), confirmations, new Hasher(), new RegistrationFakes.Clock()).HandleAsync(
            new CompleteSessionConfirmationCommand(code, verifier), CancellationToken.None));
        Assert.Empty(confirmations.Attempts);
    }
}
