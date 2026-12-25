using System.Text.Json.Serialization;

namespace WeCan.Api.Features.Chat.MarkConversationRead;

/// <summary>How far the caller has read.</summary>
/// <param name="Sequence">The place of the last message the person has seen.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MarkConversationReadRequest([property: JsonRequired] long Sequence);
