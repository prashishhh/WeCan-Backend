using WeCan.Application.Features.Registration;
using WeCan.Application.Features.Registration.Delivery;
using WeCan.Application.Features.Registration.StartRegistration;
using WeCan.Domain.Features.Registration;
using Xunit;
using Hasher = WeCan.Application.Tests.RegistrationFakes.Hasher;
using Sender = WeCan.Application.Tests.RegistrationFakes.Sender;

namespace WeCan.Application.Tests;

public sealed class StartRegistrationHandlerTests
{
    private static readonly DateTimeOffset Now = RegistrationFakes.Now;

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

    private static StartRegistrationHandler Handler(Drafts drafts, Sender sender,
        RegistrationFakes.Idempotency? idempotency = null, RegistrationFakes.PhoneSender? phone = null,
        bool whatsApp = true)
    {
        var clock = new RegistrationFakes.Clock();
        var hasher = new Hasher();
        return new(drafts, hasher, RegistrationFakes.Delivery(sender, phone, whatsApp),
            new IdempotentSends(idempotency ?? new RegistrationFakes.Idempotency(), hasher, clock), clock);
    }

    [Fact]
    public async Task StoresVerifiersThenSendsCodeAsync()
    {
        using var source = new CancellationTokenSource();
        var drafts = new Drafts();
        var sender = new Sender();
        var result = await Handler(drafts, sender).HandleAsync(
            new StartRegistrationCommand("email", " Person@Example.com", null), source.Token);

        var accepted = Assert.IsType<SendCodeResult.Accepted>(result);
        var draft = Assert.Single(drafts.Created);
        var (email, code) = Assert.Single(sender.Sent);
        Assert.Equal(draft.RegistrationId, accepted.RegistrationId);
        Assert.NotEqual(draft.RegistrationId, draft.ChallengeId);
        Assert.Equal("P***@example.com", accepted.MaskedDestination);
        Assert.Equal(DeliveryChannel.Email, accepted.Channel);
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
        Assert.IsType<SendCodeResult.Invalid>(result);
        Assert.Empty(drafts.Created);
        Assert.Empty(sender.Sent);
    }

    [Fact]
    public async Task PhoneStoresTheE164NumberThenSendsOverWhatsAppAsync()
    {
        var drafts = new Drafts();
        var sender = new Sender();
        var phone = new RegistrationFakes.PhoneSender();
        var result = await Handler(drafts, sender, phone: phone).HandleAsync(
            new StartRegistrationCommand("phone", null, "+977 984-123-4567"), CancellationToken.None);

        var accepted = Assert.IsType<SendCodeResult.Accepted>(result);
        var draft = Assert.Single(drafts.Created);
        var (number, code) = Assert.Single(phone.Sent);
        Assert.Empty(sender.Sent);
        Assert.Equal(DeliveryChannel.WhatsApp, accepted.Channel);
        Assert.Equal("+977 ******67", accepted.MaskedDestination);
        Assert.Equal(RegistrationMethod.Phone, draft.Method);
        Assert.Equal("+9779841234567", draft.Destination);
        Assert.Equal("+9779841234567", number);
        Assert.Equal(new Hasher().DestinationKey("+9779841234567"), draft.DestinationKey);
        Assert.Equal(new Hasher().CodeVerifier(draft.ChallengeId, code), draft.CodeVerifier);
    }

    [Fact]
    public async Task PhoneWithoutWhatsAppIsUnavailableAfterCountingTheSendAsync()
    {
        var drafts = new Drafts();
        var phone = new RegistrationFakes.PhoneSender();
        var result = await Handler(drafts, new Sender(), phone: phone, whatsApp: false).HandleAsync(
            new StartRegistrationCommand("phone", null, "+9779841234567"), CancellationToken.None);
        Assert.IsType<SendCodeResult.DeliveryUnavailable>(result);
        Assert.Single(drafts.Created);
        Assert.Empty(phone.Sent);
    }

