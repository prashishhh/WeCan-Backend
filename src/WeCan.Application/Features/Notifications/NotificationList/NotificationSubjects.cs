using WeCan.Application.Features.Communities.Posts;
using WeCan.Application.Features.Discovery.SavedItems;
using WeCan.Application.Features.Discovery.Switches;
using WeCan.Domain.Features.Discovery;
using WeCan.Domain.Features.Notifications;

namespace WeCan.Application.Features.Notifications.NotificationList;

/// <summary>Names the plan, community or listing a notification is about.</summary>
/// <remarks>
/// The notification holds only an identifier. The feature that owns the record names it at each read, by the rules of
/// its own page, so a title never outlives the right to see it.
/// </remarks>
public sealed class NotificationSubjects(IFeatureSwitches switches, IEnumerable<ISavableItems> sources,
    ICommunityPosts posts)
{
    /// <summary>
    /// The subjects by notification. One is left out when it is about something else, its feature is switched off, or
    /// the viewer may not see it now. The reason is never given.
    /// </summary>
    public async Task<IReadOnlyDictionary<Guid, NotificationSubject>> FindAsync(Guid viewerId,
        IReadOnlyCollection<Notification> notifications, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notifications);
        var subjects = new Dictionary<Guid, NotificationSubject>();
        var on = await switches.OnAsync(cancellationToken);
        foreach (var source in sources.Where(source => on.Contains(SavedItemRules.Feature(source.Type))))
        {
            var items = await ItemsAsync(viewerId,
                [.. notifications.Where(item => NotificationRules.SubjectType(item.Kind) == source.Type)],
                cancellationToken);
            if (items.Count == 0)
            {
                continue;
            }

            var cards = await source.FindAsync(viewerId, [.. items.Values.Distinct()], cancellationToken);
            foreach (var (notificationId, itemId) in items)
            {
                if (cards.TryGetValue(itemId, out var card))
                {
                    subjects[notificationId] =
                        new NotificationSubject(SavedItemRules.Code(source.Type), itemId, card.Title);
                }
            }
        }

        return subjects;
    }

    // The item of each notification. A reply names its post, so the community of the post stands for it.
    private async Task<Dictionary<Guid, Guid>> ItemsAsync(Guid viewerId, List<Notification> notifications,
        CancellationToken cancellationToken)
    {
        var replies = notifications.Where(item => item.Kind == NotificationKind.CommunityReplied).ToList();
        var items = notifications.Except(replies).ToDictionary(item => item.Id, item => item.SubjectId);
        if (replies.Count > 0)
        {
            var communities = await posts.FindCommunitiesAsync(viewerId,
                [.. replies.Select(item => item.SubjectId).Distinct()], cancellationToken);
            foreach (var reply in replies.Where(item => communities.ContainsKey(item.SubjectId)))
            {
                items[reply.Id] = communities[reply.SubjectId];
            }
        }

        return items;
    }
}

/// <summary>What a notification is about, as the viewer may see it now.</summary>
/// <param name="Type">activity, community, event or opportunity.</param>
/// <param name="Id">Its identifier.</param>
/// <param name="Title">Its title or name.</param>
public sealed record NotificationSubject(string Type, Guid Id, string Title);
