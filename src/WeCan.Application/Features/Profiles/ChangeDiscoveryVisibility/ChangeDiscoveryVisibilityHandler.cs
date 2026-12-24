using WeCan.Application.Features.Profiles.DiscoveryProfiles;
using WeCan.Application.Features.Users.GetCurrentUser;

namespace WeCan.Application.Features.Profiles.ChangeDiscoveryVisibility;

/// <summary>Shows the caller's Discovery profile to others, or hides it.</summary>
/// <remarks>
/// Appearing is a choice of its own: the person accepts the current discovery document, and every required field is
/// filled in, a photo approved by staff included. Hiding needs nothing, works at once and withdraws that consent.
/// </remarks>
public sealed class ChangeDiscoveryVisibilityHandler(ICurrentCaller caller, IDiscoveryProfiles profiles,
    IApprovedPhotos photos, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="visible">Whether others may see the profile.</param>
    /// <param name="consentDocumentId">The document the person accepted. Needed only to appear.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<ChangeDiscoveryVisibilityResult> HandleAsync(bool visible, Guid? consentDocumentId,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new ChangeDiscoveryVisibilityResult.Forbidden();
        }

        VisibilityChange change;
        if (!visible)
        {
            change = await profiles.HideAsync(account.UserId, clock.GetUtcNow(), cancellationToken);
        }
        else if (consentDocumentId is { } document)
        {
            var hasPhoto = await photos.AnyAsync(account.UserId, cancellationToken);
            change = await profiles.ShowAsync(account.UserId, document, hasPhoto, clock.GetUtcNow(),
                cancellationToken);
        }
        else
        {
            return new ChangeDiscoveryVisibilityResult.ConsentRequired();
        }

        return change switch
        {
            VisibilityChange.Done => new ChangeDiscoveryVisibilityResult.Changed(visible),
            VisibilityChange.Incomplete incomplete =>
                new ChangeDiscoveryVisibilityResult.Incomplete(ProfileFieldCodes.Codes(incomplete.Missing)),
            VisibilityChange.ConsentOutdated => new ChangeDiscoveryVisibilityResult.ConsentOutdated(),
            VisibilityChange.ConsentUnavailable => new ChangeDiscoveryVisibilityResult.ConsentUnavailable(),
            VisibilityChange.NotEligible => new ChangeDiscoveryVisibilityResult.NotEligible(),
            _ => throw new InvalidOperationException("Unexpected visibility outcome.")
        };
    }
}
