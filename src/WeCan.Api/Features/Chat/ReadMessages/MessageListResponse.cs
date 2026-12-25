using WeCan.Application.Features.Chat.Conversations;

namespace WeCan.Api.Features.Chat.ReadMessages;

/// <summary>A part of a chat.</summary>
/// <param name="Items">The messages in the order they were written, whichever way the app reads.</param>
/// <param name="HasMore">Whether more follow in the direction asked for.</param>
public sealed record MessageListResponse(IReadOnlyList<MessageResponse> Items, bool HasMore)
{
    /// <summary>Maps the application's part to the contract.</summary>
    internal static MessageListResponse From(MessagePage page) =>
        new([.. page.Messages.Select(MessageResponse.From)], page.HasMore);
}
