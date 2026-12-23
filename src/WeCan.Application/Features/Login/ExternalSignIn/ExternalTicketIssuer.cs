using WeCan.Application.Features.Registration;
using WeCan.Domain.Features.Login;
using WeCan.Domain.Features.Registration;

namespace WeCan.Application.Features.Login.ExternalSignIn;

/// <summary>
/// Stores a provider's validated answer as a single-use ticket for the authorization request that started the
/// sign-in. Shared by the callbacks of every provider.
/// </summary>
/// <remarks>
/// The protocol checks are done before this runs. The address is kept only when the provider marked it verified and
/// it has a usable form; an unverified address is dropped, so it can neither reach an account nor block a sign-up.
/// </remarks>
public sealed class ExternalTicketIssuer(IExternalSignInTickets tickets, IVerificationHasher hasher, TimeProvider clock)
{
    /// <summary>Stores the answer and returns the ticket for the browser.</summary>
    /// <param name="provider">The provider whose callback received the answer.</param>
    /// <param name="answer">The validated answer.</param>
    /// <param name="cancellationToken">Cancels the operation before the ticket is stored.</param>
    public async Task<ProviderAnswerResult> IssueAsync(ExternalProvider provider, ProviderAnswer answer,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(answer);
        ArgumentNullException.ThrowIfNull(answer.RequestBinding);
        cancellationToken.ThrowIfCancellationRequested();
        if (!ExternalSignInRules.IsValidSubject(answer.Subject))
        {
            return new ProviderAnswerResult.Invalid();
        }

        var email = answer.EmailVerified && EmailDestination.TryCreate(answer.Email) is { } verified
            ? verified.Address
            : null;
        var ticket = ExternalSignInRules.GenerateSecret();
        var now = clock.GetUtcNow();
        var expiresAt = now + ExternalSignInRules.TicketLifetime;
        await tickets.CreateAsync(new NewExternalTicket(Guid.NewGuid(), hasher.ExternalTicketVerifier(ticket),
            answer.RequestBinding, new ExternalIdentity(provider, answer.Subject!, email), now, expiresAt),
            cancellationToken);
        return new ProviderAnswerResult.Accepted(ticket, expiresAt);
    }
}
