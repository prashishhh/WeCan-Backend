using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Registration;
using WeCan.Application.RateLimiting;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.RateLimiting;

/// <summary>
/// Counts requests in one row per limit and partition with a single atomic statement on the dedicated limits role.
/// </summary>
/// <remarks>
/// Windows use the database clock, so servers with slightly different clocks still share one window. A finished
/// window restarts at the next request. The cleanup job removes finished windows.
/// </remarks>
internal sealed class PostgresSharedRateLimits(
    [FromKeyedServices(DependencyInjection.LimitsDatabase)] NpgsqlDataSource dataSource,
    IVerificationHasher hasher) : ISharedRateLimits
{
    public async Task<TimeSpan?> TryAcquireAsync(SharedLimit limit, string partition,
        CancellationToken cancellationToken) =>
        (await AcquireAsync(limit, partition, cancellationToken)).RetryAfter;

    public async Task<SharedLimitUsage> AcquireAsync(SharedLimit limit, string partition,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(limit);
        ArgumentException.ThrowIfNullOrEmpty(partition);
        if (limit.Permits < 1 || limit.Window <= TimeSpan.Zero || limit.Window > TimeSpan.FromDays(1))
        {
            throw new ArgumentOutOfRangeException(nameof(limit), "Use at least one permit and a window of up to a day.");
        }

        await using var command = dataSource.CreateCommand("""
            INSERT INTO wecan.rate_limit_counters AS c (key_verifier, window_start, window_end, hits)
            VALUES (@key, statement_timestamp(), statement_timestamp() + @window, 1)
            ON CONFLICT (key_verifier) DO UPDATE SET
                window_start = CASE WHEN c.window_end <= statement_timestamp() THEN excluded.window_start
                                    ELSE c.window_start END,
                window_end = CASE WHEN c.window_end <= statement_timestamp() THEN excluded.window_end
                                  ELSE c.window_end END,
                hits = CASE WHEN c.window_end <= statement_timestamp() THEN 1
                            ELSE least(c.hits, @permits) + 1 END
            RETURNING hits, window_end - statement_timestamp()
            """);
        command.Add("key", NpgsqlDbType.Bytea, hasher.RateLimitKey(limit.Name, partition));
        command.Add("window", NpgsqlDbType.Interval, limit.Window);
        command.Add("permits", NpgsqlDbType.Integer, limit.Permits);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        await reader.ReadAsync(cancellationToken);
        var hits = reader.GetInt32(0);
        var remaining = await reader.GetFieldValueAsync<TimeSpan>(1, cancellationToken);
        return new SharedLimitUsage(hits,
            hits <= limit.Permits ? null : remaining < TimeSpan.Zero ? TimeSpan.Zero : remaining);
    }

    public async Task ResetAsync(SharedLimit limit, string partition, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(limit);
        ArgumentException.ThrowIfNullOrEmpty(partition);

        // Ending the window makes the next request start a new one, exactly as when a window runs out.
        await using var command = dataSource.CreateCommand("""
            UPDATE wecan.rate_limit_counters
            SET window_end = greatest(statement_timestamp(), window_start + interval '1 microsecond')
            WHERE key_verifier = @key AND window_end > statement_timestamp()
            """);
        command.Add("key", NpgsqlDbType.Bytea, hasher.RateLimitKey(limit.Name, partition));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
