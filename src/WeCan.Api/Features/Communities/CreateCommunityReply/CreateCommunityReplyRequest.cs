using System.Text.Json.Serialization;

namespace WeCan.Api.Features.Communities.CreateCommunityReply;

/// <summary>A new reply.</summary>
/// <param name="ClientReplyId">A random UUID created once per reply, the same for every attempt to send it.</param>
/// <param name="Text">Up to 1,000 characters.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CreateCommunityReplyRequest([property: JsonRequired] Guid ClientReplyId,
    [property: JsonRequired] string Text);
