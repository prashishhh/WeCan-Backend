using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Discovery.SavedItems;
using WeCan.Application.Paging;
using WeCan.Domain.Features.Discovery;
using WeCan.Infrastructure.Features.Profiles;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Discovery.SavedItems;

/// <summary>Saved items on the Discovery role.</summary>
internal sealed class PostgresSavedItems(
    [FromKeyedServices(DependencyInjection.DiscoveryDatabase)] NpgsqlDataSource dataSource) : ISavedItems
{
    public async Task<SavedItemChange> SaveAsync(Guid userId, SavedItemType type, Guid itemId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (!await DiscoveryAccountSql.LockAsync(connection, transaction, userId, cancellationToken))
        {
            return SavedItemChange.NotEligible;
        }

        // Saves of one person take turns, so several at once cannot pass the limit.
        await using (var turn = new NpgsqlCommand(
            "SELECT pg_advisory_xact_lock(hashtextextended('saved:' || @user::text, 0))", connection, transaction))
        {
            turn.Add("user", NpgsqlDbType.Uuid, userId);
            await turn.ExecuteNonQueryAsync(cancellationToken);
        }

        await using var command = new NpgsqlCommand("""
            WITH known AS (
                SELECT FROM wecan.saved_items WHERE user_id = @user AND item_type = @type AND item_id = @item
            ), added AS (
                INSERT INTO wecan.saved_items (id, user_id, item_type, item_id, created_at)
                SELECT @id, @user, @type, @item, @now
                WHERE NOT EXISTS (SELECT FROM known)
                  AND (SELECT count(*) FROM wecan.saved_items WHERE user_id = @user) < @max
                RETURNING id
            )
            SELECT EXISTS (SELECT FROM known) OR EXISTS (SELECT FROM added)
            """, connection, transaction);
        command.Add("id", NpgsqlDbType.Uuid, Guid.CreateVersion7());
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("type", NpgsqlDbType.Smallint, (short)type);
        command.Add("item", NpgsqlDbType.Uuid, itemId);
        command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(now));
        command.Add("max", NpgsqlDbType.Integer, SavedItemRules.MaxPerPerson);
        if (!(bool)(await command.ExecuteScalarAsync(cancellationToken))!)
        {
            return SavedItemChange.Full;
        }

        await transaction.CommitAsync(cancellationToken);
        return SavedItemChange.Done;
    }

    public async Task<SavedItemChange> RemoveAsync(Guid userId, SavedItemType type, Guid itemId,
        CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (!await DiscoveryAccountSql.LockAsync(connection, transaction, userId, cancellationToken))
        {
            return SavedItemChange.NotEligible;
        }

        await using var command = new NpgsqlCommand(
            "DELETE FROM wecan.saved_items WHERE user_id = @user AND item_type = @type AND item_id = @item", connection,
            transaction);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("type", NpgsqlDbType.Smallint, (short)type);
        command.Add("item", NpgsqlDbType.Uuid, itemId);
        await command.ExecuteNonQueryAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return SavedItemChange.Done;
    }

    public async Task<bool> HasAsync(Guid userId, SavedItemType type, Guid itemId,
        CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand("""
            SELECT EXISTS (
                SELECT FROM wecan.saved_items WHERE user_id = @user AND item_type = @type AND item_id = @item)
            """);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("type", NpgsqlDbType.Smallint, (short)type);
        command.Add("item", NpgsqlDbType.Uuid, itemId);
        return (bool)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    // The first row says that the account may use Discovery, so an empty list and a refused account differ.
    public async Task<Page<SavedItem>?> ListAsync(Guid userId, IReadOnlyCollection<SavedItemType> types,
        PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(types);
        ArgumentNullException.ThrowIfNull(page);
        await using var command = dataSource.CreateCommand("""
            SELECT s.id, s.item_type, s.item_id, s.created_at
            FROM (SELECT WHERE wecan.can_use_discovery(@user)) eligible
            LEFT JOIN LATERAL (
                SELECT i.id, i.item_type, i.item_id, i.created_at FROM wecan.saved_items i
                WHERE i.user_id = @user AND i.item_type = ANY(@types)
                  AND (@at::timestamptz IS NULL OR (i.created_at, i.id) < (@at, @after))
                ORDER BY i.created_at DESC, i.id DESC
                LIMIT @limit
            ) s ON true
            ORDER BY s.created_at DESC, s.id DESC
            """);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("types", NpgsqlDbType.Array | NpgsqlDbType.Smallint, types.Select(type => (short)type).ToArray());
        command.Add("at", NpgsqlDbType.TimestampTz, (object?)page.After?.At ?? DBNull.Value);
        command.Add("after", NpgsqlDbType.Uuid, (object?)page.After?.Id ?? DBNull.Value);
        command.Add("limit", NpgsqlDbType.Integer, page.Fetch);
        List<SavedItem>? items = null;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            items ??= [];
            if (!await reader.IsDBNullAsync(0, cancellationToken))
            {
                items.Add(new SavedItem(reader.GetGuid(0), (SavedItemType)reader.GetInt16(1), reader.GetGuid(2),
                    await reader.GetFieldValueAsync<DateTimeOffset>(3, cancellationToken)));
            }
        }

        return items is null ? null : page.ToPage(items, item => new PageCursor(item.SavedAt, item.Id));
    }
}
