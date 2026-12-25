using Npgsql;
using NpgsqlTypes;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Profiles;

/// <summary>The check on the acting account that every change in Discovery starts with.</summary>
internal static class DiscoveryAccountSql
{
    /// <summary>
    /// Share-locks the account until the transaction ends and answers whether it may use Discovery, so the account
    /// cannot stop being active between the check and the write.
    /// </summary>
    public static async Task<bool> LockAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid userId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("SELECT wecan.lock_discovery_account(@user)", connection,
            transaction);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        return (bool)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    /// <summary>Lets the actions of one person that count towards a limit or a rule take turns.</summary>
    public static async Task TakeTurnAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, string purpose,
        Guid userId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            "SELECT pg_advisory_xact_lock(hashtextextended(@purpose || ':' || @user::text, 0))", connection,
            transaction);
        command.Add("purpose", NpgsqlDbType.Text, purpose);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>
    /// Keeps the account of somebody who will be told something from changing. It comes before the lock on
    /// the record both have to do with.
    /// </summary>
    public static async Task HoldAccountAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid userId,
        CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("SELECT wecan.hold_account(@user)", connection, transaction);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>
    /// Lets everything between two people take turns: a request, an answer and a block never overlap. Afterwards the
    /// other account does not change either.
    /// </summary>
    public static async Task LockPairAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid userId,
        Guid otherId, CancellationToken cancellationToken)
    {
        await HoldAccountAsync(connection, transaction, otherId, cancellationToken);
        await using var command = new NpgsqlCommand("SELECT wecan.lock_pair(@one, @other)", connection, transaction);
        command.Add("one", NpgsqlDbType.Uuid, userId);
        command.Add("other", NpgsqlDbType.Uuid, otherId);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>
    /// Whether the person appears to others. Their profile cannot be hidden until the transaction ends.
    /// </summary>
    public static async Task<bool> LockVisibilityAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid userId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("SELECT wecan.lock_visibility(@user)", connection, transaction);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        return (bool)(await command.ExecuteScalarAsync(cancellationToken))!;
    }
}
