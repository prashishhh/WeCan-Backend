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
    public sealed record SignUp(string HandoffCode) : ExternalSignInResult
    {
        /// <summary>Keeps the code out of any log line that formats the result.</summary>
        public override string ToString() => nameof(SignUp);
    }

    /// <summary>
    /// Another account has the provider's verified address. The person signs in to it first; nothing is linked by
    /// email.
    /// </summary>
    /// <param name="ProviderName">The provider's name as shown to the person, such as Google or Apple.</param>
    public sealed record AddressInUse(string ProviderName) : ExternalSignInResult;

    /// <summary>The ticket is missing, used, expired or for another request. The sign-in page is shown again.</summary>
    public sealed record TicketRejected : ExternalSignInResult;
}
