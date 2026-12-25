using WeCan.Application.Features.Staff.Accounts;
using WeCan.Application.Features.Staff.AuthenticateStaff;
using WeCan.Application.Features.Staff.CloseStaffAccount;
using WeCan.Application.Features.Staff.ConfirmStaffIdentity;
using WeCan.Application.Features.Staff.CreateManager;
using WeCan.Application.Features.Staff.Invitations;
using WeCan.Application.Features.Staff.InviteStaff;
using WeCan.Application.Features.Staff.Sessions;
using WeCan.Application.Features.Staff.SignInStaff;
using WeCan.Application.RateLimiting;
using WeCan.Domain.Features.Registration;
using WeCan.Domain.Features.Staff;
using Xunit;
using static WeCan.Application.Tests.RegistrationFakes;

namespace WeCan.Application.Tests;

/// <summary>The order of checks in the staff operations: limits, then rights, then input, then the database.</summary>
public sealed class StaffHandlerTests
{
    private static readonly StaffDashboard Dashboard = new(new Uri("https://staff.example/"));
    private readonly Limits limits = new();
    private readonly Sessions sessions = new();
    private readonly Accounts accounts = new();
    private readonly Mail mail = new();
    private readonly Clock clock = new();

    [Fact]
    public async Task SignInCountsTheNetworkThenTheAddressThenChecksAsync()
    {
        var result = await SignInAsync("Sita@Example.com", "a long password", "123456");
        var signedIn = Assert.IsType<SignInStaffResult.SignedIn>(result);
        Assert.True(StaffRules.IsWellFormedToken(signedIn.Token));
        Assert.Equal(["staff-login-address 192.0.2.1", "staff-login-email SITA@EXAMPLE.COM"], limits.Counted);
        Assert.Equal(new Hasher().StaffSessionVerifier(signedIn.Token), sessions.Attempts.Single().TokenVerifier);
    }

    [Theory]
    [InlineData("staff-login-address", 1)]
    [InlineData("staff-login-email", 2)]
    public async Task ALimitedSignInChecksNoPasswordAsync(string exhausted, int counted)
    {
        limits.Exhausted.Add(exhausted);
        Assert.IsType<SignInStaffResult.Limited>(await SignInAsync("sita@example.com", "a long password", "123456"));
        Assert.Equal(counted, limits.Counted.Count);
        Assert.Empty(sessions.Attempts);
    }

    [Theory]
    [InlineData(null, "password", "123456")]
    [InlineData("nobody", "password", "123456")]
    [InlineData("sita@example.com", null, "123456")]
    [InlineData("sita@example.com", "", "123456")]
    [InlineData("sita@example.com", "password", " ")]
    public async Task AnIncompleteSignInCostsOnlyTheNetworkLimitAsync(string? email, string? password, string? code)
    {
        Assert.IsType<SignInStaffResult.InvalidCredentials>(await SignInAsync(email, password, code));
        Assert.IsType<SignInStaffResult.InvalidCredentials>(
            await SignInAsync("sita@example.com", new string('a', 257), "123456"));
        Assert.All(limits.Counted, entry => Assert.StartsWith("staff-login-address", entry, StringComparison.Ordinal));
        Assert.Empty(sessions.Attempts);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("header.payload.signature")]
    public async Task AMalformedBearerNeverReachesTheDatabaseAsync(string? token)
    {
        var handler = new AuthenticateStaffHandler(sessions, new Hasher(), clock);
        Assert.Null(await handler.HandleAsync(token, CancellationToken.None));
        Assert.Equal(0, sessions.Finds);
        Assert.NotNull(await handler.HandleAsync(StaffRules.GenerateToken(), CancellationToken.None));
    }

    [Fact]
    public async Task OnlyWrongCodesCountTowardsTheConfirmationLimitAsync()
    {
        var access = Access(StaffRole.Manager);
        var handler = new ConfirmStaffIdentityHandler(new Caller(access), sessions, limits, clock);
        sessions.CodeIsRight = false;
        Assert.IsType<ConfirmStaffIdentityResult.WrongCode>(await handler.HandleAsync("123456", CancellationToken.None));
        Assert.Empty(limits.Reset);
        sessions.CodeIsRight = true;
        var confirmed = Assert.IsType<ConfirmStaffIdentityResult.Confirmed>(
            await handler.HandleAsync("123456", CancellationToken.None));
        Assert.Equal(Now + StaffRules.ConfirmedFor, confirmed.Until);
        Assert.Equal([$"staff-confirm-session {access.SessionId:D}"], limits.Reset);
        limits.Exhausted.Add("staff-confirm-session");
        Assert.IsType<ConfirmStaffIdentityResult.Limited>(await handler.HandleAsync("123456", CancellationToken.None));
    }

