using WeCan.Application.Features.Media.Storage;
using WeCan.Application.Features.Profiles.ChoiceLists;
using WeCan.Application.Features.Profiles.GroupPeople;
using WeCan.Application.Outcomes;
using WeCan.Application.Paging;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Discovery.OwnItems;

/// <summary>
/// What a person takes part in, for one type. The feature that owns the type implements it, so My Discovery never reads
/// another feature's tables and always follows that feature's own access rules.
/// </summary>
public interface IOwnItems
{
    /// <summary>The type this list holds.</summary>
    OwnItemType Type { get; }

    /// <summary>One page of the person's own items that they may still see.</summary>
    /// <param name="userId">Whose items they are.</param>
    /// <param name="past">Whether to list what is over, instead of what is still going on.</param>
    /// <param name="needsAnswer">Whether to list only invitations to the person, and what others wait at.</param>
    /// <param name="page">Which part of the list.</param>
    /// <param name="now">The current time, which decides what is over.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    Task<Outcome<Page<OwnItem>>> ListAsync(Guid userId, bool past, bool needsAnswer, PageRequest page,
        DateTimeOffset now, CancellationToken cancellationToken);
}

/// <summary>Something a person takes part in.</summary>
/// <param name="Id">Its identifier. For an application it is that of the application.</param>
/// <param name="Title">Its title or name.</param>
/// <param name="Area">The city or municipality, or null when it has none.</param>
/// <param name="StartsAt">When it starts, or null when it has no start.</param>
/// <param name="EndsAt">When it ends or closes by itself, or null.</param>
/// <param name="TimeZone">The time zone to show both in, or null without a start.</param>
/// <param name="Status">The code of where it stands.</param>
/// <param name="Mine">The code of the person's part in it.</param>
/// <param name="Waiting">How many people wait for the person's answer, or null when nobody asks them.</param>
/// <param name="OpportunityId">
/// The listing of an application, while the person can open it. Null otherwise, and for any other type.
/// </param>
/// <param name="OrderedAt">The moment that gives it its place in the list.</param>
public sealed record OwnItem(Guid Id, string Title, AreaChoice? Area, DateTimeOffset? StartsAt, DateTimeOffset? EndsAt,
    string? TimeZone, string Status, string Mine, int? Waiting, Guid? OpportunityId, DateTimeOffset OrderedAt)
{
    /// <summary>Who hosts an activity, as its card names them. Null for any other type.</summary>
    public GroupPerson? Host { get; init; }

    /// <summary>Who organizes an event, as its card names them. Null for any other type.</summary>
    public GroupPerson? Organizer { get; init; }

    /// <summary>Where to open the approved cover of an event or community. Null without one, and for any other type.</summary>
    public PhotoLinks? Cover { get; init; }

    /// <summary>How many seats of an activity or event are taken, as its card counts them. Null for any other type.</summary>
    public int? Going { get; init; }

    /// <summary>How many seats an activity or event has. Null for any other type.</summary>
    public int? Capacity { get; init; }

    /// <summary>
    /// The group chat of an activity, for its host and members once it is published, or the private chat that an accepted
    /// application opened. Null otherwise.
    /// </summary>
    public Guid? ConversationId { get; init; }

    /// <summary>How many members a community has, as its card counts them. Null for any other type.</summary>
    public int? Members { get; init; }

    /// <summary>
    /// How many posts of others in a community the person has not seen, at most 100. Null while they are no member, and
    /// for any other type.
    /// </summary>
    public int? NewPosts { get; init; }

    /// <summary>
    /// Whose listing an application was sent to. Null after a block, once their account closed, and for any other type.
    /// </summary>
    public GroupPerson? Publisher { get; init; }

    /// <summary>What kind of opportunity it is. Null for any other type.</summary>
    public Choice? Category { get; init; }
}
