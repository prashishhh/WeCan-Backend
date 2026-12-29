using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Activities.Activities;
using WeCan.Application.Features.Media.Storage;
using WeCan.Application.Features.Plans;
using WeCan.Application.Features.Profiles.ChoiceLists;
using WeCan.Domain.Features.Activities;
using WeCan.Domain.Features.Notifications;
using WeCan.Domain.Features.Plans;
using WeCan.Infrastructure.Features.Notifications;
using WeCan.Infrastructure.Features.Plans;
using WeCan.Infrastructure.Features.Profiles;
using WeCan.Infrastructure.Features.Profiles.ChoiceLists;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Activities;

/// <summary>The parts of the queries that activities and their members share.</summary>
internal static class ActivitySql
{
    /// <summary>
    /// Whether <c>@user</c> may see the activity <c>a</c>, whose row about them is <c>me</c>. The host and accepted members
    /// always may, also when it is over, so a block between them hides a name and never the plan they share. Others may
    /// while it is coming or running, when it is public, they asked or were invited, or they are in its community.
    /// </summary>
    public const string Visible = """
        (a.removed_at IS NULL
         AND (a.host_id = @user OR me.state = 2
              OR (a.state = 2 AND a.ends_at > @now AND (a.visibility = 1 OR me.state IN (1, 6)
                       OR (a.visibility = 3
                           AND EXISTS (SELECT FROM wecan.community_link(@user, a.host_id, a.community_id) l
                                       WHERE l.is_member)))
                  AND wecan.may_interact(@user, a.host_id))))
        """;

    /// <summary>How many people have a seat in the activity <c>a</c>, with the host.</summary>
    public const string Going = """
        1 + (SELECT count(*)::int FROM wecan.activity_members g WHERE g.activity_id = a.id AND g.state = 2)
        """;

    /// <summary>
    /// How many people wait for an answer of <c>@user</c>, who hosts the activity <c>a</c>. Null for everyone else, for a
    /// draft and when it is over. The time counts, also when the job that completes it is late.
    /// </summary>
    public const string Waiting = """
        CASE WHEN a.host_id = @user AND a.state = 2 AND a.ends_at > @now
             THEN (SELECT count(*)::int FROM wecan.activity_members w
                   WHERE w.activity_id = a.id AND w.state = 1 AND wecan.may_interact(@user, w.user_id)) END
        """;

    /// <summary>
    /// Whether joining the activity <c>a</c> would be answered with a seat or a new request, by the rules of
    /// <c>JoinActivity</c>. It answers for somebody who may see it.
    /// </summary>
    private static readonly string CanJoin = $"""
        (a.state = 2 AND a.starts_at > @now AND a.host_id <> @user
         AND (me.state IS NULL OR me.state = {(short)ActivityMemberState.Invited}
              OR (me.state = {(short)ActivityMemberState.Pending} AND a.joining = {(short)ActivityJoining.Open})
              OR (me.state = {(short)ActivityMemberState.Withdrawn}
                  AND me.asked_count < {ActivityRules.RequestsPerActivity}))
         AND {Going} < a.capacity)
        """;

    /// <summary>The columns <see cref="ReadCard"/> expects, from <see cref="CardJoins"/>.</summary>
    public static readonly string CardColumns = $"""
        a.id, a.title, c.code, c.name_en, c.name_ne, a.starts_at, a.ends_at, a.time_zone, a.capacity, {Going},
        a.joining, a.visibility, a.state, me.state, a.host_id = @user, {GroupPersonSql.Columns("a.host_id")},
        {AreaRow.Columns.Replace("a.", "z.", StringComparison.Ordinal)}, b.id, b.name, {CanJoin}
        """;

    /// <summary>How many columns a card has.</summary>
    public const int CardWidth = 30;

    /// <summary>The joins of a card, after an activity <c>a</c>.</summary>
    public static readonly string CardJoins = $"""
        LEFT JOIN wecan.activity_members me ON me.activity_id = a.id AND me.user_id = @user
        LEFT JOIN wecan.activity_categories c ON c.code = a.category_code
        LEFT JOIN wecan.area_choices z ON z.code = a.area_code
        LEFT JOIN LATERAL wecan.community_link(@user, a.host_id, a.community_id) b ON a.community_id IS NOT NULL
        {GroupPersonSql.Joins("a.host_id")}
        """;

    /// <summary>Reads a card whose columns start at the first one.</summary>
    public static ActivityCard ReadCard(NpgsqlDataReader reader, IPhotoStorage storage) => new(reader.GetGuid(0),
        reader.GetString(1), new Choice(reader.GetString(2), reader.GetString(3), reader.GetString(4)),
        AreaRow.Read(reader, 19), reader.GetFieldValue<DateTimeOffset>(5), reader.GetFieldValue<DateTimeOffset>(6),
        reader.GetString(7), GroupPersonSql.Read(reader, 15, storage), reader.GetInt16(8), reader.GetInt32(9),
        (ActivityJoining)reader.GetInt16(10), (ActivityVisibility)reader.GetInt16(11),
        (ActivityState)reader.GetInt16(12),
        reader.IsDBNull(13) ? null : (ActivityMemberState)reader.GetInt16(13), reader.GetBoolean(14),
        reader.IsDBNull(CardWidth - 3)
            ? null : new PlanCommunity(reader.GetGuid(CardWidth - 3), reader.GetString(CardWidth - 2)))
    {
        CanJoin = reader.GetBoolean(CardWidth - 1)
    };

