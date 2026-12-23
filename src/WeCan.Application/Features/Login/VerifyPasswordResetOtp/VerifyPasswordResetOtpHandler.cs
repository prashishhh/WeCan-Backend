using WeCan.Application.Features.Registration;
using WeCan.Domain.Features.Login;
using WeCan.Domain.Features.Registration;

namespace WeCan.Application.Features.Login.VerifyPasswordResetOtp;

/// <summary>
/// Checks a password reset code and, when it is right, issues a single-use reset token that works for ten minutes.
/// </summary>
/// <remarks>
/// Each code allows five wrong guesses, and the API limits attempts per network on top. An unknown reset request, an
/// ended one and a wrong code give the same answer.
/// </remarks>
public sealed class VerifyPasswordResetOtpHandler(
    IPasswordResetVerifications verifications,
    IVerificationHasher hasher,
    TimeProvider clock)
{
    /// <summary>Runs the operation.</summary>
    public async Task<VerifyPasswordResetOtpResult> HandleAsync(VerifyPasswordResetOtpCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        cancellationToken.ThrowIfCancellationRequested();
        if (command.ResetId == Guid.Empty || !OneTimeCode.IsWellFormed(command.Otp))
        {
            return new VerifyPasswordResetOtpResult.Invalid();
        }

        var now = clock.GetUtcNow();
        var token = PasswordResetRules.GenerateToken();
        var expiresAt = now + PasswordResetRules.TokenLifetime;
        var verified = await verifications.VerifyAsync(new ResetCodeAttempt(command.ResetId,
            hasher.CodeVerifier(command.ResetId, command.Otp!), Guid.NewGuid(), hasher.PasswordResetTokenVerifier(token),
            now, expiresAt), cancellationToken);
        return verified
            ? new VerifyPasswordResetOtpResult.Verified(token, expiresAt)
            : new VerifyPasswordResetOtpResult.InvalidOrExpiredCode();
    }
}
