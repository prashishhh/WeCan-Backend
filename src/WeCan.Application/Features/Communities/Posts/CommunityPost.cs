using WeCan.Application.Features.Profiles.GroupPeople;
using WeCan.Domain.Features.Communities;

namespace WeCan.Application.Features.Communities.Posts;

/// <summary>A post as one viewer reads it.</summary>
/// <param name="Id">The post.</param>
/// <param name="CommunityId">Its community.</param>
/// <param name="Author">Who wrote it, or null when it was deleted.</param>
/// <param name="Text">What it says, or null when it was deleted.</param>
/// <param name="WrittenAt">When it was written, in UTC.</param>
/// <param name="Replies">How many replies the viewer can read.</param>
/// <param name="MayDelete">Whether the viewer may delete it.</param>
/// <param name="AuthorRole">The role the author has now, or null when it was deleted or they are no member any more.</param>
public sealed record CommunityPost(Guid Id, Guid CommunityId, GroupPerson? Author, string? Text,
    DateTimeOffset WrittenAt, int Replies, bool MayDelete, CommunityRole? AuthorRole)
{
    /// <summary>The stable code of the author's role, or null.</summary>
    public string? AuthorRoleCode => AuthorRole is { } role ? CommunityCodes.Code(role) : null;
}

/// <summary>A reply to a post as one viewer reads it.</summary>
/// <param name="Id">The reply.</param>
/// <param name="Author">Who wrote it, or null when it was deleted.</param>
/// <param name="Text">What it says, or null when it was deleted.</param>
/// <param name="WrittenAt">When it was written, in UTC.</param>
/// <param name="MayDelete">Whether the viewer may delete it.</param>
/// <param name="AuthorRole">The role the author has now, or null when it was deleted or they are no member any more.</param>
public sealed record CommunityReply(Guid Id, GroupPerson? Author, string? Text, DateTimeOffset WrittenAt,
    bool MayDelete, CommunityRole? AuthorRole)
{
    /// <summary>The stable code of the author's role, or null.</summary>
    public string? AuthorRoleCode => AuthorRole is { } role ? CommunityCodes.Code(role) : null;
}
