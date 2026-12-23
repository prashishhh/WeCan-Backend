using Npgsql;
using NpgsqlTypes;
using WeCan.Domain.Features.Registration;

namespace WeCan.Infrastructure.Features.Registration;

/// <summary>Statements shared by the registration stores.</summary>
internal static class RegistrationSql
{
    /// <summary>
    /// Truncates to the microsecond precision PostgreSQL stores, so stored interval checks hold exactly.
    /// </summary>
    public static DateTimeOffset Truncate(DateTimeOffset value) => value.AddTicks(-(value.UtcTicks % 10));

    /// <summary>Adds a typed parameter.</summary>
    public static void Add(this NpgsqlCommand command, string name, NpgsqlDbType type, object value) =>
        command.Parameters.Add(new NpgsqlParameter(name, type) { Value = value });

    /// <summary>
    /// Takes the transaction-scoped lock for a destination. Start, resend and verify all take it, so their quota
    /// checks and draft decisions for one address never interleave.
    /// </summary>
    public static async Task LockDestinationAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        byte[] destinationKey, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            "SELECT pg_advisory_xact_lock(hashtextextended(encode(@key, 'hex'), 0))", connection, transaction);
        command.Add("key", NpgsqlDbType.Bytea, destinationKey);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>
    /// Returns null when another code may be sent to the destination now, otherwise how long to wait. Call while
    /// holding the destination lock.
    /// </summary>
    public static async Task<TimeSpan?> SendQuotaWaitAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        byte[] destinationKey, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var previous = new List<DateTimeOffset>();
        await using var command = new NpgsqlCommand("""
            SELECT sent_at FROM wecan.verification_sends
            WHERE destination_key = @key AND sent_at > @since
            """, connection, transaction);
        command.Add("key", NpgsqlDbType.Bytea, destinationKey);
        command.Add("since", NpgsqlDbType.TimestampTz, now - SendQuota.Day);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            previous.Add(await reader.GetFieldValueAsync<DateTimeOffset>(0, cancellationToken));
        }

        return SendQuota.RetryAfter(previous, now);
    }
}
