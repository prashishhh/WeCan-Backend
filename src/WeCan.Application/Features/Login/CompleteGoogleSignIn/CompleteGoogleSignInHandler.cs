using WeCan.Application.Features.Login.ExternalSignIn;
using WeCan.Application.Features.Registration;
using WeCan.Domain.Features.Login;
using WeCan.Domain.Features.Registration;

namespace WeCan.Application.Features.Login.CompleteGoogleSignIn;

/// <summary>
/// Accepts Google's answer at the sign-in callback and stores it as a single-use ticket for the authorization request
/// that started the sign-in.
/// </summary>
/// <remarks>
/// The protocol checks are done before this runs. The address is kept only when Google marked it verified and it has
/// a usable form; an unverified address is dropped, so it can neither reach an account nor block a sign-up.
/// </remarks>
public sealed class CompleteGoogleSignInHandler(
    IExternalSignInTickets tickets,
    IVerificationHasher hasher,
    TimeProvider clock)
{
    /// <summary>Runs the operation.</summary>
    public async Task<CompleteGoogleSignInResult> HandleAsync(CompleteGoogleSignInCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(command.RequestBinding);
        cancellationToken.ThrowIfCancellationRequested();
        if (!ExternalSignInRules.IsValidSubject(command.Subject))
        {
            return new CompleteGoogleSignInResult.Invalid();
        }

        var email = command.EmailVerified && EmailDestination.TryCreate(command.Email) is { } verified
            ? verified.Address
            : null;
        var ticket = ExternalSignInRules.GenerateSecret();
        var now = clock.GetUtcNow();
        var expiresAt = now + ExternalSignInRules.TicketLifetime;
        await tickets.CreateAsync(new NewExternalTicket(Guid.NewGuid(), hasher.ExternalTicketVerifier(ticket),
            command.RequestBinding, new ExternalIdentity(ExternalProvider.Google, command.Subject!, email), now,
            expiresAt), cancellationToken);
        return new CompleteGoogleSignInResult.Accepted(ticket, expiresAt);
    }
}
