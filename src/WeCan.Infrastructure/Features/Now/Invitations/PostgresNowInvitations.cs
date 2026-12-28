using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Connections.Connections;
using WeCan.Application.Features.Media.Storage;
using WeCan.Application.Features.Now.Invitations;
using WeCan.Application.Paging;
using WeCan.Domain.Features.Chat;
using WeCan.Domain.Features.Notifications;
using WeCan.Domain.Features.Now;
using WeCan.Infrastructure.Features.Media;
using WeCan.Infrastructure.Features.Notifications;
using WeCan.Infrastructure.Features.People;
using WeCan.Infrastructure.Features.Profiles;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Now.Invitations;

/// <summary>Invitations on the role of WE CAN NOW.</summary>
/// <remarks>
/// Locks are always taken in the same order: the caller's account, the caller's own turn and profile, the other account,
/// the pair, the session, the invitation, then the chat.
/// </remarks>
internal sealed class PostgresNowInvitations(
    [FromKeyedServices(DependencyInjection.NowDatabase)] NpgsqlDataSource dataSource, IPhotoStorage storage)
    : INowInvitations
{
    public async Task<InvitationSending> SendAsync(Guid userId, Guid sessionId, NowNote? note, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        now = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (!await DiscoveryAccountSql.LockAsync(connection, transaction, userId, cancellationToken))
        {
            return new InvitationSending.NotEligible();
        }

        // The invitations of one person take turns, so several at once cannot pass the limit.
        await DiscoveryAccountSql.TakeTurnAsync(connection, transaction, "now-invitations", userId, cancellationToken);
        var missing = await ProfileSetupSql.MissingAsync(connection, transaction, userId, needsPhoto: true,
            cancellationToken);
        if (missing.Count > 0)
        {
            return new InvitationSending.Incomplete(missing);
        }

        var visible = await DiscoveryAccountSql.LockVisibilityAsync(connection, transaction, userId, cancellationToken);
        if (await FindPublisherAsync(connection, transaction, sessionId, cancellationToken) is not { } publisherId
            || publisherId == userId)
        {
            return new InvitationSending.NotFound();
        }

        await DiscoveryAccountSql.LockPairAsync(connection, transaction, userId, publisherId, cancellationToken);
        if (await ReadSessionAsync(connection, transaction, userId, sessionId, cancellationToken) is not { } session
            || !session.MeantForUser)
        {
            return new InvitationSending.NotFound();
        }

        if (session.IsOver(now))
        {
            return new InvitationSending.SessionEnded();
        }

        if (session.Invited)
        {
            return new InvitationSending.AlreadyInvited();
        }

        if (session.Status is not NowStatus.Active)
        {
            return new InvitationSending.SessionHidden();
        }

        if (!visible)
        {
            return new InvitationSending.CallerHidden();
        }

        if (await LimitEndsAsync(connection, transaction, userId, now, cancellationToken) is { } ends)
        {
            return new InvitationSending.LimitReached(ends - now);
        }

        var id = Guid.CreateVersion7();
        await using (var command = new NpgsqlCommand("""
            INSERT INTO wecan.now_invitations (id, session_id, inviter_id, note, created_at)
            VALUES (@id, @session, @user, @note, @now)
            """, connection, transaction))
        {
            command.Add("id", NpgsqlDbType.Uuid, id);
            command.Add("session", NpgsqlDbType.Uuid, sessionId);
            command.Add("user", NpgsqlDbType.Uuid, userId);
            command.Add("note", NpgsqlDbType.Text, (object?)note?.Value ?? DBNull.Value);
            command.Add("now", NpgsqlDbType.TimestampTz, now);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await Outbox.AddAsync(connection, transaction, NotificationKind.NowInvitationReceived, publisherId, userId, id,
            now, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new InvitationSending.Sent(id);
    }

    public async Task<InvitationAnswer> AnswerAsync(Guid userId, Guid invitationId, InvitationAction action,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        now = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (!await DiscoveryAccountSql.LockAsync(connection, transaction, userId, cancellationToken))
        {
            return new InvitationAnswer(InvitationClosing.NotEligible);
        }

        // Only the sender cancels, and only the publisher answers.
        if (await FindAsync(connection, transaction, invitationId, cancellationToken) is not { } parties
            || userId != (action is InvitationAction.Cancel ? parties.InviterId : parties.PublisherId))
        {
            return new InvitationAnswer(InvitationClosing.NotFound);
        }

        var otherId = action is InvitationAction.Cancel ? parties.PublisherId : parties.InviterId;
        await DiscoveryAccountSql.LockPairAsync(connection, transaction, userId, otherId, cancellationToken);
        if (await LockAsync(connection, transaction, userId, otherId, parties.SessionId, invitationId,
            cancellationToken) is not { } row)
        {
            return new InvitationAnswer(InvitationClosing.NotFound);
        }

        var wanted = action switch
        {
            InvitationAction.Accept => NowInvitationStatus.Accepted,
            InvitationAction.Decline => NowInvitationStatus.Declined,
            InvitationAction.Cancel => NowInvitationStatus.Cancelled,
            _ => throw new ArgumentOutOfRangeException(nameof(action), action, "Unknown invitation action.")
        };
        if (row.Status == wanted)
        {
            return new InvitationAnswer(InvitationClosing.Done, action is InvitationAction.Accept
                ? await ReadChatAsync(connection, transaction, invitationId, cancellationToken)
                : null);
        }

        if (Refusal(row, action, now) is { } refusal)
        {
            return new InvitationAnswer(refusal);
        }

        await using (var command = new NpgsqlCommand(action is InvitationAction.Accept
            ? "UPDATE wecan.now_invitations SET status = @status, accepted_at = greatest(@now, created_at) WHERE id = @id"
            : "UPDATE wecan.now_invitations SET status = @status, closed_at = greatest(@now, created_at) WHERE id = @id",
            connection, transaction))
        {
            command.Add("status", NpgsqlDbType.Smallint, (short)wanted);
            command.Add("now", NpgsqlDbType.TimestampTz, now);
            command.Add("id", NpgsqlDbType.Uuid, invitationId);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        // The publisher does not show the session to others without wanting it, as after a block.
        if (row.Status is NowInvitationStatus.Accepted)
        {
            await NowSql.SetStatusAsync(connection, transaction, parties.SessionId, NowStatus.Paused, cancellationToken);
            await NowSql.TellCancelledAsync(connection, transaction, invitationId, parties.InviterId, userId, otherId,
                now, cancellationToken);
        }
        else
        {
            await Outbox.WithdrawAsync(connection, transaction, NotificationKind.NowInvitationReceived,
                parties.PublisherId, invitationId, now, cancellationToken);
        }

        Guid? chat = null;
        if (action is InvitationAction.Accept)
        {
            chat = await MatchAsync(connection, transaction, parties, invitationId, row.SessionEndsAt, now,
                cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return new InvitationAnswer(InvitationClosing.Done, chat);
    }

    public async Task<Page<NowInvitation>?> ListAsync(Guid userId, RequestDirection direction, PageRequest page,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        await using var command = dataSource.CreateCommand(Rows(
            direction is RequestDirection.Sent ? "i.inviter_id = @user" : "s.user_id = @user", """
            AND (@at::timestamptz IS NULL OR (i.created_at, i.id) < (@at, @after))
            ORDER BY i.created_at DESC, i.id DESC
            LIMIT @limit
            """));
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(now));
        command.Add("at", NpgsqlDbType.TimestampTz, (object?)page.After?.At ?? DBNull.Value);
        command.Add("after", NpgsqlDbType.Uuid, (object?)page.After?.Id ?? DBNull.Value);
        command.Add("limit", NpgsqlDbType.Integer, page.Fetch);
        var items = await ReadAsync(command, cancellationToken);
        return items is null ? null : page.ToPage(items, item => new PageCursor(item.SentAt, item.Id));
    }

    public async Task<InvitationOpening> OpenAsync(Guid userId, Guid invitationId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand(
            Rows("i.id = @id AND @user IN (i.inviter_id, s.user_id)"));
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("id", NpgsqlDbType.Uuid, invitationId);
        command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(now));
        return await ReadAsync(command, cancellationToken) switch
        {
            null => new InvitationOpening.NotEligible(),
            [var invitation] => new InvitationOpening.Found(invitation),
            _ => new InvitationOpening.NotFound()
        };
    }

    /// <summary>A session under a lock that keeps it from changing, and what it means to the caller.</summary>
    private sealed record HeldSession(NowStatus Status, DateTimeOffset EndsAt, bool MeantForUser, bool Invited)
    {
        public bool IsOver(DateTimeOffset now) =>
            Status is NowStatus.Ended or NowStatus.Expired || EndsAt <= now;
    }

    /// <summary>Who an invitation is between.</summary>
    private sealed record Parties(Guid SessionId, Guid PublisherId, Guid InviterId);

    /// <summary>A locked invitation with its locked session.</summary>
    private sealed record LockedRow(NowInvitationStatus Status, NowStatus Session, DateTimeOffset SessionEndsAt,
        bool MayInteract);

    /// <summary>
    /// The query for invitations of the caller that wait or were accepted, of sessions that still run.
    /// <see cref="ReadAsync"/> reads its rows.
    /// </summary>
    /// <remarks>
    /// The first row says that the account may use Discovery, so an empty answer and a refused account differ. A person
    /// who is blocked, suspended, deactivated or leaving is left out before paging.
    /// </remarks>
    /// <param name="wanted">Which invitations.</param>
    /// <param name="page">The rest of the condition, the order and the limit of a page.</param>
    private static string Rows(string wanted, string page = "") => $"""
        SELECT f.id, f.inviter_id = @user, f.session_id, f.other_id, n.display_name, u.username, p.storage_key,
               f.status, f.note, l.conversation_id, f.created_at, {PersonContactSql.Columns}, {NowSql.DetailColumns}
        FROM (SELECT WHERE wecan.can_use_discovery(@user)) eligible
        LEFT JOIN LATERAL (
            SELECT i.id, i.session_id, i.inviter_id, o.other_id, i.status, i.note, i.created_at
            FROM wecan.now_invitations i JOIN wecan.now_sessions s ON s.id = i.session_id
            CROSS JOIN LATERAL (SELECT CASE i.inviter_id WHEN @user THEN s.user_id ELSE i.inviter_id END AS other_id) o
            WHERE {wanted} AND s.ends_at > @now
              AND s.status NOT IN ({(short)NowStatus.Ended}, {(short)NowStatus.Expired})
              AND i.status IN ({(short)NowInvitationStatus.Pending}, {(short)NowInvitationStatus.Accepted})
              AND wecan.may_interact(@user, o.other_id)
            {page}
        ) f ON true
        LEFT JOIN wecan.now_sessions s ON s.id = f.session_id
        LEFT JOIN wecan.activity_categories c ON c.code = s.category_code
        LEFT JOIN wecan.area_choices a ON a.code = s.area_code
        LEFT JOIN wecan.users u ON u.id = f.other_id
        LEFT JOIN wecan.user_profiles n ON n.user_id = f.other_id
        LEFT JOIN wecan.conversation_links l
            ON l.kind = {(short)ChatLinkKind.NowInvitation} AND l.source_id = f.id
        {PersonContactSql.Join("f.other_id")}
        LEFT JOIN LATERAL ({ShownPhoto.MainOf("f.other_id")}) p ON true
        ORDER BY f.created_at DESC, f.id DESC
        """;

    /// <summary>The invitations of a query from <see cref="Rows"/>, or null when the account may not use Discovery.</summary>
    private async Task<List<NowInvitation>?> ReadAsync(NpgsqlCommand command, CancellationToken cancellationToken)
    {
        List<NowInvitation>? items = null;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            items ??= [];
            if (!await reader.IsDBNullAsync(0, cancellationToken))
            {
                items.Add(new NowInvitation(reader.GetGuid(0),
                    reader.GetBoolean(1) ? RequestDirection.Sent : RequestDirection.Received, reader.GetGuid(2),
                    NowSql.Details(reader, 14),
                    new PersonName(reader.GetGuid(3), reader.GetString(4), reader.GetString(5),
                        ShownPhoto.Read(reader, 6, storage)),
                    PersonContactSql.Read(reader, 11), (NowInvitationStatus)reader.GetInt16(7),
                    await reader.IsDBNullAsync(8, cancellationToken) ? null : reader.GetString(8),
                    await reader.IsDBNullAsync(9, cancellationToken) ? null : reader.GetGuid(9),
                    await reader.GetFieldValueAsync<DateTimeOffset>(10, cancellationToken)));
            }
        }

        return items;
    }

    private static InvitationClosing? Refusal(LockedRow row, InvitationAction action, DateTimeOffset now)
    {
        if (row.Session is NowStatus.Ended or NowStatus.Expired || row.SessionEndsAt <= now)
        {
            return InvitationClosing.SessionEnded;
        }

        // The sender may also take back an invitation that was accepted, when they cannot come after all (C51).
        if (row.Status is not NowInvitationStatus.Pending
            && (row.Status, action) is not (NowInvitationStatus.Accepted, InvitationAction.Cancel))
        {
            return InvitationClosing.Closed;
        }

        if (action is not InvitationAction.Accept)
        {
            return null;
        }

        // A sender who is suspended or leaving cannot be met, but their invitation can still be declined.
        if (!row.MayInteract)
        {
            return InvitationClosing.NotFound;
        }

        return row.Session switch
        {
            NowStatus.Paused => InvitationClosing.SessionPaused,
            NowStatus.Matched => InvitationClosing.SessionMatched,
            _ => null
        };
    }

    private static async Task<Guid?> FindPublisherAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid sessionId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("SELECT user_id FROM wecan.now_sessions WHERE id = @id",
            connection, transaction);
        command.Add("id", NpgsqlDbType.Uuid, sessionId);
        return await command.ExecuteScalarAsync(cancellationToken) as Guid?;
    }

    // The two people have to be known before they can be locked, and everything else is read again under the locks.
    private static async Task<Parties?> FindAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid invitationId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT s.id, s.user_id, i.inviter_id
            FROM wecan.now_invitations i JOIN wecan.now_sessions s ON s.id = i.session_id WHERE i.id = @id
            """, connection, transaction);
        command.Add("id", NpgsqlDbType.Uuid, invitationId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new Parties(reader.GetGuid(0), reader.GetGuid(1), reader.GetGuid(2))
            : null;
    }

    private static async Task<HeldSession?> ReadSessionAsync(NpgsqlConnection connection,
        NpgsqlTransaction transaction, Guid userId, Guid sessionId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand($"""
            SELECT s.status, s.ends_at, {NowSql.MeantForUser},
                   EXISTS (SELECT FROM wecan.now_invitations o WHERE o.session_id = s.id AND o.inviter_id = @user)
            FROM wecan.now_sessions s WHERE s.id = @id FOR SHARE OF s
            """, connection, transaction);
        command.Add("id", NpgsqlDbType.Uuid, sessionId);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new HeldSession((NowStatus)reader.GetInt16(0),
                await reader.GetFieldValueAsync<DateTimeOffset>(1, cancellationToken), reader.GetBoolean(2),
                reader.GetBoolean(3))
            : null;
    }

    private static async Task<LockedRow?> LockAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid userId, Guid otherId, Guid sessionId, Guid invitationId, CancellationToken cancellationToken)
    {
        NowStatus session;
        DateTimeOffset endsAt;
        await using (var command = new NpgsqlCommand(
            "SELECT status, ends_at FROM wecan.now_sessions WHERE id = @id FOR UPDATE", connection, transaction))
        {
            command.Add("id", NpgsqlDbType.Uuid, sessionId);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken))
            {
                return null;
            }

            session = (NowStatus)reader.GetInt16(0);
            endsAt = await reader.GetFieldValueAsync<DateTimeOffset>(1, cancellationToken);
        }

        await using var invitation = new NpgsqlCommand("""
            SELECT status, wecan.may_interact(@user, @other) FROM wecan.now_invitations WHERE id = @id FOR UPDATE
            """, connection, transaction);
        invitation.Add("user", NpgsqlDbType.Uuid, userId);
        invitation.Add("other", NpgsqlDbType.Uuid, otherId);
        invitation.Add("id", NpgsqlDbType.Uuid, invitationId);
        await using var row = await invitation.ExecuteReaderAsync(cancellationToken);
        return await row.ReadAsync(cancellationToken)
            ? new LockedRow((NowInvitationStatus)row.GetInt16(0), session, endsAt, row.GetBoolean(1))
            : null;
    }

    // Accepting hides the session (decision C15) and opens the chat in the same transaction, so neither exists alone.
    private static async Task<Guid> MatchAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Parties parties, Guid invitationId, DateTimeOffset sessionEndsAt, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await NowSql.SetStatusAsync(connection, transaction, parties.SessionId, NowStatus.Matched, cancellationToken);
        await Outbox.AddAsync(connection, transaction, NotificationKind.NowInvitationAccepted, parties.InviterId,
            parties.PublisherId, invitationId, now, cancellationToken);
        await using var chat = new NpgsqlCommand(
            "SELECT wecan.open_private_chat(@one, @other, @kind, @id, @now, @closes)", connection, transaction);
        chat.Add("one", NpgsqlDbType.Uuid, parties.PublisherId);
        chat.Add("other", NpgsqlDbType.Uuid, parties.InviterId);
        chat.Add("kind", NpgsqlDbType.Smallint, (short)ChatLinkKind.NowInvitation);
        chat.Add("id", NpgsqlDbType.Uuid, invitationId);
        chat.Add("now", NpgsqlDbType.TimestampTz, now);
        chat.Add("closes", NpgsqlDbType.TimestampTz, sessionEndsAt + NowRules.ChatStaysOpen);
        return (Guid)(await chat.ExecuteScalarAsync(cancellationToken))!;
    }

    private static async Task<Guid> ReadChatAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid invitationId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            "SELECT conversation_id FROM wecan.conversation_links WHERE kind = @kind AND source_id = @id", connection,
            transaction);
        command.Add("kind", NpgsqlDbType.Smallint, (short)ChatLinkKind.NowInvitation);
        command.Add("id", NpgsqlDbType.Uuid, invitationId);
        return (Guid)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    // The limit is reached while its last allowed invitation is younger than the window, and ends when that one leaves it.
    private static async Task<DateTimeOffset?> LimitEndsAsync(NpgsqlConnection connection,
        NpgsqlTransaction transaction, Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT created_at + @window FROM wecan.now_invitations
            WHERE inviter_id = @user AND created_at > @now - @window
            ORDER BY created_at DESC OFFSET @before LIMIT 1
            """, connection, transaction);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        command.Add("window", NpgsqlDbType.Interval, NowRules.Window);
        command.Add("before", NpgsqlDbType.Integer, NowRules.InvitationsPerWindow - 1);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? await reader.GetFieldValueAsync<DateTimeOffset>(0, cancellationToken)
            : null;
    }
}
