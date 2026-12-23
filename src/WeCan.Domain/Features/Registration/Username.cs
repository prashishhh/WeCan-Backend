namespace WeCan.Domain.Features.Registration;

/// <summary>A canonical handle suitable for selection. Only account creation can claim it.</summary>
public sealed class Username
{
    public const int MaxLength = 30;

    private Username(string value) => Value = value;

    /// <summary>Lowercase spelling stored in drafts and used for username holds.</summary>
    public string Value { get; }

    /// <summary>Applies the same syntax and reserved words as the account constraints in migration 002.</summary>
    public static Username? TryCreate(string? input)
    {
        var name = input?.Trim();
        if (name is null || name.Length is < 3 or > MaxLength || name[0] == '.' || name[^1] == '.'
            || name.Contains("..", StringComparison.Ordinal)
            || !name.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '.'))
        {
            return null;
        }

        // Check ASCII before folding so Unicode lookalikes cannot become valid handles.
        var value = name.ToLowerInvariant();
        return value is "admin" or "administrator" or "official" or "support" or "wecan" or "moderator"
            or "security" or "help" ? null : new Username(value);
    }
}
