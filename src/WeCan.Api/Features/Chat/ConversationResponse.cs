using WeCan.Api.Features.Media;
using WeCan.Application.Features.Chat.Conversations;

namespace WeCan.Api.Features.Chat;

/// <summary>A chat as the caller sees it.</summary>
/// <param name="ConversationId">Its identifier.</param>
/// <param name="Kind">private, or activity for the group chat of an activity.</param>
/// <param name="Person">The other person of a private chat, or null when their account was deleted.</param>
/// <param name="Activity">The activity of a group chat, or null for a private one.</param>
/// <param name="MetThrough">Every way the two met, the first one first: connection, now_invitation or application. Empty for an activity.</param>
/// <param name="LastMessage">The newest message, or null while nobody wrote.</param>
/// <param name="UnreadCount">How many messages the caller has not read, without deleted ones.</param>
/// <param name="CanSend">Whether it accepts new messages now. The reason why not is not given.</param>
/// <param name="ClosesAt">When it stops accepting messages, in UTC, or null when no end is set.</param>
/// <param name="LastActivityAt">When it was opened or last written to, in UTC.</param>
/// <param name="Muted">Whether the caller turned off the phone alerts of this chat. Nobody else is told.</param>
public sealed record ConversationResponse(Guid ConversationId, string Kind, ConversationPersonResponse? Person,
    ConversationActivityResponse? Activity, IReadOnlyList<string> MetThrough, MessageResponse? LastMessage, long UnreadCount, bool CanSend,
    DateTimeOffset? ClosesAt, DateTimeOffset LastActivityAt, bool Muted)
{
    /// <summary>Maps the application's chat to the contract.</summary>
    internal static ConversationResponse From(Conversation chat) => new(chat.Id, chat.KindCode,
        chat.Person is { } person
            ? new ConversationPersonResponse(person.UserId, person.DisplayName, person.Username,
                person.Photo is { } photo ? PhotoLinksResponse.From(photo) : null)
            : null,
        chat.Activity is { } activity ? new ConversationActivityResponse(activity.ActivityId, activity.Title) : null,
        chat.MetThrough, chat.LastMessage is { } message ? MessageResponse.From(message) : null, chat.UnreadCount,
        chat.CanSend, chat.ClosesAt, chat.LastActivityAt, chat.IsMuted);
}

/// <summary>The other person in a chat.</summary>
/// <param name="UserId">Their user identifier.</param>
/// <param name="DisplayName">Their display name.</param>
/// <param name="Username">Their username.</param>
/// <param name="Photo">Where to open their main photo, or null while canSend is false or they have none.</param>
public sealed record ConversationPersonResponse(Guid UserId, string DisplayName, string Username,
    PhotoLinksResponse? Photo);

/// <summary>The activity of a group chat.</summary>
/// <param name="ActivityId">Its identifier, or null when it does not exist any more.</param>
/// <param name="Title">Its title, or null in the same case.</param>
public sealed record ConversationActivityResponse(Guid? ActivityId, string? Title);
