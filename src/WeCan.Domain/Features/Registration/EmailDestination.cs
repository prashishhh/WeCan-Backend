namespace WeCan.Domain.Features.Registration;

/// <summary>An email address accepted for verification. Keeps the delivery spelling with a lowercase domain.</summary>
public sealed class EmailDestination
{
    public const int MaxLength = 254;
    private const int MaxLocalLength = 64;

    private EmailDestination(string address, string localPart, string domain)
    {
        Address = address;
        LocalPart = localPart;
        Domain = domain;
    }

    /// <summary>The address used for delivery and stored in the draft.</summary>
    public string Address { get; }

    /// <summary>Case-insensitive form shared by every spelling of the address. Used for limits and lookups.</summary>
    public string LookupKey => Address.ToUpperInvariant();

    private string LocalPart { get; }
    private string Domain { get; }

    /// <summary>Hides most of the mailbox name while keeping the domain, for example a***@example.com.</summary>
    public string Masked => $"{LocalPart[0]}***@{Domain}";

    /// <summary>
    /// Validates and normalizes an address. Returns null for anything unusable, without saying why.
    /// </summary>
    /// <remarks>
    /// Outer whitespace is trimmed and the domain is lowercased. The mailbox name keeps its spelling, including
    /// plus tags and dots. Only ASCII addresses are accepted at present.
    /// </remarks>
    public static EmailDestination? TryCreate(string? input)
    {
        if (input is null)
        {
            return null;
        }

        var trimmed = input.Trim();
        if (trimmed.Length is 0 or > MaxLength)
        {
            return null;
        }

        var at = trimmed.IndexOf('@', StringComparison.Ordinal);
        if (at <= 0 || at > MaxLocalLength || at != trimmed.LastIndexOf('@') || at == trimmed.Length - 1)
        {
            return null;
        }

        foreach (var character in trimmed)
        {
            if (char.IsWhiteSpace(character) || char.IsControl(character) || character > '\u007e')
            {
                return null;
            }
        }

        var localPart = trimmed[..at];
        var domain = trimmed[(at + 1)..].ToLowerInvariant();
        var labels = domain.Split('.');
        if (labels.Length < 2 || labels.Any(label => label.Length is 0 or > 63
            || label[0] == '-' || label[^1] == '-' || !label.All(c => char.IsAsciiLetterOrDigit(c) || c == '-')))
        {
            return null;
        }

        return new EmailDestination($"{localPart}@{domain}", localPart, domain);
    }
}
