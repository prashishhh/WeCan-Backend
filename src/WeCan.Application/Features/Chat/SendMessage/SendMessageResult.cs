using WeCan.Application.Features.Chat.Conversations;

namespace WeCan.Application.Features.Chat.SendMessage;

/// <summary>The outcome of sending a message. Contains no HTTP types.</summary>
public abstract record SendMessageResult
{
    private SendMessageResult() { }

    /// <summary>The message is stored, now or by an earlier attempt.</summary>
    public sealed record Sent(Message Message) : SendMessageResult;

    /// <summary>The text breaks the rules, or the app gave no identifier. Nothing changed.</summary>
    public sealed record Invalid : SendMessageResult;

    /// <summary>The chat accepts no messages any more. Nothing changed.</summary>
    public sealed record Closed : SendMessageResult;

    /// <summary>The caller sent too many messages. Nothing changed.</summary>
    /// <param name="RetryAfter">How long until another one is accepted.</param>
    public sealed record LimitReached(TimeSpan RetryAfter) : SendMessageResult;

    /// <summary>The caller has no such chat.</summary>
    public sealed record NotFound : SendMessageResult;

    /// <summary>The account is not active, has no birth date or is under 18.</summary>
    public sealed record NotEligible : SendMessageResult;

    /// <summary>The caller is not a WeCan account.</summary>
    public sealed record Forbidden : SendMessageResult;
}
