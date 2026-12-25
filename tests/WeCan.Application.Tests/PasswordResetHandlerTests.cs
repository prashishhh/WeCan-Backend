using WeCan.Application.Features.Login.CompletePasswordReset;
using WeCan.Application.Features.Login.PasswordReset;
using WeCan.Application.Features.Login.SignIn;
using WeCan.Application.Features.Login.StartPasswordReset;
using WeCan.Application.Features.Login.VerifyPasswordResetOtp;
using WeCan.Application.Features.Registration;
using WeCan.Application.Features.Registration.CompleteRegistration;
using WeCan.Application.Features.Registration.Delivery;
using WeCan.Domain.Features.Login;
using WeCan.Domain.Features.Registration;
using Xunit;
using Hasher = WeCan.Application.Tests.RegistrationFakes.Hasher;

namespace WeCan.Application.Tests;

public sealed class PasswordResetHandlerTests
{
    private const string Phone = "+9779841234567";
    private static readonly Guid UserId = Guid.Parse("5c3b2a10-7d4e-4f8a-9b1c-2d3e4f5a6b7c");

    private sealed class Requests(ResetRequestOutcome outcome) : IPasswordResetRequests
    {
        public List<NewPasswordReset> Created { get; } = [];

        public Task<ResetRequestOutcome> CreateAsync(NewPasswordReset reset, CancellationToken cancellationToken)
        {
            Created.Add(reset);
            return Task.FromResult(outcome);
        }
    }

    private sealed class Verifications(bool verified) : IPasswordResetVerifications
    {
        public List<ResetCodeAttempt> Attempts { get; } = [];

        public Task<bool> VerifyAsync(ResetCodeAttempt attempt, CancellationToken cancellationToken)
        {
            Attempts.Add(attempt);
            return Task.FromResult(verified);
        }

        public Task<Guid?> UseTokenAsync(byte[] tokenVerifier, DateTimeOffset now,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException("A password reset completes with its password.");
    }

    private sealed class Completions(ResetCompletionOutcome outcome) : IPasswordResetCompletions
    {
        public List<(byte[] Verifier, string Password, DateTimeOffset Now)> Calls { get; } = [];

        public Task<ResetCompletionOutcome> CompleteAsync(byte[] tokenVerifier, string password, DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            Calls.Add((tokenVerifier, password, now));
            return Task.FromResult(outcome);
        }
    }

    private sealed class Emails(bool accepts = true) : IPasswordResetEmailSender
    {
        public List<(string Email, string Code, TimeSpan ExpiresIn)> Codes { get; } = [];

        public List<(string Email, DateTimeOffset ChangedAt)> Changed { get; } = [];

        public Task<bool> SendPasswordResetCodeAsync(string email, string code, TimeSpan expiresIn,
            CancellationToken cancellationToken)
        {
            Codes.Add((email, code, expiresIn));
            return Task.FromResult(accepts);
        }

        public Task<bool> SendPasswordChangedAsync(string email, DateTimeOffset changedAt,
            CancellationToken cancellationToken)
        {
            Changed.Add((email, changedAt));
            return Task.FromResult(accepts);
        }

        public List<(string Email, DateTimeOffset AddedAt)> Added { get; } = [];

        public Task<bool> SendPasswordAddedAsync(string email, DateTimeOffset addedAt,
            CancellationToken cancellationToken)
        {
            Added.Add((email, addedAt));
            return Task.FromResult(accepts);
        }
    }

    private sealed class Events : ILoginEvents
    {
        public List<(string Type, Guid? UserId)> Recorded { get; } = [];

        public Task RecordAsync(string eventType, Guid? userId, DateTimeOffset occurredAt,
            CancellationToken cancellationToken)
        {
            Recorded.Add((eventType, userId));
            return Task.CompletedTask;
        }
    }

    private static StartPasswordResetHandler Start(Requests requests, PasswordResetOutbox outbox,
        bool whatsApp = true) =>
        new(requests, new Hasher(), new RegistrationFakes.PhoneNumbers(),
            whatsApp ? new PhoneDeliverySettings(true, 1_000) : PhoneDeliverySettings.Disabled, outbox,
            new RegistrationFakes.Clock());

    // Reads what the outbox holds now, stopping once it has been empty for a moment.
    private static async Task<List<PasswordResetCode>> DrainAsync(PasswordResetOutbox outbox)
    {
        using var stop = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
        var codes = new List<PasswordResetCode>();
        try
        {
            await foreach (var code in outbox.ReadAllAsync(stop.Token))
            {
                codes.Add(code);
            }
        }
        catch (OperationCanceledException)
        {
        }

        return codes;
    }

