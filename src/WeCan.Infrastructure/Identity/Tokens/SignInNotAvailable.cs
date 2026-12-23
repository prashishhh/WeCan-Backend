using OpenIddict.Server;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace WeCan.Infrastructure.Identity.Tokens;

/// <summary>
/// Answers a valid authorization request while the sign-in page does not exist yet.
/// </summary>
/// <remarks>
/// OpenIddict validates the request first: client, redirect address, response type, scope and PKCE. A request that
/// passes is sent back to the app with the standard <c>temporarily_unavailable</c> error instead of a sign-in page.
/// Step 2B replaces this handler with the sign-in page.
/// </remarks>
internal sealed class SignInNotAvailable : IOpenIddictServerHandler<OpenIddictServerEvents.HandleAuthorizationRequestContext>
{
    /// <summary>The handler registration, ordered like OpenIddict's own request handlers.</summary>
    public static OpenIddictServerHandlerDescriptor Descriptor { get; } =
        OpenIddictServerHandlerDescriptor.CreateBuilder<OpenIddictServerEvents.HandleAuthorizationRequestContext>()
            .UseSingletonHandler<SignInNotAvailable>()
            .SetOrder(int.MinValue + 100_000)
            .SetType(OpenIddictServerHandlerType.Custom)
            .Build();

    /// <inheritdoc />
    public ValueTask HandleAsync(OpenIddictServerEvents.HandleAuthorizationRequestContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.Reject(Errors.TemporarilyUnavailable, "Sign-in is not available yet.");
        return ValueTask.CompletedTask;
    }
}
