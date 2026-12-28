using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Now.Invitations;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Now.CancelNowInvitation;

/// <summary>Takes back an invitation the caller sent, also after it was accepted (decision C51).</summary>
public sealed class CancelNowInvitationHandler(ICurrentCaller caller, IFeatureSwitches switches,
    INowInvitations invitations, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="invitationId">The invitation.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<CancelNowInvitationResult> HandleAsync(Guid invitationId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new CancelNowInvitationResult.Forbidden();
        }

        if (!(await switches.OnAsync(cancellationToken)).Contains(DiscoveryFeature.Now))
        {
            return new CancelNowInvitationResult.NotFound();
        }

        return await invitations.AnswerAsync(account.UserId, invitationId, InvitationAction.Cancel, clock.GetUtcNow(),
            cancellationToken) switch
        {
            { Outcome: InvitationClosing.Done } => new CancelNowInvitationResult.Cancelled(),
            { Outcome: InvitationClosing.Closed } => new CancelNowInvitationResult.Closed(),
            { Outcome: InvitationClosing.SessionEnded } => new CancelNowInvitationResult.SessionEnded(),
            { Outcome: InvitationClosing.NotFound } => new CancelNowInvitationResult.NotFound(),
            { Outcome: InvitationClosing.NotEligible } => new CancelNowInvitationResult.NotEligible(),
            _ => throw new InvalidOperationException("Unexpected invitation outcome.")
        };
    }
}
