using WeCan.Application.Features.Registration;
using WeCan.Application.Features.Registration.Delivery;

namespace WeCan.Application.Features.Login.StartPasswordReset;

/// <summary>Stores password reset requests and finds the account a contact belongs to.</summary>
public interface IPasswordResetRequests
{
    /// <summary>
    /// Counts a send to the contact and, when an active account has it as its confirmed contact, stores a new code
    /// for that account and ends its earlier codes. The steps run in one transaction, serialized per contact, and
    /// take the same work whether or not an account exists.
    /// </summary>
    /// <returns>The account's contact to deliver the code to, no account, or how long to wait.</returns>
    Task<ResetRequestOutcome> CreateAsync(NewPasswordReset request, CancellationToken cancellationToken);
}

/// <summary>A reset request to store. Holds keyed verifiers only, never the code.</summary>
/// <param name="ResetId">The identifier of the request and of its code.</param>
/// <param name="Channel">Email or WhatsApp, from the kind of contact typed.</param>
/// <param name="LookupKey">The contact in the form accounts store it: the upper-case email key or E.164 number.</param>
/// <param name="DestinationKey">The keyed verifier that counts sends to the contact, shared with sign-up.</param>
/// <param name="CodeVerifier">The keyed verifier stored in place of the code.</param>
/// <param name="RequestedAt">When the request was made.</param>
public sealed record NewPasswordReset(Guid ResetId, DeliveryChannel Channel, string LookupKey, byte[] DestinationKey,
    byte[] CodeVerifier, DateTimeOffset RequestedAt);

/// <summary>The outcome of storing a reset request.</summary>
public abstract record ResetRequestOutcome
{
    private ResetRequestOutcome() { }

    /// <summary>An active account has the contact. Its code was stored.</summary>
    /// <param name="Address">The contact exactly as stored on the account, which receives the code.</param>
    public sealed record ForAccount(string Address) : ResetRequestOutcome;

    /// <summary>No active account has the contact. Only the send was counted.</summary>
    public sealed record NoAccount : ResetRequestOutcome;

    /// <summary>The contact's send limit is reached. Nothing was stored.</summary>
    /// <param name="RetryAfter">How long to wait.</param>
    public sealed record RateLimited(TimeSpan RetryAfter) : ResetRequestOutcome;
}
