using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using OpenIddict.Abstractions;
using WeCan.Application.Features.Login.Cleanup;
using WeCan.Domain.Features.Login;

namespace WeCan.Infrastructure.Features.Login.Sessions;

/// <summary>
/// Removes ended sessions 30 days after they ended, expired session selections and confirmations, expired password
/// reset tokens, and token server entries that can no longer be used, through the cleanup role and OpenIddict's own
/// pruning.
/// </summary>
/// <remarks>
/// OpenIddict prunes only tokens and authorizations created before the threshold that are no longer valid, so the
/// entries of a live session are kept. Pruning an authorization clears the link on its ended session.
/// </remarks>
internal sealed class PostgresSessionCleanup(
    [FromKeyedServices(DependencyInjection.CleanupDatabase)] NpgsqlDataSource dataSource,
    IOpenIddictTokenManager tokens,
    IOpenIddictAuthorizationManager authorizations,
    TimeProvider clock) : ISessionCleanup
{
    // Expired and revoked token entries are kept this long, for investigating a reported misuse.
    private static readonly TimeSpan TokenRetention = TimeSpan.FromDays(14);

    // Expired password reset tokens are removed after this grace period.
    private static readonly TimeSpan ResetTokenGrace = TimeSpan.FromHours(1);

    // Expired confirmations are removed after this grace period.
    private static readonly TimeSpan ConfirmationGrace = TimeSpan.FromHours(1);

    public async Task<SessionCleanupReport> PurgeAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        long sessions;
        await using (var command = dataSource.CreateCommand("""
            DELETE FROM wecan.user_sessions
            WHERE coalesce(revoked_at, least(expires_at, last_seen_at + @idle)) < @threshold
            """))
        {
            command.Parameters.Add(new NpgsqlParameter("idle", NpgsqlDbType.Interval) { Value = DeviceSessions.IdleLifetime });
            command.Parameters.Add(new NpgsqlParameter("threshold", NpgsqlDbType.TimestampTz)
            {
                Value = (now - DeviceSessions.RetentionAfterEnd).UtcDateTime
            });
            sessions = await command.ExecuteNonQueryAsync(cancellationToken);
        }

        long selections;
        await using (var command = dataSource.CreateCommand(
                         "DELETE FROM wecan.session_selections WHERE expires_at < @now"))
        {
            command.Parameters.Add(new NpgsqlParameter("now", NpgsqlDbType.TimestampTz) { Value = now.UtcDateTime });
            selections = await command.ExecuteNonQueryAsync(cancellationToken);
        }

        // A code may outlive its confirmation by a few minutes, which the grace period covers.
        long confirmations;
        await using (var command = dataSource.CreateCommand(
                         "DELETE FROM wecan.session_confirmations WHERE expires_at < @threshold"))
        {
            command.Parameters.Add(new NpgsqlParameter("threshold", NpgsqlDbType.TimestampTz)
            {
                Value = (now - ConfirmationGrace).UtcDateTime
            });
            confirmations = await command.ExecuteNonQueryAsync(cancellationToken);
        }

        // A reset token is useless once expired. It is kept one more hour so a request racing its expiry finishes.
        long resetTokens;
        await using (var command = dataSource.CreateCommand(
                         "DELETE FROM wecan.password_reset_tokens WHERE expires_at < @threshold"))
        {
            command.Parameters.Add(new NpgsqlParameter("threshold", NpgsqlDbType.TimestampTz)
            {
                Value = (now - ResetTokenGrace).UtcDateTime
            });
            resetTokens = await command.ExecuteNonQueryAsync(cancellationToken);
        }

        var prunedTokens = await tokens.PruneAsync(now - TokenRetention, cancellationToken);
        var prunedAuthorizations = await authorizations.PruneAsync(now - TokenRetention, cancellationToken);
        return new SessionCleanupReport(sessions, selections, confirmations, resetTokens, prunedTokens,
            prunedAuthorizations);
    }
}
