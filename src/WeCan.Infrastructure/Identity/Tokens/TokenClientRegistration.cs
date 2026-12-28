using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OpenIddict.Abstractions;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace WeCan.Infrastructure.Identity.Tokens;

/// <summary>
/// Registers the WeCan app client and the API scope when the API starts, from validated configuration.
/// </summary>
/// <remarks>
/// <para>
/// The client is public: it holds no secret and must use authorization code with PKCE S256. It may use only the
/// authorization and token endpoints, the authorization code and refresh token grants, and the profile scope. Its
/// redirect addresses are replaced with the configured list on every start, so a removed address stops working.
/// </para>
/// <para>
/// Every server runs this on start. A transaction-level advisory lock makes concurrent starts take turns, and each
/// writes the same definition, so the outcome does not depend on order.
/// </para>
/// </remarks>
internal sealed partial class TokenClientRegistration(IServiceScopeFactory scopes, TokenServerSettings settings,
    ILogger<TokenClientRegistration> logger) : IHostedService
{
    // Any constant shared by all servers; it only serializes this registration.
    private const long RegistrationLock = 0x5745_4341_4E5F_4331;

    /// <inheritdoc />
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TokenDatabase>().UseClientRegistration();
        var store = scope.ServiceProvider.GetRequiredService<TokenStore>();
        await using var transaction = await store.Database.BeginTransactionAsync(cancellationToken);
        await store.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({RegistrationLock})", cancellationToken);
        var scopeManager = scope.ServiceProvider.GetRequiredService<IOpenIddictScopeManager>();
        await RegisterScopeAsync(scopeManager, TokenServerSettings.ProfileReadScope, "Read your WeCan profile",
            cancellationToken);
        await RegisterScopeAsync(scopeManager, TokenServerSettings.ManageSessionsScope,
            "See and sign out the devices signed in to your WeCan account", cancellationToken);
        await RegisterScopeAsync(scopeManager, TokenServerSettings.ManageSignInMethodsScope,
            "See and remove the Google and Apple sign-ins of your WeCan account", cancellationToken);
        await RegisterScopeAsync(scopeManager, TokenServerSettings.DeleteAccountScope, "Delete your WeCan account",
            cancellationToken);
        await RegisterScopeAsync(scopeManager, TokenServerSettings.DeactivateAccountScope,
            "Deactivate your WeCan account", cancellationToken);
        await RegisterScopeAsync(scopeManager, TokenServerSettings.EditProfileScope,
            "Change the display name and username of your WeCan account", cancellationToken);
        await RegisterScopeAsync(scopeManager, TokenServerSettings.UseDiscoveryScope,
            "Use Discovery with your WeCan account", cancellationToken);
        await RegisterScopeAsync(scopeManager, TokenServerSettings.UseChatScope,
            "Read and send your WeCan messages", cancellationToken);
        await RegisterScopeAsync(scopeManager, TokenServerSettings.UseBandScope,
            "Connect your fitness band to your WeCan account", cancellationToken);
        await RegisterClientAsync(scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>(),
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        LogRegistered(logger, TokenServerSettings.AppClientId, settings.RedirectUris.Count);
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    // Each scope grants access to the WeCan API audience only.
    private async Task RegisterScopeAsync(IOpenIddictScopeManager manager, string name, string displayName,
        CancellationToken cancellationToken)
    {
        var descriptor = new OpenIddictScopeDescriptor
        {
            Name = name,
            DisplayName = displayName,
            Resources = { settings.Audience }
        };
        if (await manager.FindByNameAsync(name, cancellationToken) is { } existing)
        {
            await manager.UpdateAsync(existing, descriptor, cancellationToken);
        }
        else
        {
            await manager.CreateAsync(descriptor, cancellationToken);
        }
    }

    private async Task RegisterClientAsync(IOpenIddictApplicationManager manager, CancellationToken cancellationToken)
    {
        var descriptor = new OpenIddictApplicationDescriptor
        {
            ClientId = TokenServerSettings.AppClientId,
            ClientType = ClientTypes.Public,
            ApplicationType = ApplicationTypes.Native,
            ConsentType = ConsentTypes.Implicit,
            DisplayName = "WeCan",
            Permissions =
            {
                Permissions.Endpoints.Authorization,
                Permissions.Endpoints.Token,
                Permissions.GrantTypes.AuthorizationCode,
                Permissions.GrantTypes.RefreshToken,
                Permissions.ResponseTypes.Code,
                Permissions.Prefixes.Scope + TokenServerSettings.ProfileReadScope,
                Permissions.Prefixes.Scope + TokenServerSettings.ManageSessionsScope,
                Permissions.Prefixes.Scope + TokenServerSettings.ManageSignInMethodsScope,
                Permissions.Prefixes.Scope + TokenServerSettings.DeleteAccountScope,
                Permissions.Prefixes.Scope + TokenServerSettings.DeactivateAccountScope,
                Permissions.Prefixes.Scope + TokenServerSettings.EditProfileScope,
                Permissions.Prefixes.Scope + TokenServerSettings.UseDiscoveryScope,
                Permissions.Prefixes.Scope + TokenServerSettings.UseChatScope,
                Permissions.Prefixes.Scope + TokenServerSettings.UseBandScope
            },
            Requirements = { Requirements.Features.ProofKeyForCodeExchange }
        };
        foreach (var redirect in settings.RedirectUris)
        {
            descriptor.RedirectUris.Add(redirect);
        }

        if (await manager.FindByClientIdAsync(TokenServerSettings.AppClientId, cancellationToken) is { } existing)
        {
            await manager.UpdateAsync(existing, descriptor, cancellationToken);
        }
        else
        {
            await manager.CreateAsync(descriptor, cancellationToken);
        }
    }

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Registered token client {ClientId} with {RedirectCount} redirect addresses.")]
    private static partial void LogRegistered(ILogger logger, string clientId, int redirectCount);
}
