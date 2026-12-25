using WeCan.Application.Features.Login.VerifyPasswordResetOtp;
using WeCan.Application.Features.Registration;
using WeCan.Application.Features.Users.AccountPage;

namespace WeCan.Application.Features.Users.VerifyAccountCode;

/// <summary>
/// Opens the account page after a code from the account's own email address or phone, for people who forgot the password.
/// </summary>
/// <remarks>
/// The code is the one of a password reset, with the same limits and answers. The pass that a right code gives is used up
/// here, so it cannot set a password afterwards.
/// </remarks>
public sealed class VerifyAccountCodeHandler(VerifyPasswordResetOtpHandler codes,
    IPasswordResetVerifications verifications, IVerificationHasher hasher, AccountPageOpening page, TimeProvider clock)
{
    /// <summary>Runs the operation.</summary>
    /// <param name="codeId">The request the code belongs to.</param>
    /// <param name="code">The six digits.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    public async Task<AccountPageResult> HandleAsync(Guid codeId, string? code, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return await codes.HandleAsync(new VerifyPasswordResetOtpCommand(codeId, code?.Trim()), cancellationToken)
                is VerifyPasswordResetOtpResult.Verified verified
            && await verifications.UseTokenAsync(hasher.PasswordResetTokenVerifier(verified.ResetToken),
                clock.GetUtcNow(), cancellationToken) is { } userId
            ? await page.ShowAsync(new ProvenAccount(userId, CredentialStamp: null), cancellationToken)
            : new AccountPageResult.CodeRejected();
    }
}