    [Fact]
    public async Task StartQueuesTheCodeForTheStoredAddressAndStoresOnlyItsVerifierAsync()
    {
        var requests = new Requests(new ResetRequestOutcome.ForAccount("Person@Example.com"));
        var outbox = new PasswordResetOutbox();

        var result = await Start(requests, outbox).HandleAsync(new StartPasswordResetCommand(" person@example.com "),
            CancellationToken.None);

        var accepted = Assert.IsType<StartPasswordResetResult.Accepted>(result);
        var stored = Assert.Single(requests.Created);
        var queued = Assert.Single(await DrainAsync(outbox));
        Assert.Equal(stored.ResetId, accepted.ResetId);
        Assert.Equal(DeliveryChannel.Email, accepted.Channel);
        Assert.Equal(PasswordResetRules.CodeLifetime, accepted.CodeExpiresIn);
        Assert.Equal(SendQuota.Cooldown, accepted.ResendAvailableIn);
        Assert.Equal("PERSON@EXAMPLE.COM", stored.LookupKey);
        Assert.Equal(new Hasher().DestinationKey("PERSON@EXAMPLE.COM"), stored.DestinationKey);
        Assert.Equal(new Hasher().CodeVerifier(stored.ResetId, queued.Code), stored.CodeVerifier);
        Assert.Equal(RegistrationFakes.Now, stored.RequestedAt);
        Assert.Equal("Person@Example.com", queued.Address);
        Assert.True(OneTimeCode.IsWellFormed(queued.Code));
        Assert.DoesNotContain(queued.Code, queued.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task StartWithoutAnAccountAnswersTheSameAndQueuesNothingAsync()
    {
        var known = await Start(new Requests(new ResetRequestOutcome.ForAccount("a@example.com")),
            new PasswordResetOutbox()).HandleAsync(new StartPasswordResetCommand("a@example.com"),
            CancellationToken.None);
        var outbox = new PasswordResetOutbox();
        var unknown = await Start(new Requests(new ResetRequestOutcome.NoAccount()), outbox)
            .HandleAsync(new StartPasswordResetCommand("a@example.com"), CancellationToken.None);

        Assert.Empty(await DrainAsync(outbox));
        Assert.Equal(((StartPasswordResetResult.Accepted)known) with { ResetId = Guid.Empty },
            ((StartPasswordResetResult.Accepted)unknown) with { ResetId = Guid.Empty });
    }

    [Fact]
    public async Task StartReportsTheSendLimitAsync()
    {
        var outbox = new PasswordResetOutbox();
        var result = await Start(new Requests(new ResetRequestOutcome.RateLimited(TimeSpan.FromSeconds(42))), outbox)
            .HandleAsync(new StartPasswordResetCommand("a@example.com"), CancellationToken.None);

        Assert.Equal(TimeSpan.FromSeconds(42), Assert.IsType<StartPasswordResetResult.RateLimited>(result).RetryAfter);
        Assert.Empty(await DrainAsync(outbox));
    }

    [Fact]
    public async Task StartSendsPhoneAccountsTheirCodeOverWhatsAppAsync()
    {
        var requests = new Requests(new ResetRequestOutcome.ForAccount(Phone));
        var outbox = new PasswordResetOutbox();

        var result = await Start(requests, outbox).HandleAsync(new StartPasswordResetCommand("+977 984 1234567"),
            CancellationToken.None);

        Assert.Equal(DeliveryChannel.WhatsApp, Assert.IsType<StartPasswordResetResult.Accepted>(result).Channel);
        Assert.Equal(Phone, Assert.Single(requests.Created).LookupKey);
        Assert.Equal(DeliveryChannel.WhatsApp, Assert.Single(await DrainAsync(outbox)).Channel);
    }

    [Fact]
    public async Task StartRefusesPhonesWithoutWhatsAppBeforeStoringAnythingAsync()
    {
        var requests = new Requests(new ResetRequestOutcome.ForAccount(Phone));
        var result = await Start(requests, new PasswordResetOutbox(), whatsApp: false)
            .HandleAsync(new StartPasswordResetCommand(Phone), CancellationToken.None);

        Assert.IsType<StartPasswordResetResult.DeliveryUnavailable>(result);
        Assert.Empty(requests.Created);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-an-address")]
    [InlineData("@")]
    [InlineData("9841234567")]
    public async Task StartRefusesMalformedLoginsAsync(string? login)
    {
        var requests = new Requests(new ResetRequestOutcome.NoAccount());
        var result = await Start(requests, new PasswordResetOutbox())
            .HandleAsync(new StartPasswordResetCommand(login), CancellationToken.None);

        Assert.IsType<StartPasswordResetResult.Invalid>(result);
        Assert.Empty(requests.Created);
    }

    [Fact]
    public async Task VerifyIssuesATokenAndStoresOnlyItsVerifierAsync()
    {
        var verifications = new Verifications(true);
        var resetId = Guid.NewGuid();

        var result = await new VerifyPasswordResetOtpHandler(verifications, new Hasher(), new RegistrationFakes.Clock())
            .HandleAsync(new VerifyPasswordResetOtpCommand(resetId, "012345"), CancellationToken.None);

        var verified = Assert.IsType<VerifyPasswordResetOtpResult.Verified>(result);
        var attempt = Assert.Single(verifications.Attempts);
        Assert.True(PasswordResetRules.IsWellFormedToken(verified.ResetToken));
        Assert.Equal(RegistrationFakes.Now + PasswordResetRules.TokenLifetime, verified.ExpiresAt);
        Assert.Equal(verified.ExpiresAt, attempt.TokenExpiresAt);
        Assert.Equal(new Hasher().PasswordResetTokenVerifier(verified.ResetToken), attempt.TokenVerifier);
        Assert.Equal(new Hasher().CodeVerifier(resetId, "012345"), attempt.CodeVerifier);
        Assert.Equal(resetId, attempt.ResetId);
        Assert.NotEqual(Guid.Empty, attempt.TokenId);
    }

    [Fact]
    public async Task VerifyRejectsAWrongCodeAsync()
    {
        var result = await new VerifyPasswordResetOtpHandler(new Verifications(false), new Hasher(),
            new RegistrationFakes.Clock()).HandleAsync(new VerifyPasswordResetOtpCommand(Guid.NewGuid(), "123456"),
            CancellationToken.None);

        Assert.IsType<VerifyPasswordResetOtpResult.InvalidOrExpiredCode>(result);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("12345")]
    [InlineData("1234567")]
    [InlineData("12345a")]
    [InlineData("١٢٣٤٥٦")]
    public async Task VerifyRefusesMalformedCodesWithoutALookupAsync(string? otp)
    {
        var verifications = new Verifications(true);
        var result = await new VerifyPasswordResetOtpHandler(verifications, new Hasher(), new RegistrationFakes.Clock())
            .HandleAsync(new VerifyPasswordResetOtpCommand(Guid.NewGuid(), otp), CancellationToken.None);

        Assert.IsType<VerifyPasswordResetOtpResult.Invalid>(result);
        Assert.Empty(verifications.Attempts);
    }

    private static CompletePasswordResetHandler Complete(Completions completions, RegistrationFakes.Budget limits,
        Emails emails, Events events) =>
        new(completions, new Hasher(), limits, emails, events, new RegistrationFakes.Clock());

    [Fact]
    public async Task CompleteClearsSignInLimitsAndTellsTheAccountHolderAsync()
    {
        var completions = new Completions(new ResetCompletionOutcome.Completed(UserId, "Person@Example.com",
            "PERSON@EXAMPLE.COM", Phone));
        var limits = new RegistrationFakes.Budget();
        var emails = new Emails();
        var events = new Events();
        var token = PasswordResetRules.GenerateToken();

        var result = await Complete(completions, limits, emails, events).HandleAsync(
            new CompletePasswordResetCommand(token, "a long enough new password"), CancellationToken.None);

        Assert.IsType<CompletePasswordResetResult.Completed>(result);
        var call = Assert.Single(completions.Calls);
        Assert.Equal(new Hasher().PasswordResetTokenVerifier(token), call.Verifier);
        Assert.Equal("a long enough new password", call.Password);
        Assert.Equal(
            [(SignInHandler.PerEmail.Name, "PERSON@EXAMPLE.COM"), (SignInHandler.PerPhone.Name, Phone)],
            limits.Reset);
        Assert.Equal(("Person@Example.com", RegistrationFakes.Now), Assert.Single(emails.Changed));
        Assert.Equal((LoginEvents.PasswordChangedNotified, (Guid?)UserId), Assert.Single(events.Recorded));
    }

    [Fact]
    public async Task CompleteRecordsNoNoticeThatWasNotSentAsync()
    {
        var events = new Events();
        await Complete(new Completions(new ResetCompletionOutcome.Completed(UserId, "a@example.com",
                "A@EXAMPLE.COM", null)), new RegistrationFakes.Budget(), new Emails(accepts: false), events)
            .HandleAsync(new CompletePasswordResetCommand(PasswordResetRules.GenerateToken(), "a long new password"),
                CancellationToken.None);

        Assert.Empty(events.Recorded);
    }

    [Fact]
    public async Task CompleteForAPhoneAccountSendsNoEmailAsync()
    {
        var limits = new RegistrationFakes.Budget();
        var emails = new Emails();
        await Complete(new Completions(new ResetCompletionOutcome.Completed(UserId, null, null, Phone)), limits,
                emails, new Events())
            .HandleAsync(new CompletePasswordResetCommand(PasswordResetRules.GenerateToken(), "a long new password"),
                CancellationToken.None);

        Assert.Equal([(SignInHandler.PerPhone.Name, Phone)], limits.Reset);
        Assert.Empty(emails.Changed);
    }

    [Fact]
    public async Task CompleteDoesNoFollowUpWhenNothingChangedAsync()
    {
        foreach (var (outcome, expected) in new (ResetCompletionOutcome, Type)[]
                 {
                     (new ResetCompletionOutcome.InvalidToken(), typeof(CompletePasswordResetResult.InvalidOrExpiredToken)),
                     (new ResetCompletionOutcome.PasswordRejected(PasswordProblem.Blocked),
                         typeof(CompletePasswordResetResult.PasswordRejected))
                 })
        {
            var limits = new RegistrationFakes.Budget();
            var emails = new Emails();
            var result = await Complete(new Completions(outcome), limits, emails, new Events()).HandleAsync(
                new CompletePasswordResetCommand(PasswordResetRules.GenerateToken(), "a long new password"),
                CancellationToken.None);

            Assert.IsType(expected, result);
            Assert.Empty(limits.Reset);
            Assert.Empty(emails.Changed);
        }
    }

    [Theory]
    [InlineData(null, "a long new password", typeof(CompletePasswordResetResult.InvalidOrExpiredToken))]
    [InlineData("short", "a long new password", typeof(CompletePasswordResetResult.InvalidOrExpiredToken))]
    [InlineData("VALID", null, typeof(CompletePasswordResetResult.Invalid))]
    [InlineData("VALID", "", typeof(CompletePasswordResetResult.Invalid))]
    public async Task CompleteRefusesMalformedInputWithoutALookupAsync(string? token, string? password, Type expected)
    {
        var completions = new Completions(new ResetCompletionOutcome.InvalidToken());
        var result = await Complete(completions, new RegistrationFakes.Budget(), new Emails(), new Events())
            .HandleAsync(new CompletePasswordResetCommand(token == "VALID" ? PasswordResetRules.GenerateToken() : token,
                password), CancellationToken.None);

        Assert.IsType(expected, result);
        Assert.Empty(completions.Calls);
    }

    [Fact]
    public async Task CompleteRefusesAnOverlongPasswordWithoutALookupAsync()
    {
        var completions = new Completions(new ResetCompletionOutcome.InvalidToken());
        var result = await Complete(completions, new RegistrationFakes.Budget(), new Emails(), new Events())
            .HandleAsync(new CompletePasswordResetCommand(PasswordResetRules.GenerateToken(),
                new string('a', LoginLimits.MaxPasswordLength + 1)), CancellationToken.None);

        Assert.Equal(PasswordProblem.TooLong, Assert.IsType<CompletePasswordResetResult.PasswordRejected>(result).Problem);
        Assert.Empty(completions.Calls);
    }

    [Fact]
    public async Task SendDeliversByTheCodesChannelAsync()
    {
        var emails = new Emails();
        var phones = new RegistrationFakes.PhoneSender();
        var budget = new RegistrationFakes.Budget();
        var handler = new SendPasswordResetCodeHandler(emails,
            new PhoneCodeDelivery(phones, budget, budget, new PhoneDeliverySettings(true, 1_000)),
            new RegistrationFakes.PhoneNumbers());

        Assert.True(await handler.HandleAsync(new PasswordResetCode(DeliveryChannel.Email, "a@example.com", "123456"),
            CancellationToken.None));
        Assert.True(await handler.HandleAsync(new PasswordResetCode(DeliveryChannel.WhatsApp, Phone, "654321"),
            CancellationToken.None));

        Assert.Equal(("a@example.com", "123456", PasswordResetRules.CodeLifetime), Assert.Single(emails.Codes));
        Assert.Equal((Phone, "654321"), Assert.Single(phones.Sent));
    }

    [Fact]
    public void AFullOutboxDropsTheCodeInsteadOfWaiting()
    {
        var outbox = new PasswordResetOutbox();
        for (var queued = 0; queued < PasswordResetOutbox.Capacity; queued++)
        {
            Assert.True(outbox.TryEnqueue(new PasswordResetCode(DeliveryChannel.Email, "a@example.com", "123456")));
        }

        Assert.False(outbox.TryEnqueue(new PasswordResetCode(DeliveryChannel.Email, "a@example.com", "123456")));
    }
}
