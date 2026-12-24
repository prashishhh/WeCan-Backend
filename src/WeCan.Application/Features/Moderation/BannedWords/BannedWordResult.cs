namespace WeCan.Application.Features.Moderation.BannedWords;

/// <summary>The outcome of changing the banned word list. Contains no HTTP types.</summary>
public abstract record BannedWordResult
{
    private BannedWordResult() { }

    /// <summary>The list is changed.</summary>
    public sealed record Changed : BannedWordResult;

    /// <summary>A field is missing or not usable.</summary>
    public sealed record Invalid(string Field) : BannedWordResult;

    /// <summary>The word is on the list already.</summary>
    public sealed record AlreadyListed : BannedWordResult;

    /// <summary>The word is not on the list.</summary>
    public sealed record NotFound : BannedWordResult;

    /// <summary>The caller is not on the team.</summary>
    public sealed record Forbidden : BannedWordResult;
}
