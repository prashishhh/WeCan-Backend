namespace WeCan.Domain.Features.Chat;

/// <summary>Limits of chats.</summary>
public static class ChatRules
{
    /// <summary>The most messages one person sends within <see cref="Window"/>, in all chats together.</summary>
    public const int PerWindow = 60;

    /// <summary>The time a message counts towards the limit.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    /// <summary>The stable code of the reason two people may write to each other.</summary>
    public static string Code(ChatLinkKind kind) => kind switch
    {
        ChatLinkKind.Connection => "connection",
        ChatLinkKind.NowInvitation => "now_invitation",
        ChatLinkKind.Application => "application",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown chat link kind.")
    };
}
