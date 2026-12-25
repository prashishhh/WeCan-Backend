using System.Text.Json.Serialization;

namespace WeCan.Api.Features.Communities.CreateCommunityPost;

/// <summary>A new post.</summary>
/// <param name="ClientPostId">A random UUID created once per post, the same for every attempt to send it.</param>
/// <param name="Text">Up to 2,000 characters.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CreateCommunityPostRequest([property: JsonRequired] Guid ClientPostId,
    [property: JsonRequired] string Text);
