namespace WeCan.Application.Features.Discovery.RemoveSavedItem;

/// <summary>The outcome of removing a saved item. Contains no HTTP types.</summary>
public abstract record RemoveSavedItemResult
{
    private RemoveSavedItemResult() { }

    /// <summary>The item is not on the list, whether or not it was before.</summary>
    public sealed record Removed : RemoveSavedItemResult;

    /// <summary>The type is unknown. Nothing changed.</summary>
    public sealed record NotFound : RemoveSavedItemResult;

    /// <summary>The account is not active, has no birth date or is under 18.</summary>
    public sealed record NotEligible : RemoveSavedItemResult;

    /// <summary>The caller is not a WeCan account.</summary>
    public sealed record Forbidden : RemoveSavedItemResult;
}
