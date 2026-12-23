using Npgsql;
using WeCan.Application.Failures;

namespace WeCan.Infrastructure.Failures;

/// <summary>
/// Classifies Npgsql and PostgreSQL failures, including those wrapped by Entity Framework Core.
/// </summary>
/// <remarks>
/// <para>
/// Only conditions that clear by themselves are reported as temporary: lost or refused connections, exhausted
/// resources, shutdowns, serialization failures, deadlocks, lock timeouts and statement timeouts. Everything else, such
/// as a permission, constraint or syntax error, is unexpected and points to a defect that a retry cannot fix.
/// </para>
/// <para>
/// The diagnostic code is the SQLSTATE, or a fixed word for driver failures. Messages are never read, because a
/// database message can quote a value from the failing row.
/// </para>
/// </remarks>
internal sealed class PostgresFailureClassifier : IFailureClassifier
{
    // SQLSTATE codes after which the transaction is rolled back and the same request may succeed later.
    private static readonly HashSet<string> Unavailable = new(StringComparer.Ordinal)
    {
        PostgresErrorCodes.SerializationFailure,
        PostgresErrorCodes.DeadlockDetected,
        PostgresErrorCodes.LockNotAvailable,
        PostgresErrorCodes.InsufficientResources,
        PostgresErrorCodes.DiskFull,
        PostgresErrorCodes.OutOfMemory,
        PostgresErrorCodes.TooManyConnections,
        PostgresErrorCodes.ConfigurationLimitExceeded,
        PostgresErrorCodes.AdminShutdown,
        PostgresErrorCodes.CrashShutdown,
        PostgresErrorCodes.CannotConnectNow
    };

    /// <inheritdoc />
    public FailureClassification? Classify(Exception failure)
    {
        ArgumentNullException.ThrowIfNull(failure);
        foreach (var candidate in Chain(failure))
        {
            switch (candidate)
            {
                case PostgresException postgres:
                    return Classify(postgres);
                case NpgsqlException { InnerException: TimeoutException }:
                    return new FailureClassification(FailureKind.TimedOut, "npgsql_timeout");
                case NpgsqlException { IsTransient: true }:
                    return new FailureClassification(FailureKind.Unavailable, "npgsql_connection");
                case NpgsqlException:
                    return new FailureClassification(FailureKind.Unexpected, "npgsql");
            }
        }

        return null;
    }

    private static FailureClassification Classify(PostgresException failure)
    {
        var state = failure.SqlState;
        if (state == PostgresErrorCodes.QueryCanceled)
        {
            // A statement timeout. A cancelled request is recognized by the API before classification.
            return new FailureClassification(FailureKind.TimedOut, state);
        }

        return new FailureClassification(
            Unavailable.Contains(state) || state.StartsWith("08", StringComparison.Ordinal)
                ? FailureKind.Unavailable : FailureKind.Unexpected,
            state);
    }

    // Walks wrapping exceptions, such as DbUpdateException or the execution strategy's InvalidOperationException,
    // outermost first, with a depth bound in case of a cycle.
    private static IEnumerable<Exception> Chain(Exception failure)
    {
        var pending = new Queue<Exception>([failure]);
        for (var seen = 0; pending.Count > 0 && seen < 16; seen++)
        {
            var current = pending.Dequeue();
            yield return current;
            if (current is AggregateException aggregate)
            {
                foreach (var inner in aggregate.InnerExceptions)
                {
                    pending.Enqueue(inner);
                }
            }
            else if (current.InnerException is { } inner)
            {
                pending.Enqueue(inner);
            }
        }
    }
}
