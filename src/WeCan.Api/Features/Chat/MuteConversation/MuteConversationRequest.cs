using System.Text.Json.Serialization;

namespace WeCan.Api.Features.Chat.MuteConversation;

/// <summary>Whether the caller's phones stay silent about a chat.</summary>
/// <param name="Muted">True turns the phone alerts off, false turns them on again.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MuteConversationRequest([property: JsonRequired] bool Muted);
