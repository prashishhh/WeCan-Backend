using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Registration.Cleanup;
using WeCan.Domain.Features.Registration;

namespace WeCan.Infrastructure.Features.Registration.Cleanup;

/// <summary>
/// Deletes expired registration records in small batches on the dedicated cleanup role, which may delete only these
/// rows and read only their deadlines.
/// </summary>
/// <remarks>
/// <para>
/// Every deadline is compared with the database clock minus <see cref="RegistrationRetention.Grace"/>. Each batch is
/// its own short transaction that first tries a transaction-level advisory lock. A server that finds the lock taken
/// stops its pass instead of waiting, so only one server cleans at a time. The lock ends with each transaction and
/// can never be left behind on a pooled connection, and an interrupted pass loses nothing.
/// </para>
/// <para>
/// Deleting a draft also deletes its codes, tokens and consent decisions through the foreign keys. Codes of live
/// drafts are kept even after they expire, because resuming a draft finds it through its codes.
/// </para>
/// </remarks>
internal sealed class PostgresRegistrationCleanup(
    [FromKeyedServices(DependencyInjection.CleanupDatabase)] NpgsqlDataSource dataSource) : IRegistrationCleanup
{
    internal const string RunLock = "wecan:registration-cleanup";

    // One batch per statement. Table and column names are constants, never input.
    private static readonly string[] Batches =
    [
        Batch("pending_registrations", "id", "expires_at < statement_timestamp() - @grace"),
        Batch("registration_tokens", "id", "expires_at < statement_timestamp() - @grace"),
        Batch("verification_challenges", "id",
            "pending_registration_id IS NULL AND expires_at < statement_timestamp() - @grace"),
        Batch("verification_sends", "id", "sent_at < statement_timestamp() - @sends"),
        Batch("registration_idempotency", "key_verifier", "expires_at < statement_timestamp() - @grace"),
        Batch("user_security_events", "id", "created_at < statement_timestamp() - @events"),
        Batch("rate_limit_counters", "key_verifier", "window_end < statement_timestamp() - @grace"),
        Batch("external_sign_in_tickets", "id", "expires_at < statement_timestamp() - @grace"),
        Batch("registration_handoffs", "id", "expires_at < statement_timestamp() - @grace"),
        Batch("provider_link_offers", "id", "expires_at < statement_timestamp() - @grace"),
        Batch("deletion_cancellations", "id", "expires_at < statement_timestamp() - @grace"),
        Batch("reactivation_choices", "id", "expires_at < statement_timestamp() - @grace"),
        // An Apple token waits for its identity's sign-up for as long as a draft lives; then only linked ones stay.
        Batch("apple_refresh_tokens", "provider_key", """
            updated_at < statement_timestamp() - @unlinked AND NOT EXISTS (
                SELECT FROM wecan.user_logins l
                WHERE l.login_provider = 'Apple' AND l.provider_key = wecan.apple_refresh_tokens.provider_key)
            """),
        Batch("account_page_visits", "id", "expires_at < statement_timestamp() - @grace")
    ];

    public async Task<CleanupReport?> PurgeAsync(CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var removed = new int[Batches.Length];
        var ranAny = false;
        for (var index = 0; index < Batches.Length; index++)
        {
            for (var batch = 0; batch < RegistrationRetention.MaxBatchesPerRun; batch++)
            {
                if (await DeleteBatchAsync(connection, Batches[index], cancellationToken) is not { } count)
                {
                    // Another server holds the lock and continues the work.
                    return ranAny ? Report(removed) : null;
                }

                ranAny = true;
                removed[index] += count;
                if (count < RegistrationRetention.BatchSize)
                {
                    break;
                }
            }
        }

        return Report(removed);
    }

    private static CleanupReport Report(int[] removed) =>
        new(removed[0], removed[1], removed[2], removed[3], removed[4], removed[5], removed[6], removed[7],
            removed[8], removed[9], removed[10], removed[12], removed[11], removed[13]);

    private static string Batch(string table, string key, string expired) => $"""
        DELETE FROM wecan.{table} WHERE {key} IN (
            SELECT {key} FROM wecan.{table} WHERE {expired} LIMIT @batch)
        """;

    // Returns the number of rows removed, or null when another server holds the lock.
    private static async Task<int?> DeleteBatchAsync(NpgsqlConnection connection, string sql,
        CancellationToken cancellationToken)
    {
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using (var lockCommand = new NpgsqlCommand("SELECT pg_try_advisory_xact_lock(hashtextextended(@name, 0))",
                         connection, transaction))
        {
            lockCommand.Add("name", NpgsqlDbType.Text, RunLock);
            if (!(bool)(await lockCommand.ExecuteScalarAsync(cancellationToken))!)
            {
                return null;
            }
        }

        await using var command = new NpgsqlCommand(sql, connection, transaction);
        command.Add("grace", NpgsqlDbType.Interval, RegistrationRetention.Grace);
        command.Add("sends", NpgsqlDbType.Interval, RegistrationRetention.SendHistory);
        command.Add("events", NpgsqlDbType.Interval, RegistrationRetention.SecurityEvents);
        command.Add("unlinked", NpgsqlDbType.Interval, PendingRegistration.Lifetime + RegistrationRetention.Grace);
        command.Add("batch", NpgsqlDbType.Integer, RegistrationRetention.BatchSize);
        var removed = await command.ExecuteNonQueryAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return removed;
    }
}
