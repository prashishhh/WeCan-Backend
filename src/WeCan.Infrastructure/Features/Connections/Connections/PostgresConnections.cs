using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Connections.Connections;
using WeCan.Application.Features.Media.Storage;
using WeCan.Application.Paging;
using WeCan.Domain.Features.Chat;
using WeCan.Domain.Features.Connections;
using WeCan.Domain.Features.Notifications;
using WeCan.Infrastructure.Features.Media;
using WeCan.Infrastructure.Features.Notifications;
using WeCan.Infrastructure.Features.Profiles;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Connections.Connections;

/// <summary>Requests and connections on their own role.</summary>
/// <remarks>
/// Locks are always taken in the same order: the caller's account, the caller's own turn, then the pair. A block takes
/// the account and the pair in that order too.
/// </remarks>
internal sealed class PostgresConnections(
    [FromKeyedServices(DependencyInjection.ConnectionsDatabase)] NpgsqlDataSource dataSource, IPhotoStorage storage)
    : IConnections
{
    public async Task<RequestSending> SendAsync(Guid userId, Guid otherId, Introduction? introduction,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        now = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (!await DiscoveryAccountSql.LockAsync(connection, transaction, userId, cancellationToken))
        {
            return new RequestSending.NotEligible();
        }

        // The requests of one person take turns, so several at once cannot pass the limits.
        await using (var turn = new NpgsqlCommand(
            "SELECT pg_advisory_xact_lock(hashtextextended('requests:' || @user::text, 0))", connection, transaction))
        {
            turn.Add("user", NpgsqlDbType.Uuid, userId);
            await turn.ExecuteNonQueryAsync(cancellationToken);
        }

        await LockPairAsync(connection, transaction, userId, otherId, cancellationToken);
        var facts = await ReadPairAsync(connection, transaction, userId, otherId, cancellationToken);
        if (Refusal(facts, userId, now) is { } refusal)
        {
            return refusal;
        }

        if (await LimitEndsAsync(connection, transaction, userId, otherId, now, cancellationToken) is { } ends)
        {
            return new RequestSending.LimitReached(ends - now);
        }

        // The cleanup may be late, and an expired request must not stand in the way of a new one.
        if (facts.Open is { } expired)
        {
            await SetStatusAsync(connection, transaction, expired.Id, ConnectionStatus.Expired, now, cancellationToken);
            await Outbox.WithdrawAsync(connection, transaction, NotificationKind.ConnectionRequested,
                expired.RequesterId == userId ? otherId : userId, expired.Id, now, cancellationToken);
        }

        var id = Guid.CreateVersion7();
        var expiresAt = now + ConnectionRules.Lifetime;
        await using (var command = new NpgsqlCommand("""
            INSERT INTO wecan.connections (id, low_id, high_id, requester_id, introduction, created_at, expires_at)
            VALUES (@id, least(@user, @other), greatest(@user, @other), @user, @introduction, @now, @expires)
            """, connection, transaction))
        {
            command.Add("id", NpgsqlDbType.Uuid, id);
            command.Add("user", NpgsqlDbType.Uuid, userId);
            command.Add("other", NpgsqlDbType.Uuid, otherId);
            command.Add("introduction", NpgsqlDbType.Text, (object?)introduction?.Value ?? DBNull.Value);
            command.Add("now", NpgsqlDbType.TimestampTz, now);
            command.Add("expires", NpgsqlDbType.TimestampTz, expiresAt);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await Outbox.AddAsync(connection, transaction, NotificationKind.ConnectionRequested, otherId, userId, id, now,
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new RequestSending.Sent(id, expiresAt);
    }

    public async Task<RequestAnswer> CloseAsync(Guid userId, Guid requestId, RequestAction action, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        now = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (!await DiscoveryAccountSql.LockAsync(connection, transaction, userId, cancellationToken))
        {
            return new RequestAnswer(RequestClosing.NotEligible);
        }

        // Only the sender cancels, and only the person who was asked answers.
        if (await LockRowAsync(connection, transaction, userId, requestId, cancellationToken) is not { } row
            || row.RequesterId == userId != (action is RequestAction.Cancel))
        {
            return new RequestAnswer(RequestClosing.NotFound);
        }

        var wanted = action switch
        {
            RequestAction.Accept => ConnectionStatus.Accepted,
            RequestAction.Decline => ConnectionStatus.Declined,
            RequestAction.Cancel => ConnectionStatus.Cancelled,
            _ => throw new ArgumentOutOfRangeException(nameof(action), action, "Unknown request action.")
        };
        if (row.Status == wanted)
        {
            return new RequestAnswer(RequestClosing.Done, action is RequestAction.Accept
                ? await ReadChatAsync(connection, transaction, requestId, cancellationToken)
                : null);
        }

        if (row.Status is not ConnectionStatus.Pending || row.ExpiresAt <= now)
        {
            return new RequestAnswer(RequestClosing.Closed);
        }

        // A sender who is suspended or leaving cannot be connected with, but their request can still be declined.
        if (action is RequestAction.Accept && !row.MayInteract)
        {
            return new RequestAnswer(RequestClosing.NotFound);
        }

        await SetStatusAsync(connection, transaction, requestId, wanted, now, cancellationToken);
        await Outbox.WithdrawAsync(connection, transaction, NotificationKind.ConnectionRequested,
            action is RequestAction.Cancel ? row.OtherId : userId, requestId, now, cancellationToken);
        Guid? chat = null;
        if (action is RequestAction.Accept)
        {
            chat = await OpenChatAsync(connection, transaction, userId, row.OtherId, requestId, now,
                cancellationToken);
            await Outbox.AddAsync(connection, transaction, NotificationKind.ConnectionAccepted, row.OtherId, userId,
                requestId, now, cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return new RequestAnswer(RequestClosing.Done, chat);
    }

    public async Task<RequestClosing> RemoveAsync(Guid userId, Guid connectionId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        now = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (!await DiscoveryAccountSql.LockAsync(connection, transaction, userId, cancellationToken))
        {
            return RequestClosing.NotEligible;
        }

        if (await LockRowAsync(connection, transaction, userId, connectionId, cancellationToken) is not
            { Status: ConnectionStatus.Accepted or ConnectionStatus.Removed } row)
        {
            return RequestClosing.NotFound;
        }

        if (row.Status is ConnectionStatus.Accepted)
        {
            await SetStatusAsync(connection, transaction, connectionId, ConnectionStatus.Removed, now,
                cancellationToken);
            await using (var command = new NpgsqlCommand("SELECT wecan.end_chat_link(@kind, @id, @now)", connection,
                transaction))
            {
                command.Add("kind", NpgsqlDbType.Smallint, (short)ChatLinkKind.Connection);
                command.Add("id", NpgsqlDbType.Uuid, connectionId);
                command.Add("now", NpgsqlDbType.TimestampTz, now);
                await command.ExecuteNonQueryAsync(cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
        }

        return RequestClosing.Done;
    }

    public async Task<Page<WaitingRequest>?> ListRequestsAsync(Guid userId, RequestDirection direction,
        PageRequest page, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        await using var command = ListCommand("c.created_at", """
            c.status = 1 AND c.expires_at > @now AND (c.requester_id = @user) = @sent
            """, userId, page);
        command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(now));
        command.Add("sent", NpgsqlDbType.Boolean, direction is RequestDirection.Sent);
        List<WaitingRequest>? items = null;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            items ??= [];
            if (!await reader.IsDBNullAsync(0, cancellationToken))
            {
                items.Add(new WaitingRequest(reader.GetGuid(0), Person(reader),
                    await reader.IsDBNullAsync(5, cancellationToken) ? null : reader.GetString(5),
                    await reader.GetFieldValueAsync<DateTimeOffset>(4, cancellationToken),
                    await reader.GetFieldValueAsync<DateTimeOffset>(6, cancellationToken)));
            }
        }

        return items is null ? null : page.ToPage(items, item => new PageCursor(item.SentAt, item.Id));
    }

    public async Task<Page<ConnectedPerson>?> ListAsync(Guid userId, PageRequest page,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        await using var command = ListCommand("c.accepted_at", "c.status = 2", userId, page);
        List<ConnectedPerson>? items = null;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            items ??= [];
            if (!await reader.IsDBNullAsync(0, cancellationToken))
            {
                items.Add(new ConnectedPerson(reader.GetGuid(0), Person(reader), reader.GetGuid(7),
                    await reader.GetFieldValueAsync<DateTimeOffset>(4, cancellationToken)));
            }
        }

        return items is null ? null : page.ToPage(items, item => new PageCursor(item.ConnectedAt, item.Id));
    }

    public async Task<int> CleanUpAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        now = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using var command = new NpgsqlCommand("""
            WITH expired AS (
                UPDATE wecan.connections SET status = 5, closed_at = greatest(@now, created_at)
                WHERE status = 1 AND expires_at <= @now
                RETURNING id, low_id, high_id, requester_id
            ), withdrawn AS (
                INSERT INTO wecan.outbox_events (kind, recipient_id, subject_id, is_withdrawal, created_at)
                SELECT 1, CASE requester_id WHEN low_id THEN high_id ELSE low_id END, id, true, @now FROM expired
            ), emptied AS (
                UPDATE wecan.connections SET introduction = NULL
                WHERE status = 3 AND closed_at <= @before AND introduction IS NOT NULL
                RETURNING id
            ), removed AS (
                DELETE FROM wecan.connections WHERE status IN (4, 5, 6) AND closed_at <= @before
                RETURNING id
            )
            SELECT ((SELECT count(*) FROM expired) + (SELECT count(*) FROM emptied)
                    + (SELECT count(*) FROM removed))::int
            """, connection, transaction);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        command.Add("before", NpgsqlDbType.TimestampTz, now - ConnectionRules.KeptAfterClosing);
        var changed = (int)(await command.ExecuteScalarAsync(cancellationToken))!;
        await transaction.CommitAsync(cancellationToken);
        return changed;
    }

    /// <summary>What decides whether one person may ask another.</summary>
    private sealed record PairFacts(bool MayInteract, bool CanDiscover, bool CallerVisible, int Declines,
        DateTimeOffset? LastDecline, OpenRow? Open);

    private sealed record OpenRow(Guid Id, ConnectionStatus Status, Guid RequesterId, DateTimeOffset ExpiresAt);

    /// <summary>A locked row, with the other person of the pair.</summary>
    private sealed record LockedRow(Guid OtherId, Guid RequesterId, ConnectionStatus Status, DateTimeOffset ExpiresAt,
        bool MayInteract);

    // A person who cannot be asked gives one answer, checked first, so nothing else hints at the reason.
    private static RequestSending? Refusal(PairFacts facts, Guid userId, DateTimeOffset now)
    {
        if (!facts.MayInteract)
        {
            return new RequestSending.NotFound();
        }

        if (facts.Open is { Status: ConnectionStatus.Accepted } connected)
        {
            return new RequestSending.AlreadyConnected(connected.Id);
        }

        if (facts.Open is { } open && open.ExpiresAt > now)
        {
            return new RequestSending.AlreadyWaiting(open.Id,
                open.RequesterId == userId ? RequestDirection.Sent : RequestDirection.Received);
        }

        if (!facts.CallerVisible)
        {
            return new RequestSending.CallerHidden();
        }

        if (!facts.CanDiscover || facts.Declines >= ConnectionRules.FinalDeclines)
        {
            return new RequestSending.NotFound();
        }

        return facts.LastDecline + ConnectionRules.AskAgainAfter > now ? new RequestSending.TooSoon() : null;
    }

    private static async Task<PairFacts> ReadPairAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid userId, Guid otherId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT wecan.may_interact(@user, @other), wecan.can_discover(@user, @other),
                   EXISTS (SELECT FROM wecan.discovery_profiles WHERE user_id = @user AND visible_since IS NOT NULL),
                   declined.total, declined.last, o.id, o.status, o.requester_id, o.expires_at
            FROM (SELECT count(*)::int AS total, max(closed_at) AS last FROM wecan.connections
                  WHERE low_id = least(@user, @other) AND high_id = greatest(@user, @other) AND status = 3
                    AND requester_id = @user) declined
            LEFT JOIN wecan.connections o
              ON o.low_id = least(@user, @other) AND o.high_id = greatest(@user, @other) AND o.status <= 2
            """, connection, transaction);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("other", NpgsqlDbType.Uuid, otherId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        await reader.ReadAsync(cancellationToken);
        return new PairFacts(reader.GetBoolean(0), reader.GetBoolean(1), reader.GetBoolean(2), reader.GetInt32(3),
            await reader.IsDBNullAsync(4, cancellationToken)
                ? null
                : await reader.GetFieldValueAsync<DateTimeOffset>(4, cancellationToken),
            await reader.IsDBNullAsync(5, cancellationToken)
                ? null
                : new OpenRow(reader.GetGuid(5), (ConnectionStatus)reader.GetInt16(6), reader.GetGuid(7),
                    await reader.GetFieldValueAsync<DateTimeOffset>(8, cancellationToken)));
    }

    // A limit is reached while its last allowed request is younger than the window, and ends when that one leaves it.
    private static async Task<DateTimeOffset?> LimitEndsAsync(NpgsqlConnection connection,
        NpgsqlTransaction transaction, Guid userId, Guid otherId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            WITH recent AS (
                SELECT created_at, low_id = least(@user, @other) AND high_id = greatest(@user, @other) AS same_person
                FROM wecan.connections WHERE requester_id = @user AND created_at > @now - @window
            )
            SELECT max(created_at) + @window FROM (
                (SELECT created_at FROM recent ORDER BY created_at DESC OFFSET @before LIMIT 1)
                UNION ALL
                (SELECT created_at FROM recent WHERE same_person ORDER BY created_at DESC OFFSET @before_same LIMIT 1)
            ) reached
            """, connection, transaction);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("other", NpgsqlDbType.Uuid, otherId);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        command.Add("window", NpgsqlDbType.Interval, ConnectionRules.Window);
        command.Add("before", NpgsqlDbType.Integer, ConnectionRules.PerWindow - 1);
        command.Add("before_same", NpgsqlDbType.Integer, ConnectionRules.PerPersonAndWindow - 1);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        await reader.ReadAsync(cancellationToken);
        return await reader.IsDBNullAsync(0, cancellationToken)
            ? null
            : await reader.GetFieldValueAsync<DateTimeOffset>(0, cancellationToken);
    }

    // The pair has to be known before it can be locked, and the row is read again under the lock.
    private static async Task<LockedRow?> LockRowAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid userId, Guid id, CancellationToken cancellationToken)
    {
        Guid otherId;
        await using (var find = new NpgsqlCommand("""
            SELECT CASE @user WHEN low_id THEN high_id ELSE low_id END FROM wecan.connections
            WHERE id = @id AND @user IN (low_id, high_id)
            """, connection, transaction))
        {
            find.Add("user", NpgsqlDbType.Uuid, userId);
            find.Add("id", NpgsqlDbType.Uuid, id);
            if (await find.ExecuteScalarAsync(cancellationToken) is not Guid found)
            {
                return null;
            }

            otherId = found;
        }

        await LockPairAsync(connection, transaction, userId, otherId, cancellationToken);
        await using var command = new NpgsqlCommand("""
            SELECT requester_id, status, expires_at, wecan.may_interact(@user, @other)
            FROM wecan.connections WHERE id = @id FOR UPDATE
            """, connection, transaction);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("other", NpgsqlDbType.Uuid, otherId);
        command.Add("id", NpgsqlDbType.Uuid, id);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new LockedRow(otherId, reader.GetGuid(0), (ConnectionStatus)reader.GetInt16(1),
                await reader.GetFieldValueAsync<DateTimeOffset>(2, cancellationToken), reader.GetBoolean(3))
            : null;
    }

    private static async Task SetStatusAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid id,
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

    // Both accepted to be in contact, so the chat opens in the same transaction and never without the connection.
    private static async Task<Guid> OpenChatAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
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

    private static async Task<Guid> ReadChatAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid connectionId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            "SELECT conversation_id FROM wecan.conversation_links WHERE kind = 1 AND source_id = @id", connection,
            transaction);
        command.Add("id", NpgsqlDbType.Uuid, connectionId);
        return (Guid)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    private static async Task LockPairAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid one,
        Guid other, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("SELECT wecan.lock_pair(@one, @other)", connection, transaction);
        command.Add("one", NpgsqlDbType.Uuid, one);
        command.Add("other", NpgsqlDbType.Uuid, other);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    // The first row says that the account may use Discovery, so an empty list and a refused account differ. A person who
    // is suspended, deactivated or leaving is left out before paging, and returns when their account does.
    private NpgsqlCommand ListCommand(string time, string condition, Guid userId, PageRequest page)
    {
        var command = dataSource.CreateCommand($"""
            SELECT f.id, f.other_id, n.display_name, u.username, f.at, f.introduction, f.expires_at,
                   l.conversation_id, s.storage_key
            FROM (SELECT WHERE wecan.can_use_discovery(@user)) eligible
            LEFT JOIN LATERAL (
                SELECT c.id, o.id AS other_id, {time} AS at, c.introduction, c.expires_at
                FROM wecan.connections c
                CROSS JOIN LATERAL (SELECT CASE @user WHEN c.low_id THEN c.high_id ELSE c.low_id END AS id) o
                WHERE @user IN (c.low_id, c.high_id) AND {condition}
                  AND (@at::timestamptz IS NULL OR ({time}, c.id) < (@at, @after))
                  AND wecan.may_interact(@user, o.id)
                ORDER BY {time} DESC, c.id DESC
                LIMIT @limit
            ) f ON true
            LEFT JOIN wecan.users u ON u.id = f.other_id
            LEFT JOIN wecan.user_profiles n ON n.user_id = f.other_id
            LEFT JOIN wecan.conversation_links l ON l.kind = 1 AND l.source_id = f.id
            LEFT JOIN LATERAL ({ShownPhoto.MainOf("f.other_id")}) s ON true
            ORDER BY f.at DESC, f.id DESC
            """);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("at", NpgsqlDbType.TimestampTz, (object?)page.After?.At ?? DBNull.Value);
        command.Add("after", NpgsqlDbType.Uuid, (object?)page.After?.Id ?? DBNull.Value);
        command.Add("limit", NpgsqlDbType.Integer, page.Fetch);
        return command;
    }

    private PersonName Person(NpgsqlDataReader reader) => new(reader.GetGuid(1), reader.GetString(2),
        reader.GetString(3), ShownPhoto.Read(reader, 8, storage));
}
