using System.Security.Cryptography;
using System.Text;
using WeCan.Domain.Features.Moderation;
using WeCan.Domain.Features.Registration;

namespace WeCan.Infrastructure.Features.Moderation.BanRecords;

/// <summary>Turns the verified contacts of banned people into keyed codes, once the owner has switched this on.</summary>
/// <remarks>
/// <para>
/// It has a key of its own. Without the key a code cannot be turned back into a contact, not even by trying every phone
/// number, and the key of the short-lived sign-up codes can be replaced without losing every ban. Replacing this key
/// makes the kept codes useless, and they expire as usual.
/// </para>
/// <para>
/// Off by default: keeping anything after a deletion needs a lawyer's word and a line in the privacy policy first.
/// </para>
/// </remarks>
internal sealed class BanCodes
{
    private const int MinimumKeyBytes = 32;

    private readonly byte[] key = [];
    private readonly int keptForMonths;

    /// <summary>Checks the settings, so a mistake stops the start instead of losing bans quietly.</summary>
    public BanCodes(bool isOn, string? base64Key, int? keptForMonths, string? verificationKey)
    {
        IsOn = isOn;
        this.keptForMonths = keptForMonths ?? BanRecordRules.DefaultKeptForMonths;
        if (this.keptForMonths is < 1 or > BanRecordRules.MaxKeptForMonths)
        {
            throw new InvalidOperationException(
                $"Configure BanRecords:KeptForMonths from 1 to {BanRecordRules.MaxKeptForMonths}.");
        }

        if (!isOn)
        {
            return;
        }

        key = Decode(base64Key);
        if (key.Length < MinimumKeyBytes || key.AsSpan().SequenceEqual(Decode(verificationKey)))
        {
            throw new InvalidOperationException($"Configure BanRecords:Key as at least {MinimumKeyBytes} random bytes in "
                + "base64, different from Registration:VerificationKey.");
        }
    }

    /// <summary>Whether codes are kept and compared.</summary>
    public bool IsOn { get; }

    /// <summary>Until when the codes of an account are kept whose deletion completes now.</summary>
    public DateTimeOffset KeptUntil(DateTimeOffset deletedAt) => deletedAt.AddMonths(keptForMonths);

    /// <summary>The code of a contact. An email address has its lookup form and a phone number its stored form.</summary>
    public byte[] Of(BanIdentifierKind kind, string contact) =>
        HMACSHA256.HashData(key, Encoding.UTF8.GetBytes($"ban:{(short)kind}:{contact}"));

    /// <summary>The codes of everything that a finished sign-up proved.</summary>
    public (short[] Kinds, byte[][] Codes) OfSignUp(RegistrationMethod method, string? destination, string? providerKey)
    {
        var contacts = new List<(BanIdentifierKind Kind, string Contact)>();
        if (providerKey is not null)
        {
            contacts.Add((method == RegistrationMethod.Google ? BanIdentifierKind.Google : BanIdentifierKind.Apple,
                providerKey));
        }

        if (destination is not null)
        {
            contacts.Add(method == RegistrationMethod.Phone
                ? (BanIdentifierKind.Phone, destination)
                : (BanIdentifierKind.Email, EmailDestination.TryCreate(destination)?.LookupKey
                    ?? throw new InvalidOperationException("A stored draft holds an unusable address.")));
        }

        return ([.. contacts.Select(contact => (short)contact.Kind)],
            [.. contacts.Select(contact => Of(contact.Kind, contact.Contact))]);
    }

    private static byte[] Decode(string? base64)
    {
        try
        {
            return Convert.FromBase64String(base64 ?? string.Empty);
        }
        catch (FormatException)
        {
            return [];
        }
    }
}
