using WeCan.Application.Features.Chat.Conversations;

namespace WeCan.Api.Features.Chat;

/// <summary>One message.</summary>
/// <param name="MessageId">Its identifier, which a report names.</param>
/// <param name="Sequence">Its place in the chat, starting at 1 and without gaps.</param>
/// <param name="SenderId">Who wrote it, or null when that account was deleted.</param>
/// <param name="SenderName">Their display name as it is now, or null in the same case.</param>
/// <param name="Text">What was written, or null when it is gone: the sender deleted it, staff removed it, or the sender's account was deleted.</param>
/// <param name="SentAt">When the server stored it, in UTC.</param>
/// <param name="Deleted">Whether the sender deleted it. It keeps its place, its sender and its time.</param>
public sealed record MessageResponse(Guid MessageId, long Sequence, Guid? SenderId, string? SenderName,
    string? Text, DateTimeOffset SentAt, bool Deleted)
{
    /// <summary>Maps the application's message to the contract.</summary>
    internal static MessageResponse From(Message message) =>
        new(message.Id, message.Sequence, message.SenderId, message.SenderName, message.Text, message.SentAt,
            message.IsDeleted);
}
