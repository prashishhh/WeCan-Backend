namespace WeCan.Domain.Features.Moderation;

/// <summary>
/// What staff search an account by: a whole username, email address or phone number. A part of one finds nothing, so
/// the search cannot be used to browse people.
/// </summary>
/// <param name="Kind">Which of the three it is.</param>
/// <param name="Value">The value in the form the database compares.</param>
public sealed record AccountSearch(AccountSearchKind Kind, string Value)
{
    private const int MaxLength = 254;

    /// <summary>Returns null when the text is none of the three. Phone numbers need the country code.</summary>
    public static AccountSearch? TryCreate(string? input)
    {
        var text = input?.Trim();
        if (text is not { Length: > 0 and <= MaxLength } || text.Any(char.IsControl))
        {
            return null;
        }

        if (text[0] == '+')
        {
            var digits = string.Concat(text[1..].Where(character => character is not (' ' or '-')));
            return digits.Length is >= 7 and <= 15 && digits.All(char.IsAsciiDigit)
                ? new AccountSearch(AccountSearchKind.Phone, "+" + digits) : null;
        }

        if (text.IndexOf('@', StringComparison.Ordinal) > 0)
        {
            return new AccountSearch(AccountSearchKind.Email, text.ToUpperInvariant());
        }

        var username = text.TrimStart('@');
        return username.Length > 0 && !username.Any(char.IsWhiteSpace)
            ? new AccountSearch(AccountSearchKind.Username, username.ToUpperInvariant()) : null;
    }
}

/// <summary>The three ways to find an account.</summary>
public enum AccountSearchKind
{
    /// <summary>The username, with or without the sign in front.</summary>
    Username = 1,

    /// <summary>The confirmed email address.</summary>
    Email = 2,

    /// <summary>The confirmed phone number.</summary>
    Phone = 3
}
