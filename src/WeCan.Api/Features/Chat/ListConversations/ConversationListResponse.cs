using WeCan.Application.Features.Chat.Conversations;
using WeCan.Application.Paging;

namespace WeCan.Api.Features.Chat.ListConversations;

/// <summary>One page of the caller's chats.</summary>
/// <param name="Items">The last active first.</param>
/// <param name="NextCursor">Sent back as <c>cursor</c> for the next page, or null when nothing follows.</param>
public sealed record ConversationListResponse(IReadOnlyList<ConversationResponse> Items, string? NextCursor)
{
    /// <summary>Maps the application's page to the contract.</summary>
    internal static ConversationListResponse From(Page<Conversation> page) =>
        new([.. page.Items.Select(ConversationResponse.From)], page.Next?.Encode());
}
