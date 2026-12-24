using WeCan.Application.Features.Profiles.DiscoveryProfiles;
using WeCan.Application.Features.Users.GetCurrentUser;

namespace WeCan.Application.Features.Profiles.GetDiscoveryProfile;

/// <summary>
/// Reads the caller's own Discovery profile, what it still needs before others can see it, and the document to accept
/// before appearing. A person without a profile gets an empty one, so the app can start or resume the setup.
/// </summary>
public sealed class GetDiscoveryProfileHandler(ICurrentCaller caller, IDiscoveryProfiles profiles,
    IApprovedPhotos photos)
{
    /// <summary>Runs the operation for the current caller.</summary>
    public async Task<GetDiscoveryProfileResult> HandleAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new GetDiscoveryProfileResult.Forbidden();
        }

        return await profiles.ReadAsync(account.UserId, cancellationToken) is { } state
            ? new GetDiscoveryProfileResult.Found(DiscoveryProfileView.From(state,
                await photos.AnyAsync(account.UserId, cancellationToken)))
            : new GetDiscoveryProfileResult.NotEligible();
    }
}
