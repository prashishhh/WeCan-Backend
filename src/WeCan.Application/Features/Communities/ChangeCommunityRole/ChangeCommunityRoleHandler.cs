using WeCan.Application.Features.Communities.Members;
using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Communities;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Communities.ChangeCommunityRole;

/// <summary>Gives a member another role.</summary>
public sealed class ChangeCommunityRoleHandler(FeatureGate gate, ICommunityMembers members, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="communityId">The community.</param>
    /// <param name="userId">The other person.</param>
    /// <param name="role">The code of the new role.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<Refusal?> HandleAsync(Guid communityId, Guid userId, string? role, CancellationToken cancellationToken)
    {
        var entry = await gate.EnterAsync(DiscoveryFeature.Communities, cancellationToken);
        if (entry.Refusal is not null)
        {
            return entry.Refusal;
        }

        return CommunityCodes.ParseGivenRole(role) is { } given
            ? await members.ChangeRoleAsync(entry.UserId, communityId, userId, given, clock.GetUtcNow(),
                cancellationToken)
            : new Refusal.Invalid("role");
    }
}
