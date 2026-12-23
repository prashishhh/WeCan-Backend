namespace WeCan.Domain.Features.Registration;

/// <summary>
/// Security event types recorded by registration. An event holds only its type, its time and, once an account
/// exists, the account identifier. Addresses, names, codes, tokens and network addresses are never recorded.
/// </summary>
public static class RegistrationEvents
{
    /// <summary>A code was sent for a new draft.</summary>
    public const string Started = "registration.started";

    /// <summary>A wrong code was entered for a live draft.</summary>
    public const string CodeRejected = "registration.code_rejected";

    /// <summary>A code was accepted and a registration token issued.</summary>
    public const string Verified = "registration.verified";

    /// <summary>An account was created from a finished draft.</summary>
    public const string Completed = "registration.completed";
}
