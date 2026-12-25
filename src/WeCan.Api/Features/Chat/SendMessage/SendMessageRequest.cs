using System.Text.Json.Serialization;

namespace WeCan.Api.Features.Chat.SendMessage;

/// <summary>A message to send. The sender is always the caller's own account.</summary>
/// <param name="ClientMessageId">A random UUID the app creates once per message and repeats on every attempt.</param>
/// <param name="Text">What was written, up to 2,000 characters.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SendMessageRequest(
    [property: JsonRequired] Guid ClientMessageId,
    [property: JsonRequired] string Text);
