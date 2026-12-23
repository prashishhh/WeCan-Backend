using WeCan.Application.Features.Registration.VerifyRegistrationOtp;
using Xunit;
using Hasher = WeCan.Application.Tests.RegistrationFakes.Hasher;

namespace WeCan.Application.Tests;

public sealed class VerifyRegistrationOtpHandlerTests
{
    private static readonly Guid Draft = Guid.Parse("4b0e7a62-6c1f-4f0e-9d55-2f7c2b8a1e01");
    private static readonly DateTimeOffset TokenExpires = RegistrationFakes.Now.AddMinutes(30);
    private static readonly DateTimeOffset DraftExpires = RegistrationFakes.Now.AddHours(20);

    private sealed class Verifications(VerificationOutcome outcome) : IRegistrationVerifications
    {
        public List<OtpAttempt> Attempts { get; } = [];

        public Task<VerificationOutcome> VerifyAsync(OtpAttempt attempt, CancellationToken cancellationToken)
        {
            Attempts.Add(attempt);
            return Task.FromResult(outcome);
        }
    }

    private static VerifyRegistrationOtpHandler Handler(Verifications verifications) =>
        new(verifications, new Hasher(), new RegistrationFakes.Clock());

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task IssuesATokenAndStoresOnlyItsVerifierAsync(bool resumed)
    {
        var verifications = new Verifications(new VerificationOutcome.Verified(resumed, TokenExpires, DraftExpires));
        var result = await Handler(verifications).HandleAsync(new VerifyRegistrationOtpCommand(Draft, "012345"),
            CancellationToken.None);

        var verified = Assert.IsType<VerifyRegistrationOtpResult.Verified>(result);
        var attempt = Assert.Single(verifications.Attempts);
        Assert.Equal(resumed, verified.Resumed);
        Assert.Equal(TokenExpires, verified.TokenExpiresAt);
        Assert.Equal(DraftExpires, verified.DraftExpiresAt);
        Assert.Matches("^[A-Za-z0-9_-]{43}$", verified.RegistrationToken);
        Assert.Equal(new Hasher().TokenVerifier(verified.RegistrationToken), attempt.TokenVerifier);
        Assert.Equal(Draft, attempt.RegistrationId);
        Assert.Equal("012345", attempt.Code);
        Assert.Equal(RegistrationFakes.Now, attempt.AttemptedAt);
        Assert.NotEqual(Guid.Empty, attempt.TokenId);
    }

    [Fact]
    public async Task EachAttemptGetsAFreshTokenAsync()
    {
        var verifications = new Verifications(new VerificationOutcome.Verified(false, TokenExpires, DraftExpires));
        var handler = Handler(verifications);
        var first = await handler.HandleAsync(new VerifyRegistrationOtpCommand(Draft, "111111"), CancellationToken.None);
        var second = await handler.HandleAsync(new VerifyRegistrationOtpCommand(Draft, "111111"), CancellationToken.None);
        Assert.NotEqual(((VerifyRegistrationOtpResult.Verified)first).RegistrationToken,
            ((VerifyRegistrationOtpResult.Verified)second).RegistrationToken);
    }

    [Fact]
    public async Task ExistingAccountGetsNoTokenAsync()
    {
        var result = await Handler(new Verifications(new VerificationOutcome.AccountExists())).HandleAsync(
            new VerifyRegistrationOtpCommand(Draft, "123456"), CancellationToken.None);
        Assert.IsType<VerifyRegistrationOtpResult.AccountExists>(result);
    }

    [Fact]
    public async Task RejectedCodeIsInvalidOrExpiredAsync()
    {
        var result = await Handler(new Verifications(new VerificationOutcome.Rejected())).HandleAsync(
            new VerifyRegistrationOtpCommand(Draft, "123456"), CancellationToken.None);
        Assert.IsType<VerifyRegistrationOtpResult.InvalidOrExpiredCode>(result);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("12345")]
    [InlineData("1234567")]
    [InlineData("12345a")]
    [InlineData(" 12345")]
    [InlineData("١٢٣٤٥٦")]
    public async Task MalformedCodeIsNotCountedAsync(string? otp)
    {
        var verifications = new Verifications(new VerificationOutcome.Rejected());
        var result = await Handler(verifications).HandleAsync(new VerifyRegistrationOtpCommand(Draft, otp),
            CancellationToken.None);
        Assert.IsType<VerifyRegistrationOtpResult.Invalid>(result);
        Assert.Empty(verifications.Attempts);
    }

    [Fact]
    public async Task EmptyRegistrationIdIsInvalidAsync()
    {
        var verifications = new Verifications(new VerificationOutcome.Rejected());
        var result = await Handler(verifications).HandleAsync(new VerifyRegistrationOtpCommand(Guid.Empty, "123456"),
            CancellationToken.None);
        Assert.IsType<VerifyRegistrationOtpResult.Invalid>(result);
        Assert.Empty(verifications.Attempts);
    }
}
