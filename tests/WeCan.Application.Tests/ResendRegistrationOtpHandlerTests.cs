using WeCan.Application.Features.Registration;
using WeCan.Application.Features.Registration.Delivery;
using WeCan.Application.Features.Registration.ResendRegistrationOtp;
using WeCan.Domain.Features.Registration;
using Xunit;
using Hasher = WeCan.Application.Tests.RegistrationFakes.Hasher;
using Sender = WeCan.Application.Tests.RegistrationFakes.Sender;

namespace WeCan.Application.Tests;

public sealed class ResendRegistrationOtpHandlerTests
{
    private static readonly Guid Draft = Guid.Parse("4b0e7a62-6c1f-4f0e-9d55-2f7c2b8a1e01");

    private sealed class Resends(ResendOutcome outcome) : IRegistrationResends
    {
        public List<ReplacementChallenge> Replaced { get; } = [];

        public Task<ResendOutcome> TryReplaceChallengeAsync(ReplacementChallenge challenge,
            CancellationToken cancellationToken)
        {
            if (outcome is ResendOutcome.Replaced)
            {
                Replaced.Add(challenge);
            }

            return Task.FromResult(outcome);
        }
    }

    private static ResendRegistrationOtpHandler Handler(Resends resends, Sender sender,
        RegistrationFakes.PhoneSender? phone = null)
    {
        var clock = new RegistrationFakes.Clock();
        var hasher = new Hasher();
        return new(resends, hasher, RegistrationFakes.Delivery(sender, phone),
            new IdempotentSends(new RegistrationFakes.Idempotency(), hasher, clock), clock);
    }

    [Fact]
    public async Task SendsANewCodeToTheStoredAddressAsync()
    {
        var resends = new Resends(new ResendOutcome.Replaced(RegistrationMethod.Email, "Person@example.com"));
        var sender = new Sender();
        var result = await Handler(resends, sender).HandleAsync(new ResendRegistrationOtpCommand(Draft),
            CancellationToken.None);

        var accepted = Assert.IsType<SendCodeResult.Accepted>(result);
        var challenge = Assert.Single(resends.Replaced);
        var (email, code) = Assert.Single(sender.Sent);
        Assert.Equal(Draft, accepted.RegistrationId);
        Assert.Equal("P***@example.com", accepted.MaskedDestination);
        Assert.Equal(TimeSpan.FromMinutes(5), accepted.CodeExpiresIn);
        Assert.Equal(TimeSpan.FromSeconds(60), accepted.ResendAvailableIn);
        Assert.Equal("Person@example.com", email);
        Assert.Equal(Draft, challenge.RegistrationId);
        Assert.Equal(new Hasher().CodeVerifier(challenge.ChallengeId, code), challenge.CodeVerifier);
        Assert.Equal(RegistrationFakes.Now, challenge.RequestedAt);
    }

    [Fact]
    public async Task PhoneDraftGetsItsCodeOverWhatsAppAsync()
    {
        var resends = new Resends(new ResendOutcome.Replaced(RegistrationMethod.Phone, "+9779841234567"));
        var sender = new Sender();
        var phone = new RegistrationFakes.PhoneSender();
        var result = await Handler(resends, sender, phone).HandleAsync(new ResendRegistrationOtpCommand(Draft),
            CancellationToken.None);

        var accepted = Assert.IsType<SendCodeResult.Accepted>(result);
        Assert.Equal(DeliveryChannel.WhatsApp, accepted.Channel);
        Assert.Equal("+977 ******67", accepted.MaskedDestination);
        Assert.Equal("+9779841234567", Assert.Single(phone.Sent).Number);
        Assert.Empty(sender.Sent);
    }

    [Fact]
    public async Task UnusableStoredDestinationIsAFaultAsync()
    {
        var resends = new Resends(new ResendOutcome.Replaced(RegistrationMethod.Google, "+9779841234567"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Handler(resends, new Sender())
            .HandleAsync(new ResendRegistrationOtpCommand(Draft), CancellationToken.None));
    }

    [Fact]
    public async Task UnknownDraftSendsNothingAsync()
    {
        var sender = new Sender();
        var result = await Handler(new Resends(new ResendOutcome.NotFound()), sender).HandleAsync(
            new ResendRegistrationOtpCommand(Draft), CancellationToken.None);
        Assert.IsType<SendCodeResult.RegistrationExpired>(result);
        Assert.Empty(sender.Sent);
    }

    [Fact]
    public async Task QuotaStopsSendingAsync()
    {
        var sender = new Sender();
        var result = await Handler(new Resends(new ResendOutcome.RateLimited(TimeSpan.FromSeconds(7))), sender)
            .HandleAsync(new ResendRegistrationOtpCommand(Draft), CancellationToken.None);
        Assert.Equal(new SendCodeResult.RateLimited(TimeSpan.FromSeconds(7)), result);
        Assert.Empty(sender.Sent);
    }

    [Fact]
    public async Task RejectedDeliveryIsUnavailableAsync()
    {
        var resends = new Resends(new ResendOutcome.Replaced(RegistrationMethod.Email, "person@example.com"));
        var result = await Handler(resends, new Sender(available: false)).HandleAsync(
            new ResendRegistrationOtpCommand(Draft), CancellationToken.None);
        Assert.IsType<SendCodeResult.DeliveryUnavailable>(result);
        Assert.Single(resends.Replaced);
    }

    [Fact]
    public async Task InvalidInputWritesNothingAsync()
    {
        var resends = new Resends(new ResendOutcome.Replaced(RegistrationMethod.Email, "person@example.com"));
        var handler = Handler(resends, new Sender());
        Assert.IsType<SendCodeResult.Invalid>(await handler.HandleAsync(
            new ResendRegistrationOtpCommand(Guid.Empty), CancellationToken.None));
        Assert.IsType<SendCodeResult.Invalid>(await handler.HandleAsync(
            new ResendRegistrationOtpCommand(Draft, "bad key"), CancellationToken.None));
        Assert.Empty(resends.Replaced);
    }

    [Fact]
    public async Task SameKeyReplaysWithoutSendingAgainAsync()
    {
        var resends = new Resends(new ResendOutcome.Replaced(RegistrationMethod.Email, "person@example.com"));
        var sender = new Sender();
        var handler = Handler(resends, sender);
        var first = await handler.HandleAsync(new ResendRegistrationOtpCommand(Draft, "tap-2"), CancellationToken.None);
        var retry = await handler.HandleAsync(new ResendRegistrationOtpCommand(Draft, "tap-2"), CancellationToken.None);
        Assert.Equal(first, retry);
        Assert.Single(sender.Sent);
    }
}
