using System.Text.Json.Serialization;

namespace WeCan.Api.Features.Moderation.NameCommunityOwner;

/// <summary>Who becomes the owner.</summary>
/// <param name="UserId">A member with an active account.</param>
/// <param name="Reason">Why this person, up to 500 characters. Only the team reads it.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record NameCommunityOwnerRequest([property: JsonRequired] Guid UserId,
    [property: JsonRequired] string Reason);
