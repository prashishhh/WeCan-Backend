using WeCan.Application.Features.Login.ExternalSignIn;
using WeCan.Domain.Features.Login;

namespace WeCan.Application.Features.Login.CompleteAppleSignIn;

/// <summary>
/// Accepts Apple's answer at the sign-in callback and stores it as a single-use ticket for the authorization request
/// that started the sign-in.
/// </summary>
/// <remarks>
/// <para>
/// Apple may share a private relay address instead of the person's own, or no address at all; a relay address is
/// kept like any verified address, because mail sent to it reaches the person. The name Apple sends on the first
/// sign-in is not used: the person types it in the app's personal details step.
/// </para>
/// <para>
/// Apple's refresh token, when its token response has one, is kept encrypted for the Apple ID, so that WeCan's access
/// can be revoked through Apple when the account is deleted, as Apple asks (TN3194).
/// </para>
/// </remarks>
public sealed class CompleteAppleSignInHandler(ExternalTicketIssuer issuer, IAppleRefreshTokens refreshTokens,
    TimeProvider clock)
{
    /// <summary>Runs the operation.</summary>
    public async Task<ProviderAnswerResult> HandleAsync(ProviderAnswer command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var result = await issuer.IssueAsync(ExternalProvider.Apple, command, cancellationToken);
        if (result is ProviderAnswerResult.Accepted && command.RefreshToken is { Length: > 0 and <= 2048 } token)
        {
            await refreshTokens.StoreAsync(command.Subject!, token, clock.GetUtcNow(), cancellationToken);
        }

        return result;
    }
}
