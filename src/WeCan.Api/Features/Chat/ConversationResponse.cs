using WeCan.Api.Features.Media;
using WeCan.Application.Features.Chat.Conversations;

namespace WeCan.Api.Features.Chat;

/// <summary>A chat as the caller sees it.</summary>
/// <param name="ConversationId">Its identifier.</param>
/// <param name="Person">The other person, or null when their account was deleted.</param>
/// <param name="MetThrough">Every way the two met, the first one first: connection, now_invitation or application.</param>
/// <param name="LastMessage">The newest message, or null while nobody wrote.</param>
/// <param name="UnreadCount">How many messages the caller has not read.</param>
/// <param name="CanSend">Whether it accepts new messages now. The reason why not is not given.</param>
/// <param name="ClosesAt">When it stops accepting messages, in UTC, or null when no end is set.</param>
/// <param name="LastActivityAt">When it was opened or last written to, in UTC.</param>
public sealed record ConversationResponse(Guid ConversationId, ConversationPersonResponse? Person,
    IReadOnlyList<string> MetThrough, MessageResponse? LastMessage, long UnreadCount, bool CanSend,
    DateTimeOffset? ClosesAt, DateTimeOffset LastActivityAt)
{
    /// <summary>Maps the application's chat to the contract.</summary>
    internal static ConversationResponse From(Conversation chat) => new(chat.Id,
        chat.Person is { } person
            ? new ConversationPersonResponse(person.UserId, person.DisplayName, person.Username,
                person.Photo is { } photo ? PhotoLinksResponse.From(photo) : null)
            : null,
        chat.MetThrough, chat.LastMessage is { } message ? MessageResponse.From(message) : null, chat.UnreadCount,
        chat.CanSend, chat.ClosesAt, chat.LastActivityAt);
}

/// <summary>The other person in a chat.</summary>
/// <param name="UserId">Their user identifier.</param>
/// <param name="DisplayName">Their display name.</param>
/// <param name="Username">Their username.</param>
/// <param name="Photo">Where to open their main photo, or null while canSend is false or they have none.</param>
public sealed record ConversationPersonResponse(Guid UserId, string DisplayName, string Username,
    PhotoLinksResponse? Photo);
