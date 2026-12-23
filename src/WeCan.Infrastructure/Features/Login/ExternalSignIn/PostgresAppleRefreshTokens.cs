using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Login.ExternalSignIn;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Login.ExternalSignIn;

/// <summary>
/// Stores Apple refresh tokens in <c>wecan.apple_refresh_tokens</c> through the external sign-in role, encrypted by
/// <see cref="AppleTokenProtector"/>. The role can write tokens but never read them back.
/// </summary>
internal sealed class PostgresAppleRefreshTokens(
    [FromKeyedServices(DependencyInjection.ExternalSignInDatabase)] NpgsqlDataSource dataSource,
    AppleTokenProtector protector) : IAppleRefreshTokens
{
    public async Task StoreAsync(string subject, string refreshToken, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        // The latest token replaces the earlier one: Apple issues a new one at each sign-in, and either revokes
        // the same grant. The update repeats the parameters rather than reading EXCLUDED, which would need SELECT on
        // the ciphertext column; the role may only write it.
        await using var command = dataSource.CreateCommand("""
            INSERT INTO wecan.apple_refresh_tokens (provider_key, token_ciphertext, updated_at)
            VALUES (@key, @token, @now)
            ON CONFLICT (provider_key) DO UPDATE
            SET token_ciphertext = @token, updated_at = @now
            """);
        command.Add("key", NpgsqlDbType.Text, subject);
        command.Add("token", NpgsqlDbType.Bytea, protector.Protect(subject, refreshToken));
        command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(now));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
