using Npgsql;
using NpgsqlTypes;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Media;

/// <summary>What profile photos and covers share in the database.</summary>
internal static class MediaSql
{
    /// <summary>
    /// Takes a key off the list of files to delete, because a picture uses them now or because they are gone. Returns
    /// whether it was there.
    /// </summary>
    public static async Task<bool> TakeOutAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction,
        string storageKey, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("DELETE FROM wecan.media_removals WHERE storage_key = @key",
            connection, transaction);
        command.Add("key", NpgsqlDbType.Text, storageKey);
        return await command.ExecuteNonQueryAsync(cancellationToken) == 1;
    }
}
