using System.Text;
using WeCan.Application.Features.Login.CompleteAppleSignIn;
using WeCan.Application.Features.Login.CompleteGoogleSignIn;
using WeCan.Application.Features.Login.ExternalSignIn;
using WeCan.Application.Features.Login.SignIn;
using WeCan.Application.Features.Login.SignInMethods;
using WeCan.Application.Features.Registration.RedeemRegistrationHandoff;
using WeCan.Domain.Features.Login;
using Xunit;
using Hasher = WeCan.Application.Tests.RegistrationFakes.Hasher;

namespace WeCan.Application.Tests;

public sealed class ExternalSignInHandlerTests
{
    private const string Challenge = "E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM";
    private const string Verifier = "dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk";
    private static readonly Guid UserId = Guid.Parse("0b1c2d3e-4f50-4a61-8b72-9c83d4e5f601");
    private static readonly byte[] Binding = new byte[32];
    private static readonly SignInDevice Device = new("wecan-app", ["profile:read"], "iPhone");
    private static readonly ExternalIdentity Identity = new(ExternalProvider.Google, "google-subject", "a@example.invalid");

    private sealed class Tickets(ExternalIdentity? identity = null) : IExternalSignInTickets
    {
        public List<NewExternalTicket> Created { get; } = [];
        public List<(byte[] Verifier, byte[] Binding)> Consumed { get; } = [];

        public Task CreateAsync(NewExternalTicket ticket, CancellationToken cancellationToken)
        {
            Created.Add(ticket);
            return Task.CompletedTask;
        }

        public Task<ExternalIdentity?> ConsumeAsync(byte[] ticketVerifier, byte[] requestBinding, DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            Consumed.Add((ticketVerifier, requestBinding));
            return Task.FromResult(identity);
        }
    }

    private sealed class Accounts(ExternalResolution resolution) : IExternalAccounts
    {
        public List<(ExternalIdentity Identity, ProviderSignUp SignUp)> Resolved { get; } = [];

        public Task<ExternalResolution> ResolveAsync(ExternalIdentity identity, ProviderSignUp signUp,
            CancellationToken cancellationToken)
        {
            Resolved.Add((identity, signUp));
            return Task.FromResult(resolution);
        }

        public Task<Guid?> FindLinkedAsync(ExternalIdentity identity, CancellationToken cancellationToken) =>
            throw new NotSupportedException("The sign-in page never looks up a link alone.");
    }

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

    private sealed class Handoffs(HandoffOutcome outcome) : IRegistrationHandoffs
    {
        public List<HandoffAttempt> Attempts { get; } = [];

        public Task<HandoffOutcome> RedeemAsync(HandoffAttempt attempt, CancellationToken cancellationToken)
        {
            Attempts.Add(attempt);
            return Task.FromResult(outcome);
        }
    }

    private static readonly byte[] OfferBinding = [.. Enumerable.Repeat((byte)7, 32)];

    private static ExternalSignInHandler Handler(Tickets tickets, Accounts accounts, Events events,
        DeviceSessionFakes.Sessions? sessions = null, SignInMethodFakes.Offers? offers = null)
    {
        var clock = new RegistrationFakes.Clock();
        return new ExternalSignInHandler(tickets, accounts, offers ?? new SignInMethodFakes.Offers(), new Hasher(),
            events, DeviceSessionFakes.Admission(sessions ?? new DeviceSessionFakes.Sessions(), events, clock), clock);
    }

    private static ExternalSignInCommand Command(string? ticket = null, string? challenge = Challenge) =>
        new(ticket ?? ExternalSignInRules.GenerateSecret(), Binding, challenge, Device, OfferBinding);

    [Fact]
    public async Task ALinkedIdentityGoesThroughDeviceAdmissionAsync()
    {
        var sessions = new DeviceSessionFakes.Sessions();
        var events = new Events();
        var ticket = ExternalSignInRules.GenerateSecret();
        var tickets = new Tickets(Identity);

        var result = await Handler(tickets, new Accounts(new ExternalResolution.Linked(UserId)), events, sessions)
            .HandleAsync(Command(ticket), CancellationToken.None);

        var account = Assert.IsType<ExternalSignInResult.Account>(result);
        Assert.IsType<SignInResult.SignedIn>(account.Admission);
        Assert.Equal(UserId, Assert.Single(sessions.Admitted).UserId);
        Assert.Equal(Encoding.UTF8.GetBytes("ticket:" + ticket), Assert.Single(tickets.Consumed).Verifier);
        Assert.Contains((LoginEvents.ExternalAuthenticated, (Guid?)UserId), events.Recorded);
    }

