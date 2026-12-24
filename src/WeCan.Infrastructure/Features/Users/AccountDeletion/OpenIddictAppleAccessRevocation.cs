using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using NpgsqlTypes;
using OpenIddict.Client;
using WeCan.Application.Features.Login.ExternalSignIn;
using WeCan.Application.Features.Users.AccountDeletion;
using WeCan.Infrastructure.Features.Login.ExternalSignIn;
using WeCan.Infrastructure.Features.Registration;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace WeCan.Infrastructure.Features.Users.AccountDeletion;

/// <summary>
/// Revokes WeCan's access to a linked Apple ID at Apple's token revocation endpoint through the OpenIddict client,
/// which signs the request with the same ES256 client assertion as sign-in.
/// </summary>
/// <remarks>
/// The stored refresh token is read through the account deletion role, decrypted, sent to Apple once and removed when
/// Apple accepts it. An Apple failure is logged by its type only and reported as not revoked: no automatic retry,
/// because the deletion itself never depends on Apple. The token never appears in a log line.
/// </remarks>
internal sealed partial class OpenIddictAppleAccessRevocation(
    [FromKeyedServices(DependencyInjection.AccountDeletionDatabase)] NpgsqlDataSource dataSource,
    AppleTokenProtector protector,
    ExternalSignInAvailability availability,
    IServiceProvider services,
    ILogger<OpenIddictAppleAccessRevocation> logger) : IAppleAccessRevocation
{
    public async Task<AppleRevocation> RevokeAsync(Guid userId, CancellationToken cancellationToken)
    {
        string subject;
        byte[]? sealedToken;
        await using (var command = dataSource.CreateCommand("""
            SELECT l.provider_key, t.token_ciphertext
            FROM wecan.user_logins l
            LEFT JOIN wecan.apple_refresh_tokens t ON t.provider_key = l.provider_key
            WHERE l.user_id = @user AND l.login_provider = 'Apple'
            """))
        {
            command.Add("user", NpgsqlDbType.Uuid, userId);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken))
            {
                return AppleRevocation.NotLinked;
            }

            subject = reader.GetString(0);
            sealedToken = await reader.IsDBNullAsync(1, cancellationToken)
                ? null
                : await reader.GetFieldValueAsync<byte[]>(1, cancellationToken);
        }

        if (!availability.Apple || sealedToken is null || protector.Unprotect(subject, sealedToken) is not { } token)
        {
            return AppleRevocation.NotRevoked;
        }

        try
        {
            await services.GetRequiredService<OpenIddictClientService>().RevokeTokenAsync(
                new OpenIddictClientModels.RevocationRequest
                {
                    ProviderName = DependencyInjection.AppleProviderName,
                    Token = token,
                    TokenTypeHint = TokenTypeHints.RefreshToken,
                    CancellationToken = cancellationToken
                });
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
#pragma warning disable CA1031 // Apple's answer never decides the deletion, so every failure is contained.
        catch (Exception failure)
#pragma warning restore CA1031
        {
            LogRevocationFailed(logger, failure.GetType().Name);
            return AppleRevocation.NotRevoked;
        }

        await using (var delete = dataSource.CreateCommand(
                         "DELETE FROM wecan.apple_refresh_tokens WHERE provider_key = @key"))
        {
            delete.Add("key", NpgsqlDbType.Text, subject);
            await delete.ExecuteNonQueryAsync(CancellationToken.None);
        }

        return AppleRevocation.Revoked;
    }

    [LoggerMessage(EventId = 4201, Level = LogLevel.Warning, Message = "Apple token revocation failed with {ExceptionType}. The account deletion goes ahead; the person can stop using Sign in with Apple in their Apple ID settings.")]
    private static partial void LogRevocationFailed(ILogger logger, string exceptionType);
}
