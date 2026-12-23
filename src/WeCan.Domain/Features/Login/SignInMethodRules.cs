namespace WeCan.Domain.Features.Login;

/// <summary>
/// Rules for the ways an account signs in: its password and the Google or Apple identities linked to it.
/// </summary>
/// <remarks>
/// A provider identity is linked to an existing account only after that account's password is entered, never because
/// the addresses match. Removing a link needs a session that signed in moments ago, and is refused when it would leave
/// the account with no way to sign in.
/// </remarks>
public static class SignInMethodRules
{
    /// <summary>How long the offer to link a provider identity waits for the account's password.</summary>
    public static readonly TimeSpan LinkOfferLifetime = TimeSpan.FromMinutes(5);

    /// <summary>
    /// How recently the calling session must have signed in to remove a provider link. A stolen access or refresh
    /// token of an older session cannot remove a sign-in method.
    /// </summary>
    public static readonly TimeSpan RecentSignIn = TimeSpan.FromMinutes(10);

    /// <summary>The name of a provider in the API, in lower case: <c>google</c> or <c>apple</c>.</summary>
    public static string ApiName(ExternalProvider provider) => provider switch
    {
        ExternalProvider.Google => "google",
        ExternalProvider.Apple => "apple",
        _ => throw new ArgumentOutOfRangeException(nameof(provider))
    };

    /// <summary>Reads a provider from its API name, exactly as <see cref="ApiName"/> writes it.</summary>
    public static ExternalProvider? FromApiName(string? name) => name switch
    {
        "google" => ExternalProvider.Google,
        "apple" => ExternalProvider.Apple,
        _ => null
    };

    /// <summary>
    /// Whether removing one provider link leaves the account a way to sign in: its password, or another linked
    /// provider.
    /// </summary>
    /// <param name="hasPassword">Whether the account has a password.</param>
    /// <param name="linkedProviders">How many providers are linked, the one to remove included.</param>
    public static bool CanUnlink(bool hasPassword, int linkedProviders)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(linkedProviders);
        return linkedProviders > 0 && (hasPassword || linkedProviders > 1);
    }
}
