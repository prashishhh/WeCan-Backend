using WeCan.Application.Features.Registration.Delivery;
using WeCan.Domain.Features.Registration;

namespace WeCan.Application.Features.Login.SignIn;

/// <summary>What a person signs in with: a verified email address or a verified phone number.</summary>
/// <param name="Kind">Which kind of contact the name is.</param>
/// <param name="LookupKey">
/// The value shared by every spelling: the upper-case email lookup key, or the E.164 phone number.
/// </param>
public sealed record LoginName(LoginNameKind Kind, string LookupKey)
{
    /// <summary>
    /// Reads the sign-in field. Text with an <c>@</c> is an email address; anything else must be an international
    /// mobile number. Returns null for anything unusable, without saying why.
    /// </summary>
    /// <param name="typed">The field as typed.</param>
    /// <param name="phoneNumbers">The phone number rules shared with sign-up.</param>
    public static LoginName? Parse(string? typed, IPhoneNumberParser phoneNumbers)
    {
        ArgumentNullException.ThrowIfNull(phoneNumbers);
        if (typed is null)
        {
            return null;
        }

        if (typed.Contains('@', StringComparison.Ordinal))
        {
            return EmailDestination.TryCreate(typed) is { } email ? new(LoginNameKind.Email, email.LookupKey) : null;
        }

        return phoneNumbers.TryParse(typed) is { } phone ? new(LoginNameKind.Phone, phone.LookupKey) : null;
    }
}

/// <summary>The kinds of contact an account can sign in with.</summary>
public enum LoginNameKind
{
    /// <summary>A verified email address.</summary>
    Email,

    /// <summary>A verified mobile number.</summary>
    Phone
}
