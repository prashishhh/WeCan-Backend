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
}