    /// <summary>
    /// Keeps the accounts of the host and the members from changing, in one order, before the activity is locked. All of
    /// them may be told something.
    /// </summary>
    public static async Task HoldPeopleAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid activityId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT wecan.hold_account(p.id)
            FROM (SELECT host_id AS id FROM wecan.activities WHERE id = @id
                  UNION SELECT user_id FROM wecan.activity_members WHERE activity_id = @id AND state IN (1, 2, 6)
                  ORDER BY id) p
            """, connection, transaction);
        command.Add("id", NpgsqlDbType.Uuid, activityId);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>An activity under a lock that lets its changes take turns.</summary>
    public sealed record LockedActivity(Guid HostId, ActivityState State, DateTimeOffset StartsAt,
        DateTimeOffset EndsAt, int Capacity, ActivityJoining Joining, int Going, Guid? CommunityId, PlanPlace Place)
    {
        /// <summary>Whether no seat is left.</summary>
        public bool IsFull => Going >= Capacity;
    }

    /// <summary>
    /// Locks an activity and reads it again under the lock. Returns null when it does not exist or staff removed it.
    /// </summary>
    public static async Task<LockedActivity?> LockAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid activityId, CancellationToken cancellationToken)
    {
        await using (var turn = new NpgsqlCommand("SELECT FROM wecan.activities WHERE id = @id FOR UPDATE", connection,
            transaction))
        {
            turn.Add("id", NpgsqlDbType.Uuid, activityId);
            await turn.ExecuteNonQueryAsync(cancellationToken);
        }

        await using var command = new NpgsqlCommand("""
            SELECT a.host_id, a.state, a.starts_at, a.ends_at, a.capacity, a.joining,
                   1 + (SELECT count(*)::int FROM wecan.activity_members WHERE activity_id = a.id AND state = 2),
                   a.community_id, a.place_id, a.area_code
            FROM wecan.activities a WHERE a.id = @id AND a.removed_at IS NULL
            """, connection, transaction);
        command.Add("id", NpgsqlDbType.Uuid, activityId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new LockedActivity(reader.GetGuid(0), (ActivityState)reader.GetInt16(1),
                await reader.GetFieldValueAsync<DateTimeOffset>(2, cancellationToken),
                await reader.GetFieldValueAsync<DateTimeOffset>(3, cancellationToken), reader.GetInt16(4),
                (ActivityJoining)reader.GetInt16(5), reader.GetInt32(6),
                await reader.IsDBNullAsync(7, cancellationToken) ? null : reader.GetGuid(7),
                new PlanPlace(await reader.IsDBNullAsync(8, cancellationToken) ? null : reader.GetGuid(8),
                    reader.GetString(9)))
            : null;
    }

    /// <summary>Who hosts an activity, before anything is locked, or null when there is none.</summary>
    public static async Task<Guid?> FindHostAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid activityId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("SELECT host_id FROM wecan.activities WHERE id = @id", connection,
            transaction);
        command.Add("id", NpgsqlDbType.Uuid, activityId);
        return await command.ExecuteScalarAsync(cancellationToken) as Guid?;
    }

    /// <summary>Completes or cancels an activity with everything that belongs to it.</summary>
    public static async Task CloseAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid activityId,
        ActivityState state, DateTimeOffset at, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("SELECT wecan.close_activity(@id, @state, @at)", connection,
            transaction);
        command.Add("id", NpgsqlDbType.Uuid, activityId);
        command.Add("state", NpgsqlDbType.Smallint, (short)state);
        command.Add("at", NpgsqlDbType.TimestampTz, at);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>
    /// Tells every accepted member something about the activity. An earlier notification of the same kind is replaced. With
    /// <paramref name="changes"/>, the new one also names what an unread earlier one did. It names nobody, so it also
    /// reaches a member who is blocked by the host and still takes part.
    /// </summary>
    public static async Task TellMembersAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid activityId, NotificationKind kind, bool alsoHost, DateTimeOffset now, CancellationToken cancellationToken,
        PlanChanges changes = PlanChanges.None)
    {
        await using var command = new NpgsqlCommand("""
            INSERT INTO wecan.outbox_events (kind, recipient_id, subject_id, is_withdrawal, created_at, changes)
            SELECT @kind, p.id, @id, w.is_withdrawal, @now, @changes
            FROM (SELECT user_id AS id FROM wecan.activity_members WHERE activity_id = @id AND state = 2
                  UNION ALL SELECT host_id FROM wecan.activities WHERE id = @id AND @host) p
            CROSS JOIN (VALUES (true), (false)) w(is_withdrawal)
            WHERE @changes IS NULL OR NOT w.is_withdrawal
            ORDER BY w.is_withdrawal DESC, p.id
            """, connection, transaction);
        command.Add("kind", NpgsqlDbType.Smallint, (short)kind);
        command.Add("id", NpgsqlDbType.Uuid, activityId);
        command.Add("host", NpgsqlDbType.Boolean, alsoHost);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        command.Add("changes", NpgsqlDbType.Smallint,
            changes is PlanChanges.None ? DBNull.Value : (short)changes);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>Takes back the host's notification about waiting requests once nobody waits.</summary>
    public static async Task WithdrawRequestNoticeAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid activityId, Guid hostId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (!await AnybodyWaitsAsync(connection, transaction, activityId, cancellationToken))
        {
            await Outbox.WithdrawAsync(connection, transaction, NotificationKind.ActivityRequested, hostId, activityId,
                now, cancellationToken);
        }
    }

    /// <summary>Whether somebody waits for the host's answer.</summary>
    public static async Task<bool> AnybodyWaitsAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid activityId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            "SELECT EXISTS (SELECT FROM wecan.activity_members WHERE activity_id = @id AND state = 1)", connection,
            transaction);
        command.Add("id", NpgsqlDbType.Uuid, activityId);
        return (bool)(await command.ExecuteScalarAsync(cancellationToken))!;
    }
}
