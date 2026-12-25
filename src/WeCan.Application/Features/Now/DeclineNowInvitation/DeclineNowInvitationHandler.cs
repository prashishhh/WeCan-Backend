using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Now.Invitations;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Now.DeclineNowInvitation;

/// <summary>Declines an invitation to the caller's session. The sender is not told.</summary>
public sealed class DeclineNowInvitationHandler(ICurrentCaller caller, IFeatureSwitches switches,
    INowInvitations invitations, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="invitationId">The invitation.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<DeclineNowInvitationResult> HandleAsync(Guid invitationId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new DeclineNowInvitationResult.Forbidden();
        }

        if (!(await switches.OnAsync(cancellationToken)).Contains(DiscoveryFeature.Now))
        {
            return new DeclineNowInvitationResult.NotFound();
        }

        return await invitations.AnswerAsync(account.UserId, invitationId, InvitationAction.Decline, clock.GetUtcNow(),
            cancellationToken) switch
        {
            { Outcome: InvitationClosing.Done } => new DeclineNowInvitationResult.Declined(),
            { Outcome: InvitationClosing.Closed } => new DeclineNowInvitationResult.Closed(),
            { Outcome: InvitationClosing.SessionEnded } => new DeclineNowInvitationResult.SessionEnded(),
            { Outcome: InvitationClosing.NotFound } => new DeclineNowInvitationResult.NotFound(),
            { Outcome: InvitationClosing.NotEligible } => new DeclineNowInvitationResult.NotEligible(),
            _ => throw new InvalidOperationException("Unexpected invitation outcome.")
        };
    }
}
