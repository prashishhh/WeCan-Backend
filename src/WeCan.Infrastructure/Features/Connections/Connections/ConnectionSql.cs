using Npgsql;
using NpgsqlTypes;
using WeCan.Domain.Features.Chat;
using WeCan.Domain.Features.Connections;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Connections.Connections;

/// <summary>The steps that a request and a choice about a card share. Each runs in the caller's transaction.</summary>
internal static class ConnectionSql
{
    /// <summary>Waits for everything else that happens between the two people.</summary>
    public static async Task LockPairAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid one,
        Guid other, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("SELECT wecan.lock_pair(@one, @other)", connection, transaction);
        command.Add("one", NpgsqlDbType.Uuid, one);
        command.Add("other", NpgsqlDbType.Uuid, other);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>Accepts or closes a request, or ends a connection.</summary>
    public static async Task SetStatusAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid id,
        ConnectionStatus status, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(status is ConnectionStatus.Accepted
            ? "UPDATE wecan.connections SET status = @status, accepted_at = greatest(@now, created_at) WHERE id = @id"
            : "UPDATE wecan.connections SET status = @status, closed_at = greatest(@now, created_at) WHERE id = @id",
            connection, transaction);
        command.Add("status", NpgsqlDbType.Smallint, (short)status);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        command.Add("id", NpgsqlDbType.Uuid, id);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>
    /// Opens the chat of a connection. Both agreed to be in contact, so it opens in the same transaction and never without
    /// the connection.
    /// </summary>
    public static async Task<Guid> OpenChatAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid userId, Guid otherId, Guid connectionId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            "SELECT wecan.open_private_chat(@one, @other, @kind, @id, @now, NULL)", connection, transaction);
        command.Add("one", NpgsqlDbType.Uuid, userId);
        command.Add("other", NpgsqlDbType.Uuid, otherId);
        command.Add("kind", NpgsqlDbType.Smallint, (short)ChatLinkKind.Connection);
        command.Add("id", NpgsqlDbType.Uuid, connectionId);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        return (Guid)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    /// <summary>Removes what two people chose about each other's cards.</summary>
    public static async Task ForgetChoicesAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid one,
        Guid other, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            DELETE FROM wecan.people_choices
            WHERE (user_id = @one AND other_id = @other) OR (user_id = @other AND other_id = @one)
            """, connection, transaction);
        command.Add("one", NpgsqlDbType.Uuid, one);
        command.Add("other", NpgsqlDbType.Uuid, other);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
