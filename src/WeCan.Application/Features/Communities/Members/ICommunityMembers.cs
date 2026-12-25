using WeCan.Application.Features.Profiles.GroupPeople;
using WeCan.Application.Outcomes;
using WeCan.Application.Paging;
using WeCan.Domain.Features.Communities;

namespace WeCan.Application.Features.Communities.Members;

/// <summary>Who belongs to a community, asked to, is invited or was taken out, and with which role.</summary>
/// <remarks>
/// Every change locks the community and is saved with its notifications in one transaction. The role of the caller is read
/// under that lock, so an admin who was removed a moment ago decides nothing more.
/// </remarks>
public interface ICommunityMembers
{
    /// <summary>
    /// Joins, or asks to when an admin approves. An invited person joins at once. Returns whether the caller is a member
    /// now or waits.
    /// </summary>
    Task<Outcome<CommunityMemberState>> JoinAsync(Guid userId, Guid communityId, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>
    /// Leaves, takes back a request or refuses an invitation. An owner who is alone closes the community with it.
    /// Repeating it changes nothing.
    /// </summary>
    Task<Refusal?> LeaveAsync(Guid userId, Guid communityId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Invites a connection of the caller, also one who was banned.</summary>
    Task<Refusal?> InviteAsync(Guid userId, Guid communityId, Guid otherId, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>Accepts or declines a request. Repeating it changes nothing.</summary>
    Task<Refusal?> AnswerAsync(Guid userId, Guid communityId, Guid otherId, bool accept, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>Takes a member out or an invitation back, for good when banned. Repeating it changes nothing.</summary>
    Task<Refusal?> RemoveAsync(Guid userId, Guid communityId, Guid otherId, bool ban, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>Gives a member another role below the owner's. Repeating it changes nothing.</summary>
    Task<Refusal?> ChangeRoleAsync(Guid userId, Guid communityId, Guid otherId, CommunityRole role, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>Makes a member the owner. The old owner stays as an admin.</summary>
    Task<Refusal?> TransferAsync(Guid userId, Guid communityId, Guid otherId, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>
    /// The people in one state, the newest first. Members see each other, and only those who answer requests see who
    /// waits, is invited or banned.
    /// </summary>
    Task<Outcome<Page<CommunityMember>>> ListAsync(Guid userId, Guid communityId, CommunityMemberState state,
        PageRequest page, CancellationToken cancellationToken);
}

/// <summary>One person of a community.</summary>
/// <param name="Person">Who it is.</param>
/// <param name="Role">Their role.</param>
/// <param name="State">How they stand to it.</param>
/// <param name="Since">When they joined, asked, were invited or were banned.</param>
public sealed record CommunityMember(GroupPerson Person, CommunityRole Role, CommunityMemberState State,
    DateTimeOffset Since)
{
    /// <summary>The stable code of the role.</summary>
    public string RoleCode => CommunityCodes.Code(Role);

    /// <summary>The stable code of the state.</summary>
    public string StateCode => CommunityCodes.Code(State);
}
