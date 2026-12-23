using WeCan.Application.Features.Login.ExternalSignIn;
using WeCan.Domain.Features.Login;

namespace WeCan.Application.Features.Login.CompleteAppleSignIn;

/// <summary>
/// Accepts Apple's answer at the sign-in callback and stores it as a single-use ticket for the authorization request
/// that started the sign-in.
/// </summary>
/// <remarks>
/// Apple may share a private relay address instead of the person's own, or no address at all; a relay address is
/// kept like any verified address, because mail sent to it reaches the person. The name Apple sends on the first
/// sign-in is not used: the person types it in the app's personal details step.
/// </remarks>
public sealed class CompleteAppleSignInHandler(ExternalTicketIssuer issuer)
{
    /// <summary>Runs the operation.</summary>
    public Task<ProviderAnswerResult> HandleAsync(ProviderAnswer command, CancellationToken cancellationToken) =>
        issuer.IssueAsync(ExternalProvider.Apple, command, cancellationToken);
}
