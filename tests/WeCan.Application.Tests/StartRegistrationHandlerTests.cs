using WeCan.Application.Features.Registration.StartRegistration;
using WeCan.Domain.Features.Registration;
using Xunit;

namespace WeCan.Application.Tests;

public sealed class StartRegistrationHandlerTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class Hasher : IVerificationHasher
    {
        public byte[] DestinationKey(string lookupKey) => System.Text.Encoding.UTF8.GetBytes("key:" + lookupKey);
        public byte[] CodeVerifier(Guid challengeId, string code) =>
            System.Text.Encoding.UTF8.GetBytes($"verifier:{challengeId}:{code}");
    }

    private sealed class Drafts(TimeSpan? wait = null) : IRegistrationDrafts
    {
        public List<NewRegistration> Created { get; } = [];
        public CancellationToken Received { get; private set; }

        public Task<TimeSpan?> TryCreateAsync(NewRegistration registration, CancellationToken cancellationToken)
        {
            Received = cancellationToken;
            if (wait is null)
            {
                Created.Add(registration);
            }

            return Task.FromResult(wait);
        }
    }

    private sealed class Sender(bool available = true) : IVerificationCodeSender
    {
        public List<(string Email, string Code)> Sent { get; } = [];

        public Task<bool> SendRegistrationCodeAsync(string email, string code, TimeSpan expiresIn,
            CancellationToken cancellationToken)
        {
            Sent.Add((email, code));
            return Task.FromResult(available);
        }
    }

    private static StartRegistrationHandler Handler(Drafts drafts, Sender sender) =>
        new(drafts, new Hasher(), sender, new Clock());

    [Fact]
    public async Task StoresVerifiersThenSendsCodeAsync()
    {
        using var source = new CancellationTokenSource();
        var drafts = new Drafts();
        var sender = new Sender();
        var result = await Handler(drafts, sender).HandleAsync(
            new StartRegistrationCommand("email", " Person@Example.com", null), source.Token);

        var accepted = Assert.IsType<StartRegistrationResult.Accepted>(result);
        var draft = Assert.Single(drafts.Created);
        var (email, code) = Assert.Single(sender.Sent);
        Assert.Equal(draft.RegistrationId, accepted.RegistrationId);
        Assert.NotEqual(draft.RegistrationId, draft.ChallengeId);
        Assert.Equal("P***@example.com", accepted.MaskedDestination);
        Assert.Equal(TimeSpan.FromMinutes(5), accepted.CodeExpiresIn);
        Assert.Equal(TimeSpan.FromSeconds(60), accepted.ResendAvailableIn);
        Assert.Equal(RegistrationMethod.Email, draft.Method);
        Assert.Equal("Person@example.com", draft.Destination);
        Assert.Equal("Person@example.com", email);
        Assert.Equal(new Hasher().DestinationKey("PERSON@EXAMPLE.COM"), draft.DestinationKey);
        Assert.Equal(new Hasher().CodeVerifier(draft.ChallengeId, code), draft.CodeVerifier);
        Assert.Equal(Now, draft.StartedAt);
        Assert.Equal(source.Token, drafts.Received);
    }

    [Theory]
    [InlineData(null, "person@example.com", null)]
    [InlineData("email", null, null)]
    [InlineData("email", "bad", null)]
    [InlineData("email", "person@example.com", "+9779800000000")]
    [InlineData("Email", "person@example.com", null)]
    [InlineData("google", null, null)]
    [InlineData("phone", "person@example.com", "+9779800000000")]
    [InlineData("phone", null, " ")]
    public async Task InvalidInputWritesNothingAsync(string? method, string? email, string? phone)
    {
        var drafts = new Drafts();
        var sender = new Sender();
        var result = await Handler(drafts, sender).HandleAsync(new StartRegistrationCommand(method, email, phone),
            CancellationToken.None);
        Assert.IsType<StartRegistrationResult.Invalid>(result);
        Assert.Empty(drafts.Created);
        Assert.Empty(sender.Sent);
    }

    [Fact]
    public async Task PhoneIsUnavailableWithoutWritingAsync()
    {
        var drafts = new Drafts();
        var sender = new Sender();
        var result = await Handler(drafts, sender).HandleAsync(
            new StartRegistrationCommand("phone", null, "+9779800000000"), CancellationToken.None);
        Assert.IsType<StartRegistrationResult.DeliveryUnavailable>(result);
        Assert.Empty(drafts.Created);
        Assert.Empty(sender.Sent);
    }

    [Fact]
    public async Task QuotaStopsSendingAsync()
    {
        var sender = new Sender();
        var result = await Handler(new Drafts(TimeSpan.FromSeconds(42)), sender).HandleAsync(
            new StartRegistrationCommand("email", "person@example.com", null), CancellationToken.None);
        Assert.Equal(new StartRegistrationResult.RateLimited(TimeSpan.FromSeconds(42)), result);
        Assert.Empty(sender.Sent);
    }

    [Fact]
    public async Task RejectedDeliveryIsUnavailableAsync()
    {
        var drafts = new Drafts();
        var result = await Handler(drafts, new Sender(available: false)).HandleAsync(
            new StartRegistrationCommand("email", "person@example.com", null), CancellationToken.None);
        Assert.IsType<StartRegistrationResult.DeliveryUnavailable>(result);
        Assert.Single(drafts.Created);
    }

    [Fact]
    public async Task CancellationStopsBeforeWritingAsync()
    {
        var drafts = new Drafts();
        await Assert.ThrowsAsync<OperationCanceledException>(() => Handler(drafts, new Sender()).HandleAsync(
            new StartRegistrationCommand("email", "person@example.com", null), new CancellationToken(true)));
        Assert.Empty(drafts.Created);
    }
}
