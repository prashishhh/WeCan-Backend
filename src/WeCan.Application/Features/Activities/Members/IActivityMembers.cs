using WeCan.Application.Features.Activities.Activities;
using WeCan.Application.Features.Profiles.GroupPeople;
using WeCan.Application.Outcomes;
using WeCan.Application.Paging;
using WeCan.Domain.Features.Activities;

namespace WeCan.Application.Features.Activities.Members;

/// <summary>Who takes part in an activity, asked to, or is invited.</summary>
/// <remarks>
/// A seat is taken under the lock of the activity, so two people never get the last one. Joining and leaving the group
/// chat, and every notification, are saved in the same transaction.
/// </remarks>
public interface IActivityMembers
{
    /// <summary>
    /// Takes a seat, or asks for one when the host approves. An invited person takes the seat at once. Returns whether
    /// the caller now takes part or waits.
    /// </summary>
    Task<Outcome<ActivityMemberState>> JoinAsync(Guid userId, Guid activityId, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>Gives back a seat, takes back a request or refuses an invitation. Repeating it changes nothing.</summary>
    Task<Refusal?> LeaveAsync(Guid userId, Guid activityId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Invites a connection of the host.</summary>
    Task<Refusal?> InviteAsync(Guid userId, Guid activityId, Guid otherId, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>Accepts or declines a request, or removes a person. Repeating it changes nothing.</summary>
    Task<Refusal?> DecideAsync(Guid userId, Guid activityId, Guid otherId, HostDecision decision, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>
    /// The people in one state, the newest first. Members see who takes part, and only the host who waits or is invited.
    /// </summary>
    Task<Outcome<Page<ActivityMember>>> ListAsync(Guid userId, Guid activityId, ActivityMemberState state,
        PageRequest page, CancellationToken cancellationToken);
}

/// <summary>What a host does with a person.</summary>
public enum HostDecision
{
    /// <summary>Give them a seat.</summary>
    Accept,

    /// <summary>Refuse their request.</summary>
    Decline,

    /// <summary>Take back their seat or invitation.</summary>
    Remove
}

/// <summary>One person of an activity.</summary>
/// <param name="Person">Who it is.</param>
/// <param name="State">How they stand to it.</param>
/// <param name="Since">When they joined, asked or were invited.</param>
public sealed record ActivityMember(GroupPerson Person, ActivityMemberState State, DateTimeOffset Since)
{
    /// <summary>The stable code of the state.</summary>
    public string StateCode => ActivityCodes.Code(State);
}
