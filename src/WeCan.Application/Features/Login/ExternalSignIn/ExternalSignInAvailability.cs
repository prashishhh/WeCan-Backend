using WeCan.Domain.Features.Login;

namespace WeCan.Application.Features.Login.ExternalSignIn;

/// <summary>Which sign-in providers this server is configured for. A provider without settings is never offered.</summary>
/// <param name="Google">Whether Google sign-in has a client identifier and secret.</param>
/// <param name="Apple">Whether Apple sign-in has a services identifier, team, key identifier and key.</param>
public sealed record ExternalSignInAvailability(bool Google, bool Apple)
{
    /// <summary>No provider configured, as on a server without the token server.</summary>
    public static ExternalSignInAvailability None { get; } = new(false, false);

    /// <summary>Whether the provider can be offered on the sign-in page.</summary>
    public bool IsEnabled(ExternalProvider provider) => provider switch
    {
        ExternalProvider.Google => Google,
        ExternalProvider.Apple => Apple,
        _ => false
    };
}