    [Fact]
    public async Task RightsAreCheckedBeforeInputAsync()
    {
        var empty = new InviteStaffCommand(null, null, null, null, HasNoAccount: false, null);
        Assert.IsType<InviteStaffResult.Forbidden>(await InviteAsync(null, empty));
        Assert.IsType<InviteStaffResult.Forbidden>(await InviteAsync(Access(StaffRole.Staff), empty));
        clock.Current = Now + StaffRules.ConfirmedFor;
        Assert.IsType<InviteStaffResult.ConfirmationRequired>(await InviteAsync(Access(StaffRole.Manager), empty));
        clock.Current = Now;
        Assert.Equal(new InviteStaffResult.Invalid("email"), await InviteAsync(Access(StaffRole.Manager), empty));
        Assert.Empty(accounts.Invited);
        Assert.Empty(mail.Sent);
    }

    [Theory]
    [InlineData(null, false, "username")]
    [InlineData("no such person", false, "username")]
    [InlineData("no such person", true, "username")]
    [InlineData("sita.rai", true, "hasNoAccount")]
    public async Task AnInvitationAlwaysAnswersWhetherThereIsAnAccountAsync(string? username, bool none, string field)
    {
        var command = new InviteStaffCommand("sita@example.com", "Sita Rai", "staff", username, none, "Joins");
        Assert.Equal(new InviteStaffResult.Invalid(field), await InviteAsync(Access(StaffRole.Manager), command));
        var server = new CreateManagerHandler(accounts, Issuer(), clock);
        Assert.IsType<CreateManagerResult.AccountUnanswered>(await server.HandleAsync("boss@example.com", "Boss",
            username, none, CancellationToken.None));
        Assert.Empty(accounts.Invited);
    }

    [Fact]
    public async Task AnInvitationIsStoredAsAVerifierAndSentAsALinkAsync()
    {
        var command = new InviteStaffCommand("sita@example.com", "Sita Rai", "staff", "sita.rai",
            HasNoAccount: false, "Joins");
        var invited = Assert.IsType<InviteStaffResult.Invited>(await InviteAsync(Access(StaffRole.Manager), command));
        Assert.True(invited.EmailSent);
        var (email, link) = Assert.Single(mail.Sent);
        Assert.Equal("sita@example.com", email);
        Assert.Equal("https://staff.example/invitation", link.GetLeftPart(UriPartial.Query));
        Assert.Equal(new Hasher().StaffInvitationVerifier(link.Fragment[1..]), accounts.Invited.Single().InvitationVerifier);
    }

    [Fact]
    public async Task ManagersCannotCloseThemselvesAsync()
    {
        var access = Access(StaffRole.Manager);
        var handler = new CloseStaffAccountHandler(new Caller(access), accounts, clock);
        Assert.IsType<CloseStaffAccountResult.Oneself>(
            await handler.HandleAsync(access.StaffId, "Leaving", CancellationToken.None));
        Assert.IsType<CloseStaffAccountResult.NotFound>(
            await handler.HandleAsync(Guid.NewGuid(), "Leaving", CancellationToken.None));
    }

    [Theory]
    [InlineData(FirstManagerOutcome.Created, true)]
    [InlineData(FirstManagerOutcome.Reset, true)]
    [InlineData(FirstManagerOutcome.ManagerExists, false)]
    [InlineData(FirstManagerOutcome.AlreadyStaff, false)]
    public async Task TheServerCommandShowsALinkOnlyForItsOwnManagerAsync(FirstManagerOutcome outcome, bool link)
    {
        accounts.First = outcome;
        var handler = new CreateManagerHandler(accounts, Issuer(), clock);
        var result = await handler.HandleAsync("boss@example.com", "Boss", usernameInput: null,
            hasNoAccount: true, CancellationToken.None);
        Assert.Equal(link, result is CreateManagerResult.Ready);
        Assert.Empty(mail.Sent);
    }

    private Task<SignInStaffResult> SignInAsync(string? email, string? password, string? code) =>
        new SignInStaffHandler(limits, sessions, new Hasher(), clock).HandleAsync(
            new SignInStaffCommand(email, password, code, "192.0.2.1"), CancellationToken.None);

