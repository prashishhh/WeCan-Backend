using WeCan.Application.Features.Login.SignIn;

namespace WeCan.Application.Features.Login.ExternalSignIn;

/// <summary>The result of finishing a Google or Apple sign-in.</summary>
public abstract record ExternalSignInResult
{
    private ExternalSignInResult() { }

    /// <summary>
    /// The identity is linked to an account, which went through device admission like a password sign-in: signed in,
    /// offered the five-device choice, or refused.
    /// </summary>
    public sealed record Account(SignInResult Admission) : ExternalSignInResult;

    /// <summary>
    /// A sign-up draft is ready. The app receives <paramref name="HandoffCode"/> and redeems it with its PKCE verifier.
    /// </summary>
    /// <param name="HandoffCode">The one-time sign-up code for the app.</param>
    /// <param name="ProviderName">The name of the provider the person used: Google or Apple.</param>
    public sealed record SignUp(string HandoffCode, string ProviderName) : ExternalSignInResult
    {
        /// <summary>Keeps the code out of any log line that formats the result.</summary>
        public override string ToString() => nameof(SignUp);
    }

    /// <summary>
    /// Another account has the provider's verified address. Nothing is linked by email: the person is offered to link
    /// the identity by signing in to that account with its password, within <see cref="OfferExpiresAt"/>.
    /// </summary>
    /// <param name="ProviderName">The provider's name as shown to the person, such as Google or Apple.</param>
    /// <param name="Offer">The single-use link offer for the browser.</param>
    /// <param name="OfferExpiresAt">When the offer stops working.</param>
    public sealed record AddressInUse(string ProviderName, string Offer, DateTimeOffset OfferExpiresAt)
        : ExternalSignInResult
    {
        /// <summary>Keeps the offer out of any log line that formats the result.</summary>
        public override string ToString() => nameof(AddressInUse);
    }

    /// <summary>The ticket is missing, used, expired or for another request. The sign-in page is shown again.</summary>
    public sealed record TicketRejected : ExternalSignInResult;
}
