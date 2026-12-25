using WeCan.Application.Features.Chat.Conversations;

namespace WeCan.Application.Features.Chat.ReadMessages;

/// <summary>The outcome of reading messages. Contains no HTTP types.</summary>
public abstract record ReadMessagesResult
{
    private ReadMessagesResult() { }

    /// <summary>The part that was asked for, in the order it was written.</summary>
    public sealed record Found(MessagePage Page) : ReadMessagesResult;

    /// <summary>The place or the limit is not valid.</summary>
    public sealed record Invalid : ReadMessagesResult;

    /// <summary>The caller has no such chat.</summary>
    public sealed record NotFound : ReadMessagesResult;

    /// <summary>The account is not active, has no birth date or is under 18.</summary>
    public sealed record NotEligible : ReadMessagesResult;

    /// <summary>The caller is not a WeCan account.</summary>
    public sealed record Forbidden : ReadMessagesResult;
}
