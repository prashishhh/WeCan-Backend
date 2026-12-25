namespace WeCan.Application.Features.Discovery.SaveItem;

/// <summary>The outcome of saving an item. Contains no HTTP types.</summary>
public abstract record SaveItemResult
{
    private SaveItemResult() { }

    /// <summary>The item is saved.</summary>
    public sealed record Saved : SaveItemResult;

    /// <summary>
    /// The type is unknown or switched off, or the caller cannot see the item. All give the same answer. Nothing changed.
    /// </summary>
    public sealed record NotFound : SaveItemResult;

    /// <summary>The list is full. Nothing changed.</summary>
    public sealed record Full : SaveItemResult;

    /// <summary>The account is not active, has no birth date or is under 18.</summary>
    public sealed record NotEligible : SaveItemResult;

    /// <summary>The caller is not a WeCan account.</summary>
    public sealed record Forbidden : SaveItemResult;
}
