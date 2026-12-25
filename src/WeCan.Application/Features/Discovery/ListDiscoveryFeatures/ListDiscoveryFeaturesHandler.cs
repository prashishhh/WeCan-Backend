using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Discovery.ListDiscoveryFeatures;

/// <summary>Tells the app which Discovery features are open, so it shows no button that leads nowhere.</summary>
public sealed class ListDiscoveryFeaturesHandler(ICurrentCaller caller, IDiscoveryAccess access,
    IFeatureSwitches switches)
{
    /// <summary>Runs the operation for the current caller.</summary>
    public async Task<ListDiscoveryFeaturesResult> HandleAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new ListDiscoveryFeaturesResult.Forbidden();
        }

        if (!await access.IsAllowedAsync(account.UserId, cancellationToken))
        {
            return new ListDiscoveryFeaturesResult.NotEligible();
        }

        var on = await switches.OnAsync(cancellationToken);
        return new ListDiscoveryFeaturesResult.Found([.. on.Order().Select(DiscoveryFeatureCodes.Code)]);
    }
}
