namespace WeCan.Application.Features.Chat.DeleteMessage;

/// <summary>The outcome of deleting a message. Contains no HTTP types.</summary>
public abstract record DeleteMessageResult
{
    private DeleteMessageResult() { }

    /// <summary>The text is gone, now or by an earlier attempt.</summary>
    public sealed record Deleted : DeleteMessageResult;

    /// <summary>The caller has no such chat, or did not write such a message in it.</summary>
    public sealed record NotFound : DeleteMessageResult;

    /// <summary>The account is not active, has no birth date or is under 18.</summary>
    public sealed record NotEligible : DeleteMessageResult;

    /// <summary>The caller is not a WeCan account.</summary>
    public sealed record Forbidden : DeleteMessageResult;
}
