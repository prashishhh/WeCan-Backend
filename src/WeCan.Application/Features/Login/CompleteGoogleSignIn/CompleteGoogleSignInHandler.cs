using WeCan.Application.Features.Login.ExternalSignIn;
using WeCan.Domain.Features.Login;

namespace WeCan.Application.Features.Login.CompleteGoogleSignIn;

/// <summary>
/// Accepts Google's answer at the sign-in callback and stores it as a single-use ticket for the authorization request
/// that started the sign-in.
/// </summary>
public sealed class CompleteGoogleSignInHandler(ExternalTicketIssuer issuer)
{
    /// <summary>Runs the operation.</summary>
    public Task<ProviderAnswerResult> HandleAsync(ProviderAnswer command, CancellationToken cancellationToken) =>
        issuer.IssueAsync(ExternalProvider.Google, command, cancellationToken);
}
