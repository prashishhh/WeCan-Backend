using OpenIddict.Server;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace WeCan.Infrastructure.Identity.Tokens;

/// <summary>
/// Refuses an authorization request unless it names the PKCE method S256 explicitly.
/// </summary>
/// <remarks>
/// OpenIddict requires a code challenge, but RFC 7636 lets a client omit the method, which then means
/// <c>plain</c>: the challenge is the verifier itself, so an intercepted request is enough to redeem the code. The
/// WeCan app always sends S256, so anything else is refused, whatever the library's defaults.
/// </remarks>
internal sealed class RequireS256CodeChallenge
    : IOpenIddictServerHandler<OpenIddictServerEvents.ValidateAuthorizationRequestContext>
{
    /// <summary>The handler registration, after OpenIddict's own request validation.</summary>
    public static OpenIddictServerHandlerDescriptor Descriptor { get; } =
        OpenIddictServerHandlerDescriptor.CreateBuilder<OpenIddictServerEvents.ValidateAuthorizationRequestContext>()
            .UseSingletonHandler<RequireS256CodeChallenge>()
            .SetOrder(int.MaxValue - 100_000)
            .SetType(OpenIddictServerHandlerType.Custom)
            .Build();

    /// <inheritdoc />
    public ValueTask HandleAsync(OpenIddictServerEvents.ValidateAuthorizationRequestContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!string.Equals(context.Request.CodeChallengeMethod, CodeChallengeMethods.Sha256, StringComparison.Ordinal))
        {
            context.Reject(Errors.InvalidRequest, "The code_challenge_method parameter must be S256.");
        }

        return ValueTask.CompletedTask;
    }
}
