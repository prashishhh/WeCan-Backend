using WeCan.Domain.Features.Registration;

namespace WeCan.Application.Features.Registration.VerifyRegistrationOtp;

/// <summary>
/// Checks a registration code. On success, decides on the server whether the person continues a new draft, resumes
/// an earlier one, or signs in to an existing account.
/// </summary>
/// <remarks>
/// A code works once. Each wrong guess counts, and the code stops working after five. A token is issued only for a
/// new or resumed draft, never for an existing account.
/// </remarks>
public sealed class VerifyRegistrationOtpHandler(
    IRegistrationVerifications verifications,
    IVerificationHasher hasher,
    TimeProvider clock)
{
    /// <summary>Runs the operation.</summary>
    public async Task<VerifyRegistrationOtpResult> HandleAsync(VerifyRegistrationOtpCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        cancellationToken.ThrowIfCancellationRequested();
        if (command.RegistrationId == Guid.Empty || !OneTimeCode.IsWellFormed(command.Otp))
        {
            return new VerifyRegistrationOtpResult.Invalid();
        }

        var token = RegistrationToken.Generate();
        var outcome = await verifications.VerifyAsync(new OtpAttempt(command.RegistrationId, command.Otp!,
            Guid.NewGuid(), hasher.TokenVerifier(token), clock.GetUtcNow()), cancellationToken);
        return outcome switch
        {
            VerificationOutcome.Verified verified => new VerifyRegistrationOtpResult.Verified(verified.Resumed, token,
                verified.TokenExpiresAt, verified.DraftExpiresAt),
            VerificationOutcome.AccountExists => new VerifyRegistrationOtpResult.AccountExists(),
            VerificationOutcome.Rejected => new VerifyRegistrationOtpResult.InvalidOrExpiredCode(),
            _ => throw new InvalidOperationException("Unexpected verification outcome.")
        };
    }
}
