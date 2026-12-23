using OpenIddict.Abstractions;
using OpenIddict.Validation;
using WeCan.Application.Features.Login.CheckSession;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace WeCan.Infrastructure.Identity.Tokens;

/// <summary>
/// Checks the device session behind every WeCan access token the API accepts, after its signature, issuer, audience,
/// type and lifetime are validated.
/// </summary>
/// <remarks>
/// A token whose session was signed out or replaced, went unused for 30 days, reached 90 days, or whose sign-in was
/// ended by refresh token reuse is rejected as <c>invalid_token</c>, so the API answers 401 on the very next request
/// instead of when the 15-minute token expires. This is the one database lookup per request accepted in decision 0003.
/// </remarks>
internal sealed class RequireLiveSession(CheckSessionHandler checkSessionHandler)
    : IOpenIddictValidationHandler<OpenIddictValidationEvents.ProcessAuthenticationContext>
{
    /// <summary>The handler registration, right after OpenIddict validates the access token.</summary>
    public static OpenIddictValidationHandlerDescriptor Descriptor { get; } =
        OpenIddictValidationHandlerDescriptor.CreateBuilder<OpenIddictValidationEvents.ProcessAuthenticationContext>()
            .UseScopedHandler<RequireLiveSession>()
            .SetOrder(OpenIddictValidationHandlers.ValidateAccessToken.Descriptor.Order + 500)
            .SetType(OpenIddictValidationHandlerType.Custom)
            .Build();

    /// <inheritdoc />
    public async ValueTask HandleAsync(OpenIddictValidationEvents.ProcessAuthenticationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var principal = context.AccessTokenPrincipal;
        if (principal is null)
        {
            return;
        }

        var live = Guid.TryParseExact(principal.GetClaim(EnforceDeviceSession.SessionClaim), "D", out var sessionId)
            && Guid.TryParseExact(principal.GetClaim(Claims.Subject), "D", out var userId)
            && await checkSessionHandler.HandleAsync(sessionId, userId, context.CancellationToken);
        if (!live)
        {
            context.Reject(Errors.InvalidToken, "The sign-in on this device has ended. Sign in again.");
        }
    }
}
