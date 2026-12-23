using WeCan.Domain.Features.Login;

namespace WeCan.Application.Features.Login.ExternalSignIn;

/// <summary>Which sign-in providers this server is configured for. A provider without settings is never offered.</summary>
/// <param name="Google">Whether Google sign-in has a client identifier and secret.</param>
public sealed record ExternalSignInAvailability(bool Google)
{
    /// <summary>No provider configured, as on a server without the token server.</summary>
    public static ExternalSignInAvailability None { get; } = new(false);

    /// <summary>Whether the provider can be offered on the sign-in page.</summary>
    public bool IsEnabled(ExternalProvider provider) => provider switch
    {
        ExternalProvider.Google => Google,
        _ => false
    };
}
