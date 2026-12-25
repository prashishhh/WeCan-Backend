using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Now.Invitations;
using WeCan.Application.Features.Profiles.DiscoveryProfiles;
using WeCan.Application.Features.Safety.PublicText;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Domain.Features.Discovery;
using WeCan.Domain.Features.Now;

namespace WeCan.Application.Features.Now.SendNowInvitation;

/// <summary>Asks the publisher of a session to meet. No chat opens until they accept.</summary>
public sealed class SendNowInvitationHandler(ICurrentCaller caller, IFeatureSwitches switches, IPublicTextFilter filter,
    INowInvitations invitations, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="note">Optional words for the publisher.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<SendNowInvitationResult> HandleAsync(Guid sessionId, string? note,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new SendNowInvitationResult.Forbidden();
        }

        if (!(await switches.OnAsync(cancellationToken)).Contains(DiscoveryFeature.Now))
        {
            return new SendNowInvitationResult.NotFound();
        }

        // An empty note is none, not a wrong one.
        var words = string.IsNullOrWhiteSpace(note) ? null : NowNote.TryCreate(note);
        if (words is null && !string.IsNullOrWhiteSpace(note))
        {
            return new SendNowInvitationResult.InvalidNote();
        }

        if (words is not null && !await filter.AllowsAsync(words.Value, cancellationToken))
        {
            return new SendNowInvitationResult.TextNotAllowed();
        }

        return await invitations.SendAsync(account.UserId, sessionId, words, clock.GetUtcNow(),
            cancellationToken) switch
        {
            InvitationSending.Sent sent => new SendNowInvitationResult.Sent(sent.InvitationId),
            InvitationSending.AlreadyInvited => new SendNowInvitationResult.AlreadyInvited(),
            InvitationSending.SessionEnded => new SendNowInvitationResult.SessionEnded(),
            InvitationSending.SessionHidden => new SendNowInvitationResult.SessionHidden(),
            InvitationSending.Incomplete incomplete =>
                new SendNowInvitationResult.Incomplete(ProfileFieldCodes.Codes(incomplete.Missing)),
            InvitationSending.CallerHidden => new SendNowInvitationResult.CallerHidden(),
            InvitationSending.NotFound => new SendNowInvitationResult.NotFound(),
            InvitationSending.LimitReached limit => new SendNowInvitationResult.LimitReached(limit.RetryAfter),
            InvitationSending.NotEligible => new SendNowInvitationResult.NotEligible(),
            _ => throw new InvalidOperationException("Unexpected invitation outcome.")
        };
    }
}
