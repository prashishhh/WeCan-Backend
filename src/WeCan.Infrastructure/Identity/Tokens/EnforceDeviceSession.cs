using OpenIddict.Abstractions;
using OpenIddict.Server;
using WeCan.Application.Features.Login.RenewSession;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace WeCan.Infrastructure.Identity.Tokens;

/// <summary>
/// Checks the device session each time the token endpoint is about to issue tokens, for a code or a refresh token.
/// </summary>
/// <remarks>
/// The token names its session (<c>sid</c>) and account (<c>sub</c>). Tokens are refused with <c>invalid_grant</c>
/// once the session was signed out or replaced, went unused for 30 days, reached 90 days, or its account is no
/// longer active. Otherwise the next refresh token is cut short so it never outlives the session.
/// </remarks>
internal sealed class EnforceDeviceSession(RenewSessionHandler renewSessionHandler)
    : IOpenIddictServerHandler<OpenIddictServerEvents.ProcessSignInContext>
{
    /// <summary>The session claim, also carried in access tokens for per-request checks.</summary>
    public const string SessionClaim = "sid";

    /// <summary>The handler registration, right after OpenIddict validates the sign-in and before tokens exist.</summary>
    public static OpenIddictServerHandlerDescriptor Descriptor { get; } =
        OpenIddictServerHandlerDescriptor.CreateBuilder<OpenIddictServerEvents.ProcessSignInContext>()
            .UseScopedHandler<EnforceDeviceSession>()
            .SetOrder(OpenIddictServerHandlers.ValidateSignInDemand.Descriptor.Order + 500)
            .SetType(OpenIddictServerHandlerType.Custom)
            .Build();

    /// <inheritdoc />
    public async ValueTask HandleAsync(OpenIddictServerEvents.ProcessSignInContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.EndpointType != OpenIddictServerEndpointType.Token)
        {
            return;
        }

        var principal = context.Principal;
        var lifetime = principal is not null
            && Guid.TryParseExact(principal.GetClaim(SessionClaim), "D", out var sessionId)
            && Guid.TryParseExact(principal.GetClaim(Claims.Subject), "D", out var userId)
                ? await renewSessionHandler.HandleAsync(sessionId, userId, context.CancellationToken)
                : null;
        if (lifetime is not { } refreshLifetime)
        {
            context.Reject(Errors.InvalidGrant, "The sign-in on this device has ended. Sign in again.");
            return;
        }

        principal!.SetRefreshTokenLifetime(refreshLifetime);
    }
}