    [Theory]
    [InlineData("9841234567")]
    [InlineData("+1 201 555 0123")]
    [InlineData("person@example.com")]
    public async Task UnusablePhoneNumberWritesNothingAsync(string input)
    {
        var drafts = new Drafts();
        var phone = new RegistrationFakes.PhoneSender();
        var result = await Handler(drafts, new Sender(), phone: phone).HandleAsync(
            new StartRegistrationCommand("phone", null, input), CancellationToken.None);
        Assert.IsType<SendCodeResult.Invalid>(result);
        Assert.Empty(drafts.Created);
        Assert.Empty(phone.Sent);
    }

    [Fact]
    public async Task EverySpellingOfANumberIsTheSameIdempotentRequestAsync()
    {
        var phone = new RegistrationFakes.PhoneSender();
        var handler = Handler(new Drafts(), new Sender(), phone: phone);
        var first = await handler.HandleAsync(new StartRegistrationCommand("phone", null, "+9779841234567", "tap-1"),
            CancellationToken.None);
        var retry = await handler.HandleAsync(new StartRegistrationCommand("phone", null, "+977 984 123 4567",
            "tap-1"), CancellationToken.None);
        Assert.Equal(first, retry);
        Assert.Equal(DeliveryChannel.WhatsApp, Assert.IsType<SendCodeResult.Accepted>(retry).Channel);
        Assert.Single(phone.Sent);
    }

    [Fact]
    public async Task QuotaStopsSendingAsync()
    {
        var sender = new Sender();
        var result = await Handler(new Drafts(TimeSpan.FromSeconds(42)), sender).HandleAsync(
            new StartRegistrationCommand("email", "person@example.com", null), CancellationToken.None);
        Assert.Equal(new SendCodeResult.RateLimited(TimeSpan.FromSeconds(42)), result);
        Assert.Empty(sender.Sent);
    }

    [Fact]
    public async Task RejectedDeliveryIsUnavailableAsync()
    {
        var drafts = new Drafts();
        var result = await Handler(drafts, new Sender(available: false)).HandleAsync(
            new StartRegistrationCommand("email", "person@example.com", null), CancellationToken.None);
        Assert.IsType<SendCodeResult.DeliveryUnavailable>(result);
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

    [Fact]
    public async Task SameKeyReplaysWithoutSendingAgainAsync()
    {
        var drafts = new Drafts();
        var sender = new Sender();
        var handler = Handler(drafts, sender);
        var first = await handler.HandleAsync(
            new StartRegistrationCommand("email", "person@example.com", null, "tap-1"), CancellationToken.None);
        var retry = await handler.HandleAsync(
            new StartRegistrationCommand("email", " PERSON@example.com", null, "tap-1"), CancellationToken.None);

        Assert.Equal(first, retry);
        Assert.Single(drafts.Created);
        Assert.Single(sender.Sent);
    }

    [Fact]
    public async Task SameKeyForAnotherAddressIsRefusedAsync()
    {
        var sender = new Sender();
        var handler = Handler(new Drafts(), sender);
        await handler.HandleAsync(
            new StartRegistrationCommand("email", "person@example.com", null, "tap-1"), CancellationToken.None);
        var reused = await handler.HandleAsync(
            new StartRegistrationCommand("email", "other@example.com", null, "tap-1"), CancellationToken.None);

        Assert.IsType<SendCodeResult.KeyReused>(reused);
        Assert.Single(sender.Sent);
    }

    [Fact]
    public async Task FailedSendReleasesTheKeyAsync()
    {
        var idempotency = new RegistrationFakes.Idempotency();
        var result = await Handler(new Drafts(TimeSpan.FromSeconds(42)), new Sender(), idempotency).HandleAsync(
            new StartRegistrationCommand("email", "person@example.com", null, "tap-1"), CancellationToken.None);

        Assert.IsType<SendCodeResult.RateLimited>(result);
        Assert.Empty(idempotency.Records);
        Assert.Equal(1, idempotency.Releases);
    }

    [Theory]
    [InlineData("")]
    [InlineData("has space")]
    [InlineData("ключ")]
    public async Task MalformedKeyWritesNothingAsync(string key)
    {
        var drafts = new Drafts();
        var sender = new Sender();
        var result = await Handler(drafts, sender).HandleAsync(
            new StartRegistrationCommand("email", "person@example.com", null, key), CancellationToken.None);

        Assert.IsType<SendCodeResult.Invalid>(result);
        Assert.Empty(drafts.Created);
        Assert.Empty(sender.Sent);
    }
}
