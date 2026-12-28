using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Now.Invitations;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Now.GetNowInvitation;

/// <summary>Opens one invitation that the caller received or sent, as after a notification.</summary>
public sealed class GetNowInvitationHandler(ICurrentCaller caller, IFeatureSwitches switches, INowInvitations invitations,
    TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="invitationId">The invitation.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    public async Task<GetNowInvitationResult> HandleAsync(Guid invitationId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new GetNowInvitationResult.Forbidden();
        }

        if (!(await switches.OnAsync(cancellationToken)).Contains(DiscoveryFeature.Now))
        {
            return new GetNowInvitationResult.NotFound();
        }

        return await invitations.OpenAsync(account.UserId, invitationId, clock.GetUtcNow(), cancellationToken) switch
        {
            InvitationOpening.Found found => new GetNowInvitationResult.Found(found.Invitation),
            InvitationOpening.NotFound => new GetNowInvitationResult.NotFound(),
            InvitationOpening.NotEligible => new GetNowInvitationResult.NotEligible(),
            _ => throw new InvalidOperationException("Unexpected invitation outcome.")
        };
    }
}
