using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Connections.Connections;
using WeCan.Application.Features.Media.Storage;
using WeCan.Application.Features.Now.Sessions;
using WeCan.Application.Paging;
using WeCan.Domain.Features.Chat;
using WeCan.Domain.Features.Notifications;
using WeCan.Domain.Features.Now;
using WeCan.Domain.Features.Profiles;
using WeCan.Infrastructure.Features.Media;
using WeCan.Infrastructure.Features.Notifications;
using WeCan.Infrastructure.Features.People;
using WeCan.Infrastructure.Features.Profiles;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Now.Sessions;

/// <summary>Sessions on the role of WE CAN NOW.</summary>
/// <remarks>
/// Locks are always taken in the same order: the caller's account, the caller's own turn or profile, the pair, the
/// session, then its invitations and the chat.
/// </remarks>
internal sealed class PostgresNowSessions(
    [FromKeyedServices(DependencyInjection.NowDatabase)] NpgsqlDataSource dataSource, IPhotoStorage storage)
    : INowSessions
{
    /// <summary>The sessions the job reads at once.</summary>
    private const int BatchSize = 200;

    private static readonly string OpenStates =
        $"{(short)NowStatus.Active}, {(short)NowStatus.Matched}, {(short)NowStatus.Paused}";

    public async Task<NowStarting> StartAsync(Guid userId, NowPlan plan, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(plan);
        now = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (!await DiscoveryAccountSql.LockAsync(connection, transaction, userId, cancellationToken))
        {
            return new NowStarting.NotEligible();
        }

        // Two phones take turns here, so the second one finds the session of the first. The index is the last defence.
        await DiscoveryAccountSql.TakeTurnAsync(connection, transaction, "now", userId, cancellationToken);
        if (await ReadOpenAsync(connection, transaction, userId, cancellationToken) is { } open)
        {
            if (open.EndsAt > now)
            {
                return new NowStarting.AlreadyActive(open.Id);
            }

            await NowSql.CloseAsync(connection, transaction, open.Id, NowStatus.Expired, now, cancellationToken);
        }

        var missing = await ProfileSetupSql.MissingAsync(connection, transaction, userId, needsPhoto: true,
            cancellationToken);
        if (missing.Count > 0)
        {
            return new NowStarting.Incomplete(missing);
        }

        if (!await DiscoveryAccountSql.LockVisibilityAsync(connection, transaction, userId, cancellationToken))
        {
            return new NowStarting.CallerHidden();
        }

        string areaCode;
        await using (var choices = new NpgsqlCommand("""
            SELECT (SELECT code FROM wecan.area_choices
                    WHERE is_active AND code = coalesce(@area, (SELECT area_code FROM wecan.discovery_profiles
                                                                WHERE user_id = @user))),
                   @category::text IS NULL
                   OR EXISTS (SELECT FROM wecan.activity_categories WHERE is_active AND code = @category)
            """, connection, transaction))
        {
            choices.Add("user", NpgsqlDbType.Uuid, userId);
            choices.Add("area", NpgsqlDbType.Text, (object?)plan.AreaCode ?? DBNull.Value);
            choices.Add("category", NpgsqlDbType.Text, (object?)plan.CategoryCode ?? DBNull.Value);
            await using var reader = await choices.ExecuteReaderAsync(cancellationToken);
            await reader.ReadAsync(cancellationToken);
            if (await reader.IsDBNullAsync(0, cancellationToken))
            {
                return new NowStarting.UnknownArea();
            }

            if (!reader.GetBoolean(1))
            {
                return new NowStarting.UnknownCategory();
            }

            areaCode = reader.GetString(0);
        }

        var id = Guid.CreateVersion7();
        var endsAt = now.AddMinutes(plan.Minutes);
        await using (var command = new NpgsqlCommand("""
            INSERT INTO wecan.now_sessions (id, user_id, intents, category_code, note, area_code, audience, starts_at,
                                            ends_at)
            VALUES (@id, @user, @intents, @category, @note, @area, @audience, @now, @ends)
            """, connection, transaction))
        {
            command.Add("id", NpgsqlDbType.Uuid, id);
            command.Add("user", NpgsqlDbType.Uuid, userId);
            command.Add("intents", NpgsqlDbType.Array | NpgsqlDbType.Smallint,
                plan.Intents.Select(intent => (short)intent).ToArray());
            command.Add("category", NpgsqlDbType.Text, (object?)plan.CategoryCode ?? DBNull.Value);
            command.Add("note", NpgsqlDbType.Text, (object?)plan.Note?.Value ?? DBNull.Value);
            command.Add("area", NpgsqlDbType.Text, areaCode);
            command.Add("audience", NpgsqlDbType.Smallint, (short)plan.Audience);
            command.Add("now", NpgsqlDbType.TimestampTz, now);
            command.Add("ends", NpgsqlDbType.TimestampTz, endsAt);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return new NowStarting.Started(id, endsAt);
    }

    // The newest session is the open one, if there is one, because starting closes the one before.
    public async Task<OwnNow?> ReadOwnAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand($"""
            SELECT s.id, s.status IN ({OpenStates}) AND s.ends_at > @now, s.status,
                   (SELECT count(*)::int FROM wecan.now_invitations w
                    WHERE w.session_id = s.id AND w.status = {(short)NowInvitationStatus.Pending}
                      AND wecan.may_interact(@user, w.inviter_id)),
                   (SELECT count(*)::int FROM wecan.now_invitations o
                    WHERE o.inviter_id = @user AND o.created_at > @now - @window),
                   m.id, u.id, n.display_name, u.username, f.storage_key, l.conversation_id,
                   {PersonContactSql.Columns}, {NowSql.DetailColumns}
            FROM (SELECT WHERE wecan.can_use_discovery(@user)) eligible
            LEFT JOIN LATERAL (SELECT * FROM wecan.now_sessions WHERE user_id = @user
                               ORDER BY starts_at DESC, id DESC LIMIT 1) s ON true
            LEFT JOIN wecan.activity_categories c ON c.code = s.category_code
            LEFT JOIN wecan.area_choices a ON a.code = s.area_code
            LEFT JOIN wecan.now_invitations m ON m.session_id = s.id
                AND m.status = {(short)NowInvitationStatus.Accepted} AND wecan.may_interact(@user, m.inviter_id)
            LEFT JOIN wecan.users u ON u.id = m.inviter_id
            LEFT JOIN wecan.user_profiles n ON n.user_id = m.inviter_id
            {PersonContactSql.Join("m.inviter_id")}
            LEFT JOIN wecan.conversation_links l
                ON l.kind = {(short)ChatLinkKind.NowInvitation} AND l.source_id = m.id
            LEFT JOIN LATERAL ({ShownPhoto.MainOf("m.inviter_id")}) f ON true
            """);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(now));
        command.Add("window", NpgsqlDbType.Interval, NowRules.Window);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return null;
        }

        var left = Math.Max(0, NowRules.InvitationsPerWindow - reader.GetInt32(4));
        if (await reader.IsDBNullAsync(0, cancellationToken))
        {
            return new OwnNow(null, null, left);
        }

        var details = NowSql.Details(reader, 14);
        if (!reader.GetBoolean(1))
        {
            return new OwnNow(null, details, left);
        }

        var match = await reader.IsDBNullAsync(5, cancellationToken)
            ? null
            : new NowMatch(reader.GetGuid(5), new PersonName(reader.GetGuid(6), reader.GetString(7),
                reader.GetString(8), ShownPhoto.Read(reader, 9, storage)), PersonContactSql.Read(reader, 11),
                reader.GetGuid(10));
        return new OwnNow(new OwnNowSession(reader.GetGuid(0), (NowStatus)reader.GetInt16(2), details,
            reader.GetInt32(3), match), details, left);
    }

    public async Task<NowChange> ChangeAsync(Guid userId, Guid sessionId, NowAction action, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        now = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (!await DiscoveryAccountSql.LockAsync(connection, transaction, userId, cancellationToken))
        {
            return NowChange.NotEligible;
        }

        // Showing the session again tells the person who was matched, whose account is held before the session.
        if (action is NowAction.Resume
            && await FindMatchedAsync(connection, transaction, userId, sessionId, cancellationToken) is { } matchedId)
        {
            await DiscoveryAccountSql.HoldAccountAsync(connection, transaction, matchedId, cancellationToken);
        }

        if (await LockOwnAsync(connection, transaction, userId, sessionId, cancellationToken) is not { } session)
        {
            return NowChange.NotFound;
        }

        var status = session.Status;
        var over = session.IsOver(now);
        switch (action, status)
        {
            // A session whose time is over is ended already. The job closes it in a moment.
            case (NowAction.End, _) when over:
            case (NowAction.Pause, NowStatus.Paused) when !over:
            case (NowAction.Resume, NowStatus.Active) when !over:
                return NowChange.Done;
            case var _ when over:
                return NowChange.Ended;
            case (NowAction.Pause, NowStatus.Matched):
                return NowChange.Matched;
            case (NowAction.End, _):
                await NowSql.CloseAsync(connection, transaction, sessionId, NowStatus.Ended, now, cancellationToken);
                break;
            case (NowAction.Pause, _):
                await NowSql.SetStatusAsync(connection, transaction, sessionId, NowStatus.Paused, cancellationToken);
                break;
            case (NowAction.Resume, _):
                await ReleaseAsync(connection, transaction, userId, sessionId, now, cancellationToken);
                await NowSql.SetStatusAsync(connection, transaction, sessionId, NowStatus.Active, cancellationToken);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(action), action, "Unknown session action.");
        }

        await transaction.CommitAsync(cancellationToken);
        return NowChange.Done;
    }

    public async Task<NowExtending> ExtendAsync(Guid userId, Guid sessionId, int minutes, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        now = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (!await DiscoveryAccountSql.LockAsync(connection, transaction, userId, cancellationToken))
        {
            return new NowExtending.NotEligible();
        }

        if (await LockOwnAsync(connection, transaction, userId, sessionId, cancellationToken) is not { } session)
        {
            return new NowExtending.NotFound();
        }

        if (session.IsOver(now))
        {
            return new NowExtending.Ended();
        }

        var endsAt = session.StartsAt.AddMinutes(minutes);
        if (endsAt <= session.EndsAt)
        {
            return endsAt == session.EndsAt ? new NowExtending.Extended(endsAt) : new NowExtending.NotLonger();
        }

        await using var command = new NpgsqlCommand("SELECT wecan.extend_now_session(@id, @ends, @now)", connection,
            transaction);
        command.Add("id", NpgsqlDbType.Uuid, sessionId);
        command.Add("ends", NpgsqlDbType.TimestampTz, endsAt);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        await command.ExecuteNonQueryAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new NowExtending.Extended(endsAt);
    }

    public async Task<NowReading> BrowseAsync(Guid userId, PageRequest page, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        if (await MissingToLookAsync(connection, userId, cancellationToken) is not { } missing)
        {
            return new NowReading.NotEligible();
        }

        if (missing.Count > 0)
        {
            return new NowReading.Incomplete(missing);
        }

        await using var command = new NpgsqlCommand(Cards($"""
            SELECT * FROM (
                SELECT * FROM wecan.now_sessions s
                WHERE s.status = {(short)NowStatus.Active} AND s.ends_at > @now
                  AND (@at::timestamptz IS NULL OR (s.starts_at, s.id) < (@at, @after))
                  AND {NowSql.InAudience}
                ORDER BY s.starts_at DESC, s.id DESC
                OFFSET 0
            ) i
            WHERE wecan.can_discover(@user, i.user_id)
            ORDER BY i.starts_at DESC, i.id DESC
            LIMIT @limit
            """), connection);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(now));
        command.Add("at", NpgsqlDbType.TimestampTz, (object?)page.After?.At ?? DBNull.Value);
        command.Add("after", NpgsqlDbType.Uuid, (object?)page.After?.Id ?? DBNull.Value);
        command.Add("limit", NpgsqlDbType.Integer, page.Fetch);
        var found = new List<NowCard>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            found.Add(Card(reader));
        }

        return new NowReading.Found(page.ToPage(found, item => new PageCursor(item.Details.StartsAt, item.Id)));
    }

    public async Task<NowOpening> OpenAsync(Guid userId, Guid sessionId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        if (await MissingToLookAsync(connection, userId, cancellationToken) is not { } missing)
        {
            return new NowOpening.NotEligible();
        }

        if (missing.Count > 0)
        {
            return new NowOpening.Incomplete(missing);
        }

        await using var command = new NpgsqlCommand(Cards($"""
            SELECT * FROM wecan.now_sessions s
            WHERE s.id = @id AND s.status = {(short)NowStatus.Active} AND s.ends_at > @now AND {NowSql.MeantForUser}
            """), connection);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("id", NpgsqlDbType.Uuid, sessionId);
        command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(now));
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new NowOpening.Found(Card(reader))
            : new NowOpening.NotFound();
    }

    // Each session has its own transaction, so the job never holds one person's rows while it waits for another's.
    public async Task<int> KeepTimeAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        now = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var handled = 0;
        List<(Guid Id, Guid UserId)> due;
        do
        {
            due = await ReadDueAsync(connection, now, cancellationToken);
            foreach (var (id, userId) in due)
            {
                await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
                await DiscoveryAccountSql.HoldAccountAsync(connection, transaction, userId, cancellationToken);
                if (await TellEndingAsync(connection, transaction, id, now, cancellationToken))
                {
                    await Outbox.AddAsync(connection, transaction, NotificationKind.NowEnding, userId, actorId: null,
                        id, now, cancellationToken);
                }
                else
                {
                    await CloseOverdueAsync(connection, transaction, id, now, cancellationToken);
                }

                await transaction.CommitAsync(cancellationToken);
                handled++;
            }
        }
        while (due.Count == BatchSize);

        return handled;
    }

    public async Task<int> CleanUpAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand(
            $"DELETE FROM wecan.now_sessions WHERE status NOT IN ({OpenStates}) AND closed_at <= @before");
        command.Add("before", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(now) - NowRules.KeptAfterClosing);
        return await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>A locked session of the caller.</summary>
    private sealed record OwnSession(NowStatus Status, DateTimeOffset StartsAt, DateTimeOffset EndsAt)
    {
        public bool IsOver(DateTimeOffset now) =>
            Status is NowStatus.Ended or NowStatus.Expired || EndsAt <= now;
    }

    /// <summary>The query for the cards of some sessions, the newest first. <see cref="Card"/> reads its rows.</summary>
    private static string Cards(string sessions) => $"""
        SELECT s.id, u.id, n.display_name, u.username, f.storage_key,
               EXISTS (SELECT FROM wecan.now_invitations o WHERE o.session_id = s.id AND o.inviter_id = @user),
               {PersonContactSql.Columns}, {NowSql.DetailColumns}
        FROM ({sessions}) s
        JOIN wecan.users u ON u.id = s.user_id
        JOIN wecan.user_profiles n ON n.user_id = s.user_id
        JOIN wecan.area_choices a ON a.code = s.area_code
        LEFT JOIN wecan.activity_categories c ON c.code = s.category_code
        {PersonContactSql.Join("s.user_id")}
        LEFT JOIN LATERAL ({ShownPhoto.MainOf("s.user_id")}) f ON true
        ORDER BY s.starts_at DESC, s.id DESC
        """;

    private NowCard Card(NpgsqlDataReader reader) => new(reader.GetGuid(0),
        new PersonName(reader.GetGuid(1), reader.GetString(2), reader.GetString(3), ShownPhoto.Read(reader, 4, storage)),
        PersonContactSql.Read(reader, 6), NowSql.Details(reader, 9), reader.GetBoolean(5));

    // Looking around needs the answers, and not the photo: that may still wait for staff (C5, C7). Null means that the
    // account may not use Discovery.
    private static async Task<IReadOnlyList<ProfileField>?> MissingToLookAsync(NpgsqlConnection connection, Guid userId,
        CancellationToken cancellationToken)
    {
        await using (var eligible = new NpgsqlCommand("SELECT wecan.can_use_discovery(@user)", connection))
        {
            eligible.Add("user", NpgsqlDbType.Uuid, userId);
            if (!(bool)(await eligible.ExecuteScalarAsync(cancellationToken))!)
            {
                return null;
            }
        }

        return await ProfileSetupSql.MissingAsync(connection, transaction: null, userId, needsPhoto: false,
            cancellationToken);
    }

    private static async Task<OwnSession?> LockOwnAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid userId, Guid sessionId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT status, starts_at, ends_at FROM wecan.now_sessions WHERE id = @id AND user_id = @user FOR UPDATE
            """, connection, transaction);
        command.Add("id", NpgsqlDbType.Uuid, sessionId);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new OwnSession((NowStatus)reader.GetInt16(0),
                await reader.GetFieldValueAsync<DateTimeOffset>(1, cancellationToken),
                await reader.GetFieldValueAsync<DateTimeOffset>(2, cancellationToken))
            : null;
    }

    private static async Task<Guid?> FindMatchedAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid userId, Guid sessionId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand($"""
            SELECT i.inviter_id FROM wecan.now_invitations i JOIN wecan.now_sessions s ON s.id = i.session_id
            WHERE s.id = @id AND s.user_id = @user AND i.status = {(short)NowInvitationStatus.Accepted}
            """, connection, transaction);
        command.Add("id", NpgsqlDbType.Uuid, sessionId);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        return await command.ExecuteScalarAsync(cancellationToken) as Guid?;
    }

    private static async Task<(Guid Id, DateTimeOffset EndsAt)?> ReadOpenAsync(NpgsqlConnection connection,
        NpgsqlTransaction transaction, Guid userId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            $"SELECT id, ends_at FROM wecan.now_sessions WHERE user_id = @user AND status IN ({OpenStates}) FOR UPDATE",
            connection, transaction);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? (reader.GetGuid(0), await reader.GetFieldValueAsync<DateTimeOffset>(1, cancellationToken))
            : null;
    }

    // The person who was matched is told, and keeps the chat until 24 hours after the session, as agreed when it opened.
    private static async Task ReleaseAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid userId,
        Guid id, DateTimeOffset now, CancellationToken cancellationToken)
    {
        (Guid Id, Guid InviterId) released;
        await using (var command = new NpgsqlCommand($"""
            UPDATE wecan.now_invitations
            SET status = {(short)NowInvitationStatus.Released}, closed_at = greatest(@now, created_at)
            WHERE session_id = @id AND status = {(short)NowInvitationStatus.Accepted}
            RETURNING id, inviter_id
            """, connection, transaction))
        {
            command.Add("id", NpgsqlDbType.Uuid, id);
            command.Add("now", NpgsqlDbType.TimestampTz, now);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken))
            {
                return;
            }

            released = (reader.GetGuid(0), reader.GetGuid(1));
        }

        await NowSql.TellCancelledAsync(connection, transaction, released.Id, released.InviterId, userId,
            released.InviterId, now, cancellationToken);
    }

    private static async Task<List<(Guid Id, Guid UserId)>> ReadDueAsync(NpgsqlConnection connection,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand($"""
            SELECT id, user_id FROM wecan.now_sessions
            WHERE status IN ({OpenStates}) AND ends_at <= @soon
              AND (ends_at <= @now OR (status <> {(short)NowStatus.Paused} AND ending_told_at IS NULL))
            ORDER BY ends_at, id LIMIT {BatchSize}
            """, connection);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        command.Add("soon", NpgsqlDbType.TimestampTz, now + NowRules.EndingNotice);
        var due = new List<(Guid, Guid)>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            due.Add((reader.GetGuid(0), reader.GetGuid(1)));
        }

        return due;
    }

    // The rules are checked again, because the publisher or another server may have been faster, also with a new end.
    private static async Task<bool> TellEndingAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid id,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand($"""
            UPDATE wecan.now_sessions SET ending_told_at = @now
            WHERE id = @id AND status IN ({(short)NowStatus.Active}, {(short)NowStatus.Matched})
              AND ending_told_at IS NULL AND ends_at > @now AND ends_at <= @soon
            """, connection, transaction);
        command.Add("id", NpgsqlDbType.Uuid, id);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        command.Add("soon", NpgsqlDbType.TimestampTz, now + NowRules.EndingNotice);
        return await command.ExecuteNonQueryAsync(cancellationToken) == 1;
    }

    private static async Task CloseOverdueAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid id,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand($"""
            SELECT wecan.close_now_session(id, {(short)NowStatus.Expired}::smallint, @now)
            FROM (SELECT id FROM wecan.now_sessions WHERE id = @id AND ends_at <= @now FOR UPDATE) overdue
            """, connection, transaction);
        command.Add("id", NpgsqlDbType.Uuid, id);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
