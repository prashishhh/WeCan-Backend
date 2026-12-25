using System.Text.Json.Serialization;

namespace WeCan.Api.Features.Communities.MarkCommunityRead;

/// <summary>Up to where a member has read.</summary>
/// <param name="PostId">The newest post they have seen.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MarkCommunityReadRequest([property: JsonRequired] Guid PostId);
