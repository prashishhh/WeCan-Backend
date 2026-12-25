using System.Text.Json.Serialization;

namespace WeCan.Api.Features.Communities;

/// <summary>The person an action is about.</summary>
/// <param name="UserId">One of the caller's connections to invite, or a member who becomes the owner.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CommunityPersonRequest([property: JsonRequired] Guid UserId);