    [Fact]
    public async Task ANewIdentityGetsAHandoffCodeBoundToTheChallengeAsync()
    {
        var accounts = new Accounts(new ExternalResolution.SignUpStarted(false));

        var result = await Handler(new Tickets(Identity), accounts, new Events())
            .HandleAsync(Command(), CancellationToken.None);

        var signUp = Assert.IsType<ExternalSignInResult.SignUp>(result);
        Assert.True(ExternalSignInRules.IsWellFormedSecret(signUp.HandoffCode));
        Assert.Equal(ExternalSignInRules.StoredName(Identity.Provider), signUp.ProviderName);
        var (identity, request) = Assert.Single(accounts.Resolved);
        Assert.Equal(Identity, identity);
        Assert.Equal(Challenge, request.CodeChallenge);
        Assert.Equal(Encoding.UTF8.GetBytes("handoff:" + signUp.HandoffCode), request.HandoffVerifier);
        Assert.DoesNotContain(signUp.HandoffCode, signUp.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnAddressInUseIsRecordedWithoutAnAccountAndOffersALinkAsync()
    {
        var events = new Events();
        var offers = new SignInMethodFakes.Offers();
        var result = await Handler(new Tickets(Identity), new Accounts(new ExternalResolution.AddressInUse()), events,
            offers: offers).HandleAsync(Command(), CancellationToken.None);

        var inUse = Assert.IsType<ExternalSignInResult.AddressInUse>(result);
        Assert.Equal("Google", inUse.ProviderName);
        Assert.True(ExternalSignInRules.IsWellFormedSecret(inUse.Offer));
        Assert.Equal(RegistrationFakes.Now + SignInMethodRules.LinkOfferLifetime, inUse.OfferExpiresAt);
        Assert.DoesNotContain(inUse.Offer, inUse.ToString(), StringComparison.Ordinal);
        Assert.Equal([(LoginEvents.ExternalAddressInUse, (Guid?)null)], events.Recorded);

        // Only the keyed verifier and the normalized address are stored, bound to the request's parameters.
        var offer = Assert.Single(offers.Created);
        Assert.Equal(Encoding.UTF8.GetBytes("link-offer:" + inUse.Offer), offer.OfferVerifier);
        Assert.Equal(OfferBinding, offer.RequestBinding);
        Assert.Equal((ExternalProvider.Google, "google-subject", "A@EXAMPLE.INVALID"),
            (offer.Provider, offer.Subject, offer.EmailLookup));
        Assert.Equal(inUse.OfferExpiresAt, offer.ExpiresAt);
    }

    [Theory]
    [InlineData(null, Challenge)]
    [InlineData("short", Challenge)]
    [InlineData("valid", null)]
    [InlineData("valid", "too-short")]
    public async Task MalformedInputNeverReachesTheStoresAsync(string? ticket, string? challenge)
    {
        var tickets = new Tickets(Identity);
        var accounts = new Accounts(new ExternalResolution.SignUpStarted(false));
        var command = new ExternalSignInCommand(ticket == "valid" ? ExternalSignInRules.GenerateSecret() : ticket,
            Binding, challenge, Device, OfferBinding);

        var result = await Handler(tickets, accounts, new Events()).HandleAsync(command, CancellationToken.None);

        Assert.IsType<ExternalSignInResult.TicketRejected>(result);
        Assert.Empty(tickets.Consumed);
        Assert.Empty(accounts.Resolved);
    }

    [Fact]
    public async Task AnUnknownTicketResolvesNothingAsync()
    {
        var accounts = new Accounts(new ExternalResolution.Linked(UserId));
        var result = await Handler(new Tickets(identity: null), accounts, new Events())
            .HandleAsync(Command(), CancellationToken.None);

        Assert.IsType<ExternalSignInResult.TicketRejected>(result);
        Assert.Empty(accounts.Resolved);
    }

    [Theory]
    [InlineData("a@example.invalid", true, "a@example.invalid")]
    [InlineData("a@example.invalid", false, null)]
    [InlineData("not an address", true, null)]
    [InlineData(null, true, null)]
    public async Task OnlyAVerifiedAddressIsKeptAsync(string? email, bool verified, string? kept)
    {
        var tickets = new Tickets();
        var result = await new CompleteGoogleSignInHandler(Issuer(tickets))
            .HandleAsync(new ProviderAnswer("google-subject", email, verified, Binding), CancellationToken.None);

        var accepted = Assert.IsType<ProviderAnswerResult.Accepted>(result);
        var ticket = Assert.Single(tickets.Created);
        Assert.Equal(new ExternalIdentity(ExternalProvider.Google, "google-subject", kept), ticket.Identity);
        Assert.Equal(Encoding.UTF8.GetBytes("ticket:" + accepted.Ticket), ticket.TicketVerifier);
        Assert.Equal(RegistrationFakes.Now + ExternalSignInRules.TicketLifetime, ticket.ExpiresAt);
        Assert.Same(Binding, ticket.RequestBinding);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("subject with spaces")]
    public async Task AnUnusableSubjectStoresNoTicketAsync(string? subject)
    {
        var tickets = new Tickets();
        var result = await new CompleteGoogleSignInHandler(Issuer(tickets))
            .HandleAsync(new ProviderAnswer(subject, null, false, Binding), CancellationToken.None);

        Assert.IsType<ProviderAnswerResult.Invalid>(result);
        Assert.Empty(tickets.Created);
    }

    [Theory]
    [InlineData("abc123@privaterelay.appleid.com", "abc123@privaterelay.appleid.com")]
    [InlineData(null, null)]
    public async Task AppleAnswersKeepARelayAddressOrNoneAsync(string? email, string? kept)
    {
        var tickets = new Tickets();
        var result = await new CompleteAppleSignInHandler(Issuer(tickets), new AccountDeletionFakes.AppleTokens(),
                new RegistrationFakes.Clock())
            .HandleAsync(new ProviderAnswer("001234.abcdef.1234", email, email is not null, Binding),
                CancellationToken.None);

        Assert.IsType<ProviderAnswerResult.Accepted>(result);
        Assert.Equal(new ExternalIdentity(ExternalProvider.Apple, "001234.abcdef.1234", kept),
            Assert.Single(tickets.Created).Identity);
    }

    [Theory]
    [InlineData("apple-refresh-token", true)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public async Task AppleKeepsItsRefreshTokenOnlyForAnAcceptedAnswerAsync(string? token, bool kept)
    {
        var tokens = new AccountDeletionFakes.AppleTokens();

        await new CompleteAppleSignInHandler(Issuer(new Tickets()), tokens, new RegistrationFakes.Clock())
            .HandleAsync(new ProviderAnswer("001234.abcdef.1234", null, false, Binding, token), CancellationToken.None);

        Assert.Equal(kept ? [("001234.abcdef.1234", token!)] : [], tokens.Stored);
    }

    [Fact]
    public async Task AnOversizedAppleTokenIsNotKeptAsync()
    {
        var tokens = new AccountDeletionFakes.AppleTokens();

        await new CompleteAppleSignInHandler(Issuer(new Tickets()), tokens, new RegistrationFakes.Clock())
            .HandleAsync(new ProviderAnswer("001234.abcdef.1234", null, false, Binding, new string('a', 2049)),
                CancellationToken.None);

        Assert.Empty(tokens.Stored);
    }

    [Fact]
    public async Task AnAddressInUseNamesTheProviderAsync()
    {
        var apple = new ExternalIdentity(ExternalProvider.Apple, "001234.abcdef.1234", "a@example.invalid");
        var result = await Handler(new Tickets(apple), new Accounts(new ExternalResolution.AddressInUse()), new Events())
            .HandleAsync(Command(), CancellationToken.None);

        Assert.Equal("Apple", Assert.IsType<ExternalSignInResult.AddressInUse>(result).ProviderName);
    }

    private static ExternalTicketIssuer Issuer(Tickets tickets) =>
        new(tickets, new Hasher(), new RegistrationFakes.Clock());

    [Fact]
    public async Task ARedeemedHandoffIssuesAHashedTokenAsync()
    {
        var handoffs = new Handoffs(new HandoffOutcome.Redeemed(RegistrationFakes.Now.AddMinutes(30),
            RegistrationFakes.Now.AddHours(24)));
        var code = ExternalSignInRules.GenerateSecret();

        var result = await new RedeemRegistrationHandoffHandler(handoffs, new Hasher(), new RegistrationFakes.Clock())
            .HandleAsync(new RedeemRegistrationHandoffCommand(code, Verifier), CancellationToken.None);

        var redeemed = Assert.IsType<RedeemRegistrationHandoffResult.Redeemed>(result);
        var attempt = Assert.Single(handoffs.Attempts);
        Assert.Equal(Encoding.UTF8.GetBytes("handoff:" + code), attempt.HandoffVerifier);
        Assert.Equal(Encoding.UTF8.GetBytes("token:" + redeemed.RegistrationToken), attempt.TokenVerifier);
        Assert.Equal(Verifier, attempt.CodeVerifier);
        Assert.DoesNotContain(Verifier, attempt.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null, Verifier)]
    [InlineData("short", Verifier)]
    [InlineData("valid", null)]
    [InlineData("valid", "short")]
    public async Task AMalformedHandoffNeverReachesTheStoreAsync(string? code, string? verifier)
    {
        var handoffs = new Handoffs(new HandoffOutcome.Rejected());
        var result = await new RedeemRegistrationHandoffHandler(handoffs, new Hasher(), new RegistrationFakes.Clock())
            .HandleAsync(new RedeemRegistrationHandoffCommand(code == "valid" ? ExternalSignInRules.GenerateSecret()
                : code, verifier), CancellationToken.None);

        Assert.IsType<RedeemRegistrationHandoffResult.Invalid>(result);
        Assert.Empty(handoffs.Attempts);
    }
}
