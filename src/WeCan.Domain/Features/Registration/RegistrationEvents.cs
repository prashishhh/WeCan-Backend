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

    /// <summary>A Google or Apple sign-up started or resumed a verified draft and handed it to the app.</summary>
    public const string ProviderStarted = "registration.provider_started";

    /// <summary>The app exchanged a provider sign-up's one-time code for a registration token.</summary>
    public const string HandoffRedeemed = "registration.handoff_redeemed";
}
