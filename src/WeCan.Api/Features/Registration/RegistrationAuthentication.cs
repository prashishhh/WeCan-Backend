using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using WeCan.Api.Common;
using WeCan.Application.Features.Registration;
using WeCan.Application.Features.Registration.AuthenticateRegistration;

namespace WeCan.Api.Features.Registration;

/// <summary>Authenticates a registration bearer only on endpoints that explicitly request this scheme.</summary>
internal sealed class RegistrationAuthentication(IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger, UrlEncoder encoder, AuthenticateRegistrationHandler handler)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "Registration";
    private const string DraftClaim = "registration_draft";
    private const string TokenClaim = "registration_credential";

    public static bool IsDraftRoute(HttpContext context) =>
        context.GetEndpoint()?.Metadata.GetMetadata<IAuthorizeData>()?.Policy == Policies.EditRegistration;

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!IsDraftRoute(Context) || Request.Headers.Authorization.Count != 1
            || !AuthenticationHeaderValue.TryParse(Request.Headers.Authorization[0], out var header)
            || !string.Equals(header.Scheme, "Bearer", StringComparison.OrdinalIgnoreCase)
            || await handler.HandleAsync(header.Parameter, Context.RequestAborted) is not { } access)
        {
            return AuthenticateResult.NoResult();
        }

        var identity = new ClaimsIdentity([
            new Claim(DraftClaim, access.DraftId.ToString("D")),
            new Claim(TokenClaim, access.TokenId.ToString("D"))
        ], SchemeName);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        Response.Headers.WWWAuthenticate = "Bearer";
        Response.Headers.CacheControl = "no-store";
        return base.HandleChallengeAsync(properties);
    }

    /// <summary>Ignores account claims, client-supplied IDs and principals from other schemes.</summary>
    public static RegistrationAccess? Access(ClaimsPrincipal? user) =>
        user?.Identity is ClaimsIdentity { IsAuthenticated: true, AuthenticationType: SchemeName } identity
        && Guid.TryParse(identity.FindFirst(DraftClaim)?.Value, out var draft)
        && Guid.TryParse(identity.FindFirst(TokenClaim)?.Value, out var token)
            ? new RegistrationAccess(draft, token) : null;
}
