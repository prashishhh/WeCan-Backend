using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Now.Invitations;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Now.AcceptNowInvitation;

/// <summary>Accepts an invitation to the caller's session, which hides the session and opens a chat. The sender is told.</summary>
public sealed class AcceptNowInvitationHandler(ICurrentCaller caller, IFeatureSwitches switches,
    INowInvitations invitations, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="invitationId">The invitation.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<AcceptNowInvitationResult> HandleAsync(Guid invitationId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new AcceptNowInvitationResult.Forbidden();
        }

        if (!(await switches.OnAsync(cancellationToken)).Contains(DiscoveryFeature.Now))
        {
            return new AcceptNowInvitationResult.NotFound();
        }

        return await invitations.AnswerAsync(account.UserId, invitationId, InvitationAction.Accept, clock.GetUtcNow(),
            cancellationToken) switch
        {
            { Outcome: InvitationClosing.Done, ConversationId: { } chat } =>
                new AcceptNowInvitationResult.Accepted(chat),
            { Outcome: InvitationClosing.Closed } => new AcceptNowInvitationResult.Closed(),
            { Outcome: InvitationClosing.SessionEnded } => new AcceptNowInvitationResult.SessionEnded(),
            { Outcome: InvitationClosing.SessionPaused } => new AcceptNowInvitationResult.SessionPaused(),
            { Outcome: InvitationClosing.SessionMatched } => new AcceptNowInvitationResult.SessionMatched(),
            { Outcome: InvitationClosing.NotFound } => new AcceptNowInvitationResult.NotFound(),
            { Outcome: InvitationClosing.NotEligible } => new AcceptNowInvitationResult.NotEligible(),
            _ => throw new InvalidOperationException("Unexpected invitation outcome.")
        };
    }
}
