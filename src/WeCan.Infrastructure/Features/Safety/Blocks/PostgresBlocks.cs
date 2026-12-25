using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Safety.Blocks;
using WeCan.Application.Paging;
using WeCan.Infrastructure.Features.Profiles;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Safety.Blocks;

/// <summary>Blocks on the Safety role.</summary>
/// <remarks>
/// A change share-locks the caller's account row, then takes the lock of the two people through <c>wecan.lock_pair</c>.
/// Features that connect two people take the same lock before they check for a block.
/// </remarks>
internal sealed class PostgresBlocks(
    [FromKeyedServices(DependencyInjection.SafetyDatabase)] NpgsqlDataSource dataSource) : IBlocks
{
    public async Task<BlockChange> BlockAsync(Guid userId, Guid otherId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (!await DiscoveryAccountSql.LockAsync(connection, transaction, userId, cancellationToken))
        {
            return BlockChange.NotEligible;
        }

        await LockPairAsync(connection, transaction, userId, otherId, cancellationToken);
        // An account made before registration existed has no username and never appears in Discovery.
        await using var command = new NpgsqlCommand("""
            WITH person AS (
                SELECT id FROM wecan.users WHERE id = @other AND status <> 5 AND username IS NOT NULL
            ), added AS (
                INSERT INTO wecan.blocks (blocker_id, blocked_id, created_at) SELECT @user, id, @now FROM person
                ON CONFLICT (blocker_id, blocked_id) DO NOTHING
            )
            SELECT EXISTS (SELECT FROM person)
            """, connection, transaction);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("other", NpgsqlDbType.Uuid, otherId);
        command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(now));
        if (!(bool)(await command.ExecuteScalarAsync(cancellationToken))!)
        {
            return BlockChange.NotFound;
        }

        await transaction.CommitAsync(cancellationToken);
        return BlockChange.Done;
    }

    public async Task<BlockChange> UnblockAsync(Guid userId, Guid otherId, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (!await DiscoveryAccountSql.LockAsync(connection, transaction, userId, cancellationToken))
        {
            return BlockChange.NotEligible;
        }

        await LockPairAsync(connection, transaction, userId, otherId, cancellationToken);
        await using var command = new NpgsqlCommand(
            "DELETE FROM wecan.blocks WHERE blocker_id = @user AND blocked_id = @other", connection, transaction);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("other", NpgsqlDbType.Uuid, otherId);
        await command.ExecuteNonQueryAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return BlockChange.Done;
    }

    // The first row says that the caller may use Discovery, so an empty list and a refused caller differ. A deactivated
    // or suspended person stays on the list unchanged, because the list must not tell what happened to an account.
    public async Task<Page<BlockedPerson>?> ListAsync(Guid userId, PageRequest page,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        await using var command = dataSource.CreateCommand("""
            SELECT b.blocked_id, b.display_name, b.username, b.created_at
            FROM (SELECT WHERE wecan.can_use_discovery(@user)) eligible
            LEFT JOIN LATERAL (
                SELECT l.blocked_id, p.display_name, u.username, l.created_at
                FROM wecan.blocks l
                JOIN wecan.users u ON u.id = l.blocked_id AND u.status <> 5
                JOIN wecan.user_profiles p ON p.user_id = u.id
                WHERE l.blocker_id = @user
                  AND (@at::timestamptz IS NULL OR (l.created_at, l.blocked_id) < (@at, @id))
                ORDER BY l.created_at DESC, l.blocked_id DESC
                LIMIT @limit
            ) b ON true
            ORDER BY b.created_at DESC, b.blocked_id DESC
            """);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("at", NpgsqlDbType.TimestampTz, (object?)page.After?.At ?? DBNull.Value);
        command.Add("id", NpgsqlDbType.Uuid, (object?)page.After?.Id ?? DBNull.Value);
        command.Add("limit", NpgsqlDbType.Integer, page.Fetch);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return null;
        }

        var people = new List<BlockedPerson>();
        if (!await reader.IsDBNullAsync(0, cancellationToken))
        {
            do
            {
                people.Add(new BlockedPerson(reader.GetGuid(0), reader.GetString(1), reader.GetString(2),
                    await reader.GetFieldValueAsync<DateTimeOffset>(3, cancellationToken)));
            }
            while (await reader.ReadAsync(cancellationToken));
        }

        return page.ToPage(people, person => new PageCursor(person.BlockedAt, person.UserId));
    }

    private static async Task LockPairAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid one,
        Guid other, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("SELECT wecan.lock_pair(@one, @other)", connection, transaction);
        command.Add("one", NpgsqlDbType.Uuid, one);
        command.Add("other", NpgsqlDbType.Uuid, other);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
