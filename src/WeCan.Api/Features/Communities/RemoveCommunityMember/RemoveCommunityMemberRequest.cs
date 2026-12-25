using System.Text.Json.Serialization;

namespace WeCan.Api.Features.Communities.RemoveCommunityMember;

/// <summary>How a person is taken out.</summary>
/// <param name="Ban">Whether they may not ask to come back. An invitation lifts a ban.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RemoveCommunityMemberRequest([property: JsonRequired] bool Ban);