    private Task<InviteStaffResult> InviteAsync(StaffAccess? access, InviteStaffCommand command) =>
        new InviteStaffHandler(new Caller(access), accounts, Issuer(), clock).HandleAsync(command, CancellationToken.None);

    private StaffInvitationIssuer Issuer() => new(new Hasher(), Dashboard, mail);

    private static StaffAccess Access(StaffRole role) => new(Guid.NewGuid(), Guid.NewGuid(), role, Now);

    private sealed class Caller(StaffAccess? access) : ICurrentStaff
    {
        public StaffAccess? GetAccess() => access;
    }

    private sealed class Limits : ISharedRateLimits
    {
        public List<string> Counted { get; } = [];
        public List<string> Reset { get; } = [];
        public HashSet<string> Exhausted { get; } = [];

        public Task<TimeSpan?> TryAcquireAsync(SharedLimit limit, string partition, CancellationToken cancellationToken)
        {
            Counted.Add($"{limit.Name} {partition}");
            return Task.FromResult<TimeSpan?>(Exhausted.Contains(limit.Name) ? TimeSpan.FromMinutes(2) : null);
        }

        public Task<SharedLimitUsage> AcquireAsync(SharedLimit limit, string partition,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task ResetAsync(SharedLimit limit, string partition, CancellationToken cancellationToken)
        {
            Reset.Add($"{limit.Name} {partition}");
            return Task.CompletedTask;
        }
    }

    private sealed class Sessions : IStaffSessions
    {
        public List<StaffSignInAttempt> Attempts { get; } = [];
        public int Finds { get; private set; }
        public bool CodeIsRight { get; set; } = true;

        public Task<StartedStaffSession?> StartAsync(StaffSignInAttempt attempt, CancellationToken cancellationToken)
        {
            Attempts.Add(attempt);
            return Task.FromResult<StartedStaffSession?>(new(Guid.NewGuid(), attempt.At + StaffRules.SessionLifetime));
        }

        public Task<StaffAccess?> FindAsync(byte[] tokenVerifier, DateTimeOffset now, CancellationToken cancellationToken)
        {
            Finds++;
            return Task.FromResult<StaffAccess?>(Access(StaffRole.Staff));
        }

        public Task<bool> ConfirmAsync(Guid sessionId, string code, DateTimeOffset now,
            CancellationToken cancellationToken) => Task.FromResult(CodeIsRight);

        public Task EndAsync(Guid sessionId, DateTimeOffset now, CancellationToken cancellationToken) =>
            Task.CompletedTask;
    }

    private sealed class Accounts : IStaffAccounts
    {
        public List<NewStaffMember> Invited { get; } = [];
        public FirstManagerOutcome First { get; set; } = FirstManagerOutcome.Created;

        public Task<StaffMember?> FindAsync(Guid staffId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<StaffMember>> ListAsync(CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<StaffInvitationOutcome> InviteAsync(NewStaffMember member, StaffChange change,
            CancellationToken cancellationToken)
        {
            Invited.Add(member);
            return Task.FromResult<StaffInvitationOutcome>(new StaffInvitationOutcome.Invited(new StaffMember(
                Guid.NewGuid(), member.Name.Value, member.Email.Address, member.Role, StaffStatus.Invited,
                member.Username?.Value, StaffAppAccount.Unknown, change.At, ClosedAt: null)));
        }

        public Task<FirstManagerOutcome> CreateManagerAsync(EmailDestination email, StaffName name,
            Username? username, byte[] invitationVerifier, DateTimeOffset now, CancellationToken cancellationToken) => Task.FromResult(First);

        public Task<StaffChangeOutcome> ResetAsync(Guid staffId, byte[] invitationVerifier, StaffChange change,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<StaffChangeOutcome> CloseAsync(Guid staffId, StaffChange change,
            CancellationToken cancellationToken) =>
            Task.FromResult<StaffChangeOutcome>(new StaffChangeOutcome.NotFound());
    }

    private sealed class Mail : IStaffInvitationEmailSender
    {
        public List<(string Email, Uri Link)> Sent { get; } = [];

        public Task<bool> SendStaffInvitationAsync(string email, Uri link, TimeSpan expiresIn,
            CancellationToken cancellationToken)
        {
            Sent.Add((email, link));
            return Task.FromResult(true);
        }
    }
}
