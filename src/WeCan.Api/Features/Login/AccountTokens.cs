using System.Net.Http.Headers;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace WeCan.Api.Features.Login;

/// <summary>
/// Tells access tokens from WeCan's own token server apart from tokens of an external identity provider, as decision
/// 0003 keeps both until a separate decision retires the external path.
/// </summary>
/// <remarks>
/// Routing reads the issuer of the bearer token without trusting it: the chosen scheme then validates the signature,
/// issuer, audience, type and lifetime in full. A token that claims the WeCan issuer is therefore only ever accepted
/// with WeCan's keys, and any other token only with the external provider's keys.
/// </remarks>
internal sealed class AccountTokens
{
    private static readonly JsonWebTokenHandler Reader = new();

    /// <summary>Creates the check for a token server issuer, or for none when the token server is off.</summary>
    /// <param name="issuer">The configured <c>TokenServer:Issuer</c>, or null.</param>
    public AccountTokens(Uri? issuer) => Issuer = issuer?.AbsoluteUri;

    /// <summary>The issuer written into WeCan access tokens, or null when the token server is off.</summary>
    public string? Issuer { get; }

    /// <summary>Whether a validated issuer claim names WeCan's own token server.</summary>
    public bool IsWeCanIssuer(string issuer) => Issuer is not null && string.Equals(issuer, Issuer, StringComparison.Ordinal);

    /// <summary>Whether the request's single bearer token claims to come from WeCan's own token server.</summary>
    public bool ClaimsWeCanIssuer(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (Issuer is null || context.Request.Headers.Authorization is not { Count: 1 } headers
            || !AuthenticationHeaderValue.TryParse(headers[0], out var header)
            || !string.Equals(header.Scheme, "Bearer", StringComparison.OrdinalIgnoreCase)
            || header.Parameter is not { } token || !Reader.CanReadToken(token))
        {
            return false;
        }

        try
        {
            return IsWeCanIssuer(Reader.ReadJsonWebToken(token).Issuer);
        }
        catch (Exception exception) when (exception is SecurityTokenMalformedException or ArgumentException)
        {
            // A malformed token goes to the default scheme, which rejects it.
            return false;
        }
    }
}
