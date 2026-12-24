using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Activities.Activities;
using WeCan.Application.Features.Media.Storage;
using WeCan.Application.Features.Profiles.ChoiceLists;
using WeCan.Domain.Features.Activities;
using WeCan.Domain.Features.Notifications;
using WeCan.Infrastructure.Features.Media;
using WeCan.Infrastructure.Features.Notifications;
using WeCan.Infrastructure.Features.Profiles.ChoiceLists;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Activities;

/// <summary>The parts of the queries that activities and their members share.</summary>
internal static class ActivitySql
{
    /// <summary>
    /// Whether <c>@user</c> may see the activity <c>a</c>, whose row about them is <c>me</c>. The host and accepted members
    /// always may, also when it is over, so a block between them hides a name and never the plan they share. Others may
    /// while it is coming or running, when it is public or they asked or were invited.
    /// </summary>
    public const string Visible = """
        (a.removed_at IS NULL
         AND (a.host_id = @user OR me.state = 2
              OR (a.state = 2 AND a.ends_at > @now AND (a.visibility = 1 OR me.state IN (1, 6))
                  AND wecan.may_interact(@user, a.host_id))))
        """;

    /// <summary>The columns <see cref="ReadCard"/> expects, from <see cref="CardJoins"/>.</summary>
    public static readonly string CardColumns = $"""
        a.id, a.title, c.code, c.name_en, c.name_ne, a.starts_at, a.ends_at, a.time_zone, a.capacity,
        1 + (SELECT count(*)::int FROM wecan.activity_members g WHERE g.activity_id = a.id AND g.state = 2),
        a.joining, a.visibility, a.state, me.state, a.host_id = @user, {PersonColumns("a.host_id")},
        {AreaRow.Columns.Replace("a.", "z.", StringComparison.Ordinal)}
        """;

    /// <summary>How many columns a card has.</summary>
    public const int CardWidth = 27;

    /// <summary>The joins of a card, after an activity <c>a</c>.</summary>
    public static readonly string CardJoins = $"""
        LEFT JOIN wecan.activity_members me ON me.activity_id = a.id AND me.user_id = @user
        LEFT JOIN wecan.activity_categories c ON c.code = a.category_code
        LEFT JOIN wecan.area_choices z ON z.code = a.area_code
        {PersonJoins("a.host_id")}
        """;

    /// <summary>The columns <see cref="ReadPerson"/> expects, from <see cref="PersonJoins"/>.</summary>
    public static string PersonColumns(string id) =>
        $"{id}, n.display_name, CASE WHEN o.shown THEN u.username END, p.storage_key";

    /// <summary>
    /// The joins that name a person of a group. The username and photo are left out while the person does not appear in
    /// People for the viewer, so a group shows only the display name of somebody hidden.
    /// </summary>
    public static string PersonJoins(string id) => $"""
        LEFT JOIN LATERAL (SELECT {id} = @user OR wecan.can_discover(@user, {id}) AS shown) o ON true
        LEFT JOIN wecan.users u ON u.id = {id}
        LEFT JOIN wecan.user_profiles n ON n.user_id = {id}
        LEFT JOIN LATERAL ({ShownPhoto.MainOf(id)}) p ON o.shown
        """;

    /// <summary>Reads a card whose columns start at the first one.</summary>
    public static ActivityCard ReadCard(NpgsqlDataReader reader, IPhotoStorage storage) => new(reader.GetGuid(0),
        reader.GetString(1), new Choice(reader.GetString(2), reader.GetString(3), reader.GetString(4)),
        AreaRow.Read(reader, 19), reader.GetFieldValue<DateTimeOffset>(5), reader.GetFieldValue<DateTimeOffset>(6),
        reader.GetString(7), ReadPerson(reader, 15, storage), reader.GetInt16(8), reader.GetInt32(9),
        (ActivityJoining)reader.GetInt16(10), (ActivityVisibility)reader.GetInt16(11),
        (ActivityState)reader.GetInt16(12),
        reader.IsDBNull(13) ? null : (ActivityMemberState)reader.GetInt16(13), reader.GetBoolean(14));

    /// <summary>Reads a person whose columns start at the given one.</summary>
    public static GroupPerson ReadPerson(NpgsqlDataReader reader, int start, IPhotoStorage storage) => new(
        reader.GetGuid(start), reader.GetString(start + 1),
        reader.IsDBNull(start + 2) ? null : reader.GetString(start + 2), ShownPhoto.Read(reader, start + 3, storage));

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
        DateTimeOffset EndsAt, int Capacity, ActivityJoining Joining, int Going)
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
                   1 + (SELECT count(*)::int FROM wecan.activity_members WHERE activity_id = a.id AND state = 2)
            FROM wecan.activities a WHERE a.id = @id AND a.removed_at IS NULL
            """, connection, transaction);
        command.Add("id", NpgsqlDbType.Uuid, activityId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new LockedActivity(reader.GetGuid(0), (ActivityState)reader.GetInt16(1),
                await reader.GetFieldValueAsync<DateTimeOffset>(2, cancellationToken),
                await reader.GetFieldValueAsync<DateTimeOffset>(3, cancellationToken), reader.GetInt16(4),
                (ActivityJoining)reader.GetInt16(5), reader.GetInt32(6))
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
    /// Tells every accepted member something about the activity. An earlier notification of the same kind is replaced. It
    /// names nobody, so it also reaches a member who is blocked by the host and still takes part.
    /// </summary>
    public static async Task TellMembersAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid activityId, NotificationKind kind, bool alsoHost, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            INSERT INTO wecan.outbox_events (kind, recipient_id, subject_id, is_withdrawal, created_at)
            SELECT @kind, p.id, @id, w.is_withdrawal, @now
            FROM (SELECT user_id AS id FROM wecan.activity_members WHERE activity_id = @id AND state = 2
                  UNION ALL SELECT host_id FROM wecan.activities WHERE id = @id AND @host) p
            CROSS JOIN (VALUES (true), (false)) w(is_withdrawal)
            ORDER BY w.is_withdrawal DESC, p.id
            """, connection, transaction);
        command.Add("kind", NpgsqlDbType.Smallint, (short)kind);
        command.Add("id", NpgsqlDbType.Uuid, activityId);
        command.Add("host", NpgsqlDbType.Boolean, alsoHost);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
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
