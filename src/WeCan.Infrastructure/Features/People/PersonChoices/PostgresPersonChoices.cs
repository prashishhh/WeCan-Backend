using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.People.PersonChoices;
using WeCan.Domain.Features.Connections;
using WeCan.Domain.Features.Notifications;
using WeCan.Domain.Features.People;
using WeCan.Infrastructure.Features.Connections.Connections;
using WeCan.Infrastructure.Features.Notifications;
using WeCan.Infrastructure.Features.Profiles;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.People.PersonChoices;

/// <summary>Choices about cards, on the role that keeps connections.</summary>
/// <remarks>Locks are taken in the order of <see cref="PostgresConnections"/>: the account, then the pair.</remarks>
internal sealed class PostgresPersonChoices(
    [FromKeyedServices(DependencyInjection.ConnectionsDatabase)] NpgsqlDataSource dataSource) : IPersonChoices
{
    /// <summary>What stands between two people when one of them chooses.</summary>
    private sealed record PairFacts(bool MayInteract, bool CanDiscover, bool CallerVisible, bool IsWanted, OpenRow? Open);

    private sealed record OpenRow(Guid Id, ConnectionStatus Status, Guid RequesterId, DateTimeOffset ExpiresAt);

    public async Task<ChoiceSaving> ChooseAsync(Guid userId, Guid otherId, PersonChoice choice, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        now = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (!await DiscoveryAccountSql.LockAsync(connection, transaction, userId, cancellationToken))
        {
            return new ChoiceSaving.NotEligible();
        }

        await ConnectionSql.LockPairAsync(connection, transaction, userId, otherId, cancellationToken);
        var facts = await ReadPairAsync(connection, transaction, userId, otherId, now, cancellationToken);
        if (Refusal(facts, userId, choice, now) is { } refusal)
        {
            return refusal;
        }

        if (choice is PersonChoice.Connect && facts.IsWanted)
        {
            var connected = await ConnectAsync(connection, transaction, userId, otherId, facts.Open, now,
                cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return connected;
        }

        await using (var command = new NpgsqlCommand("""
            INSERT INTO wecan.people_choices (user_id, other_id, wants_contact, created_at, expires_at)
            VALUES (@user, @other, @wants, @now, @expires)
            ON CONFLICT (user_id, other_id) DO UPDATE
            SET wants_contact = excluded.wants_contact, created_at = excluded.created_at,
                expires_at = excluded.expires_at
            """, connection, transaction))
        {
            command.Add("user", NpgsqlDbType.Uuid, userId);
            command.Add("other", NpgsqlDbType.Uuid, otherId);
            command.Add("wants", NpgsqlDbType.Boolean, choice is PersonChoice.Connect);
            command.Add("now", NpgsqlDbType.TimestampTz, now);
            command.Add("expires", NpgsqlDbType.TimestampTz, now + PersonChoiceRules.Lifetime(choice));
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return new ChoiceSaving.Saved();
    }

    public async Task<bool> UndoAsync(Guid userId, Guid otherId, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (!await DiscoveryAccountSql.LockAsync(connection, transaction, userId, cancellationToken))
        {
            return false;
        }

        await ConnectionSql.LockPairAsync(connection, transaction, userId, otherId, cancellationToken);
        await using (var command = new NpgsqlCommand(
            "DELETE FROM wecan.people_choices WHERE user_id = @user AND other_id = @other", connection, transaction))
        {
            command.Add("user", NpgsqlDbType.Uuid, userId);
            command.Add("other", NpgsqlDbType.Uuid, otherId);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task<int> CleanUpAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command =
            dataSource.CreateCommand("DELETE FROM wecan.people_choices WHERE expires_at <= @now");
        command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(now));
        return await command.ExecuteNonQueryAsync(cancellationToken);
    }

    // A person who cannot be seen gives one answer, checked first, so nothing else hints at the reason. Whether the other
    // one chose the caller is in no refusal.
    private static ChoiceSaving? Refusal(PairFacts facts, Guid userId, PersonChoice choice, DateTimeOffset now)
    {
        if (!facts.MayInteract)
        {
            return new ChoiceSaving.NotFound();
        }

        if (facts.Open is { Status: ConnectionStatus.Accepted } connected)
        {
            return new ChoiceSaving.AlreadyConnected(connected.Id);
        }

        if (choice is PersonChoice.Connect)
        {
            if (facts.Open is { } open && open.ExpiresAt > now)
            {
                return new ChoiceSaving.RequestWaiting(open.Id, open.RequesterId == userId);
            }

            if (!facts.CallerVisible)
            {
                return new ChoiceSaving.CallerHidden();
            }
        }

        return facts.CanDiscover ? null : new ChoiceSaving.NotFound();
    }

    private static async Task<PairFacts> ReadPairAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid userId, Guid otherId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT wecan.may_interact(@user, @other), wecan.can_discover(@user, @other),
                   EXISTS (SELECT FROM wecan.discovery_profiles WHERE user_id = @user AND visible_since IS NOT NULL),
                   EXISTS (SELECT FROM wecan.people_choices
                           WHERE user_id = @other AND other_id = @user AND wants_contact AND expires_at > @now),
                   o.id, o.status, o.requester_id, o.expires_at
            FROM (SELECT) one
            LEFT JOIN wecan.connections o
              ON o.low_id = least(@user, @other) AND o.high_id = greatest(@user, @other) AND o.status <= 2
            """, connection, transaction);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("other", NpgsqlDbType.Uuid, otherId);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        await reader.ReadAsync(cancellationToken);
        return new PairFacts(reader.GetBoolean(0), reader.GetBoolean(1), reader.GetBoolean(2), reader.GetBoolean(3),
            await reader.IsDBNullAsync(4, cancellationToken)
                ? null
                : new OpenRow(reader.GetGuid(4), (ConnectionStatus)reader.GetInt16(5), reader.GetGuid(6),
                    await reader.GetFieldValueAsync<DateTimeOffset>(7, cancellationToken)));
    }

    // The one who chose first stands as the requester, because the connection answers their wish.
    private static async Task<ChoiceSaving.Connected> ConnectAsync(NpgsqlConnection connection,
        NpgsqlTransaction transaction, Guid userId, Guid otherId, OpenRow? expired, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        // The cleanup may be late, and an expired request must not stand in the way.
        if (expired is not null)
        {
            await ConnectionSql.SetStatusAsync(connection, transaction, expired.Id, ConnectionStatus.Expired, now,
                cancellationToken);
            await Outbox.WithdrawAsync(connection, transaction, NotificationKind.ConnectionRequested,
                expired.RequesterId == userId ? otherId : userId, expired.Id, now, cancellationToken);
        }

        var id = Guid.CreateVersion7();
        await using (var command = new NpgsqlCommand("""
            INSERT INTO wecan.connections (id, low_id, high_id, requester_id, status, created_at, expires_at, accepted_at,
                                           is_match)
            VALUES (@id, least(@user, @other), greatest(@user, @other), @other, @status, @now, @expires, @now, true)
            """, connection, transaction))
        {
            command.Add("id", NpgsqlDbType.Uuid, id);
            command.Add("user", NpgsqlDbType.Uuid, userId);
            command.Add("other", NpgsqlDbType.Uuid, otherId);
            command.Add("status", NpgsqlDbType.Smallint, (short)ConnectionStatus.Accepted);
            command.Add("now", NpgsqlDbType.TimestampTz, now);
            command.Add("expires", NpgsqlDbType.TimestampTz, now + ConnectionRules.Lifetime);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await ConnectionSql.ForgetChoicesAsync(connection, transaction, userId, otherId, cancellationToken);
        var chat = await ConnectionSql.OpenChatAsync(connection, transaction, userId, otherId, id, now,
            cancellationToken);
        await Outbox.AddAsync(connection, transaction, NotificationKind.ConnectionMatched, otherId, userId, id, now,
            cancellationToken);
        return new ChoiceSaving.Connected(id, chat);
    }
}
