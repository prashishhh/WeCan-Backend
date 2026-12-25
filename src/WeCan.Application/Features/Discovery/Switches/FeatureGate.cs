using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Discovery.Switches;

/// <summary>The first question of every operation of a feature: who is asking, and is the feature open?</summary>
public sealed class FeatureGate(ICurrentCaller caller, IFeatureSwitches switches)
{
    /// <summary>Lets a WeCan account in while the feature is switched on.</summary>
    /// <param name="feature">The feature of the operation.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    public async Task<Entry> EnterAsync(DiscoveryFeature feature, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new Entry(Guid.Empty, new Refusal.Forbidden());
        }

        return (await switches.OnAsync(cancellationToken)).Contains(feature)
            ? new Entry(account.UserId, null)
            : new Entry(Guid.Empty, new Refusal.NotFound());
    }

    /// <summary>The answer of the gate.</summary>
    /// <param name="UserId">The caller, when they may go on.</param>
    /// <param name="Refusal">Why not, or null when they may.</param>
    public sealed record Entry(Guid UserId, Refusal? Refusal);
}
