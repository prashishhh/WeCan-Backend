using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Activities.Activities;
using WeCan.Application.Features.Activities.Members;
using WeCan.Application.Features.Media.Storage;
using WeCan.Application.Outcomes;
using WeCan.Application.Paging;
using WeCan.Domain.Features.Activities;
using WeCan.Domain.Features.Notifications;
using WeCan.Infrastructure.Features.Notifications;
using WeCan.Infrastructure.Features.Profiles;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Activities.Members;

/// <summary>The people of an activity, on the role of Activities.</summary>
/// <remarks>
/// Locks are always taken in the same order: the caller's account, the other account, the pair, the activity, its
/// members, then the chat.
/// </remarks>
internal sealed class PostgresActivityMembers(
    [FromKeyedServices(DependencyInjection.ActivitiesDatabase)] NpgsqlDataSource dataSource, IPhotoStorage storage)
    : IActivityMembers
{
    public async Task<Outcome<ActivityMemberState>> JoinAsync(Guid userId, Guid activityId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        now = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (!await DiscoveryAccountSql.LockAsync(connection, transaction, userId, cancellationToken))
        {
            return Refused(new Refusal.NotEligible());
        }

        var missing = await ProfileSetupSql.MissingAsync(connection, transaction, userId, needsPhoto: true,
            cancellationToken);
        if (missing.Count > 0)
        {
            return Refused(new Refusal.Incomplete(missing));
        }

        if (await ActivitySql.FindHostAsync(connection, transaction, activityId, cancellationToken) is not { } hostId)
        {
            return Refused(new Refusal.NotFound());
        }

        if (hostId == userId)
        {
            return Refused(new Refusal.Conflict(ActivityConflicts.AlreadyMember));
        }

        await DiscoveryAccountSql.LockPairAsync(connection, transaction, userId, hostId, cancellationToken);
        if (await ActivitySql.LockAsync(connection, transaction, activityId, cancellationToken) is not { } activity
            || !await SeesAsync(connection, transaction, userId, activityId, now, cancellationToken))
        {
            return Refused(new Refusal.NotFound());
        }

        var member = await FindAsync(connection, transaction, activityId, userId, cancellationToken);
        if (member?.State is ActivityMemberState.Accepted)
        {
            return new Outcome<ActivityMemberState>.Done(ActivityMemberState.Accepted);
        }

        if (JoinRefusal(activity, member, now) is { } conflict)
        {
            return Refused(new Refusal.Conflict(conflict));
        }

        // An invitation is the host's answer already.
        var state = member?.State is ActivityMemberState.Invited || activity.Joining is ActivityJoining.Open
            ? ActivityMemberState.Accepted
            : ActivityMemberState.Pending;
        if (state != member?.State)
        {
            await EnterAsync(connection, transaction, activityId, activity, userId, member, state, now,
                cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        return new Outcome<ActivityMemberState>.Done(state);
    }

    public async Task<Refusal?> LeaveAsync(Guid userId, Guid activityId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        now = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (!await DiscoveryAccountSql.LockAsync(connection, transaction, userId, cancellationToken))
        {
            return new Refusal.NotEligible();
        }

        if (await ActivitySql.FindHostAsync(connection, transaction, activityId, cancellationToken) is not { } hostId)
        {
            return new Refusal.NotFound();
        }

        await DiscoveryAccountSql.LockPairAsync(connection, transaction, userId, hostId, cancellationToken);
        if (await ActivitySql.LockAsync(connection, transaction, activityId, cancellationToken) is not { } activity)
        {
            return new Refusal.NotFound();
        }

        if (hostId == userId)
        {
            return new Refusal.Conflict(ActivityConflicts.HostCannotLeave);
        }

        switch ((await FindAsync(connection, transaction, activityId, userId, cancellationToken))?.State)
        {
            case ActivityMemberState.Withdrawn:
                return null;
            case var state and (ActivityMemberState.Accepted or ActivityMemberState.Pending
                or ActivityMemberState.Invited):
                if (IsOver(activity, now))
                {
                    return new Refusal.Conflict(ActivityConflicts.Closed);
                }

                await ExitAsync(connection, transaction, activityId, hostId, userId, state.Value,
                    ActivityMemberState.Withdrawn, now, cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return null;
            default:
                return new Refusal.NotFound();
        }
    }

    public async Task<Refusal?> InviteAsync(Guid userId, Guid activityId, Guid otherId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        now = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (!await DiscoveryAccountSql.LockAsync(connection, transaction, userId, cancellationToken))
        {
            return new Refusal.NotEligible();
        }

        await DiscoveryAccountSql.LockPairAsync(connection, transaction, userId, otherId, cancellationToken);
        if (await LockOwnAsync(connection, transaction, userId, activityId, cancellationToken) is not { } activity)
        {
            return new Refusal.NotFound();
        }

        if (activity.State is ActivityState.Draft)
        {
            return new Refusal.Conflict(ActivityConflicts.NotPublished);
        }

        if (IsOver(activity, now) || activity.StartsAt <= now)
        {
            return new Refusal.Conflict(IsOver(activity, now)
                ? ActivityConflicts.Closed
                : ActivityConflicts.AlreadyStarted);
        }

        if (!await AreConnectedAsync(connection, transaction, userId, otherId, cancellationToken))
        {
            return new Refusal.NotFound();
        }

        // One invitation for each person, so a refusal is respected.
        var member = await FindAsync(connection, transaction, activityId, otherId, cancellationToken);
        switch (member)
        {
            case { State: ActivityMemberState.Invited }:
                return null;
            case { State: ActivityMemberState.Accepted }:
                return new Refusal.Conflict(ActivityConflicts.AlreadyMember);
            case { State: ActivityMemberState.Pending }:
                return new Refusal.Conflict(ActivityConflicts.RequestWaiting);
            case { WasInvited: true }:
                return new Refusal.Conflict(ActivityConflicts.AlreadyInvited);
        }

        await using (var command = new NpgsqlCommand("""
            INSERT INTO wecan.activity_members (activity_id, user_id, state, created_at, invited_at)
            VALUES (@activity, @user, @state, @now, @now)
            ON CONFLICT (activity_id, user_id) DO UPDATE SET state = @state, invited_at = @now, closed_at = NULL
            """, connection, transaction))
        {
            command.Add("activity", NpgsqlDbType.Uuid, activityId);
            command.Add("user", NpgsqlDbType.Uuid, otherId);
            command.Add("state", NpgsqlDbType.Smallint, (short)ActivityMemberState.Invited);
            command.Add("now", NpgsqlDbType.TimestampTz, now);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await Outbox.AddAsync(connection, transaction, NotificationKind.ActivityInvited, otherId, userId, activityId, now,
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return null;
    }

    public async Task<Refusal?> DecideAsync(Guid userId, Guid activityId, Guid otherId, HostDecision decision,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        now = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (!await DiscoveryAccountSql.LockAsync(connection, transaction, userId, cancellationToken))
        {
            return new Refusal.NotEligible();
        }

        await DiscoveryAccountSql.LockPairAsync(connection, transaction, userId, otherId, cancellationToken);
        if (await LockOwnAsync(connection, transaction, userId, activityId, cancellationToken) is not { } activity
            || await FindAsync(connection, transaction, activityId, otherId, cancellationToken) is not { } member)
        {
            return new Refusal.NotFound();
        }

        var wanted = decision switch
        {
            HostDecision.Accept => ActivityMemberState.Accepted,
            HostDecision.Decline => ActivityMemberState.Declined,
            HostDecision.Remove => ActivityMemberState.Removed,
            _ => throw new ArgumentOutOfRangeException(nameof(decision), decision, "Unknown decision.")
        };
        if (member.State == wanted)
        {
            return null;
        }

        if (DecisionRefusal(activity, member, decision, now) is { } conflict)
        {
            return new Refusal.Conflict(conflict);
        }

        if (decision is not HostDecision.Accept)
        {
            await ExitAsync(connection, transaction, activityId, userId, otherId, member.State, wanted, now,
                cancellationToken);
            if (member.State is not ActivityMemberState.Invited)
            {
                await Outbox.AddAsync(connection, transaction, NotificationKind.ActivityDeclined, otherId,
                    actorId: null, activityId, now, cancellationToken);
            }
        }
        else if (await MayInteractAsync(connection, transaction, userId, otherId, cancellationToken))
        {
            await EnterAsync(connection, transaction, activityId, activity, otherId, member, wanted, now,
                cancellationToken);
            await Outbox.AddAsync(connection, transaction, NotificationKind.ActivityAccepted, otherId, userId,
                activityId, now, cancellationToken);
        }
        else
        {
            return new Refusal.NotFound();
        }

        await transaction.CommitAsync(cancellationToken);
        return null;
    }

    // The first row says that the account may use Discovery and whether the caller may see this list, so an empty list
    // and a refusal differ.
    public async Task<Outcome<Page<ActivityMember>>> ListAsync(Guid userId, Guid activityId, ActivityMemberState state,
        PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        await using var command = dataSource.CreateCommand($"""
            SELECT allowed.may_see, f.since, {ActivitySql.PersonColumns("f.user_id")}
            FROM (SELECT EXISTS (
                      SELECT FROM wecan.activities a
                      WHERE a.id = @activity AND a.removed_at IS NULL
                        AND (a.host_id = @user
                             OR (@state = 2 AND EXISTS (SELECT FROM wecan.activity_members me
                                                        WHERE me.activity_id = a.id AND me.user_id = @user
                                                          AND me.state = 2)))) AS may_see
                  WHERE wecan.can_use_discovery(@user)) allowed
            LEFT JOIN LATERAL (
                SELECT * FROM (
                    SELECT m.user_id, CASE m.state WHEN 2 THEN m.joined_at WHEN 6 THEN m.invited_at
                                                   ELSE m.created_at END AS since
                    FROM wecan.activity_members m WHERE m.activity_id = @activity AND m.state = @state) l
                WHERE @at::timestamptz IS NULL OR (l.since, l.user_id) < (@at, @after)
                ORDER BY l.since DESC, l.user_id DESC
                LIMIT @limit
            ) f ON allowed.may_see
            {ActivitySql.PersonJoins("f.user_id")}
            ORDER BY f.since DESC, f.user_id DESC
            """);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("activity", NpgsqlDbType.Uuid, activityId);
        command.Add("state", NpgsqlDbType.Smallint, (short)state);
        command.Add("at", NpgsqlDbType.TimestampTz, (object?)page.After?.At ?? DBNull.Value);
        command.Add("after", NpgsqlDbType.Uuid, (object?)page.After?.Id ?? DBNull.Value);
        command.Add("limit", NpgsqlDbType.Integer, page.Fetch);
        List<ActivityMember>? items = null;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            if (!reader.GetBoolean(0))
            {
                return new Outcome<Page<ActivityMember>>.Refused(new Refusal.NotFound());
            }

            items ??= [];
            if (!await reader.IsDBNullAsync(1, cancellationToken))
            {
                items.Add(new ActivityMember(ActivitySql.ReadPerson(reader, 2, storage), state,
                    await reader.GetFieldValueAsync<DateTimeOffset>(1, cancellationToken)));
            }
        }

        return items is null
            ? new Outcome<Page<ActivityMember>>.Refused(new Refusal.NotEligible())
            : new Outcome<Page<ActivityMember>>.Done(
                page.ToPage(items, item => new PageCursor(item.Since, item.Person.UserId)));
    }

    /// <summary>The stored row about one person.</summary>
    private sealed record MemberRow(ActivityMemberState State, int Asked, bool WasInvited);

    private static Outcome<ActivityMemberState>.Refused Refused(Refusal reason) => new(reason);

    private static bool IsOver(ActivitySql.LockedActivity activity, DateTimeOffset now) =>
        activity.State is not ActivityState.Published || activity.EndsAt <= now;

    private static string? JoinRefusal(ActivitySql.LockedActivity activity, MemberRow? member, DateTimeOffset now)
    {
        if (activity.StartsAt <= now)
        {
            return ActivityConflicts.AlreadyStarted;
        }

        if (member?.State is ActivityMemberState.Pending && activity.Joining is ActivityJoining.Approval)
        {
            return null;
        }

        // The host's word stands until they invite the person.
        if (member?.State is ActivityMemberState.Declined or ActivityMemberState.Removed
            || (member?.State is ActivityMemberState.Withdrawn && member.Asked >= ActivityRules.RequestsPerActivity))
        {
            return ActivityConflicts.RequestClosed;
        }

        return activity.IsFull ? ActivityConflicts.Full : null;
    }

    private static string? DecisionRefusal(ActivitySql.LockedActivity activity, MemberRow member,
        HostDecision decision, DateTimeOffset now)
    {
        if (IsOver(activity, now))
        {
            return ActivityConflicts.Closed;
        }

        var fits = decision is HostDecision.Remove
            ? member.State is ActivityMemberState.Accepted or ActivityMemberState.Invited
            : member.State is ActivityMemberState.Pending;
        if (!fits)
        {
            return ActivityConflicts.RequestClosed;
        }

        if (decision is not HostDecision.Accept)
        {
            return null;
        }

        return activity.StartsAt <= now ? ActivityConflicts.AlreadyStarted
            : activity.IsFull ? ActivityConflicts.Full
            : null;
    }

    // Takes a seat or starts to wait for one, with the notifications this begins or ends.
    private static async Task EnterAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid activityId,
        ActivitySql.LockedActivity activity, Guid userId, MemberRow? member, ActivityMemberState state,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        var firstToWait = state is ActivityMemberState.Pending
            && !await ActivitySql.AnybodyWaitsAsync(connection, transaction, activityId, cancellationToken);
        await using (var command = new NpgsqlCommand($"""
            INSERT INTO wecan.activity_members AS m (activity_id, user_id, state, asked_count, created_at, joined_at)
            VALUES (@activity, @user, @state, 1, @now, @joined)
            ON CONFLICT (activity_id, user_id) DO UPDATE
            SET state = @state, joined_at = @joined, closed_at = NULL,
                asked_count = m.asked_count
                    + CASE WHEN m.state = {(short)ActivityMemberState.Withdrawn} THEN 1 ELSE 0 END
            """, connection, transaction))
        {
            command.Add("activity", NpgsqlDbType.Uuid, activityId);
            command.Add("user", NpgsqlDbType.Uuid, userId);
            command.Add("state", NpgsqlDbType.Smallint, (short)state);
            command.Add("now", NpgsqlDbType.TimestampTz, now);
            command.Add("joined", NpgsqlDbType.TimestampTz,
                state is ActivityMemberState.Accepted ? (object)now : DBNull.Value);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        if (state is ActivityMemberState.Accepted)
        {
            await ChangeChatAsync(connection, transaction, "SELECT wecan.join_group_chat(@activity, @user, @now)",
                activityId, userId, now, cancellationToken);
        }

        if (firstToWait)
        {
            await Outbox.AddAsync(connection, transaction, NotificationKind.ActivityRequested, activity.HostId,
                actorId: null, activityId, now, cancellationToken);
        }

        await WithdrawNoticeAsync(connection, transaction, activityId, activity.HostId, userId, member?.State, now,
            cancellationToken);
    }

    private static async Task ExitAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid activityId,
        Guid hostId, Guid userId, ActivityMemberState from, ActivityMemberState to, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using (var command = new NpgsqlCommand("""
            UPDATE wecan.activity_members SET state = @state, closed_at = greatest(@now, created_at)
            WHERE activity_id = @activity AND user_id = @user
            """, connection, transaction))
        {
            command.Add("activity", NpgsqlDbType.Uuid, activityId);
            command.Add("user", NpgsqlDbType.Uuid, userId);
            command.Add("state", NpgsqlDbType.Smallint, (short)to);
            command.Add("now", NpgsqlDbType.TimestampTz, now);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        if (from is ActivityMemberState.Accepted)
        {
            await ChangeChatAsync(connection, transaction, "SELECT wecan.leave_group_chat(@activity, @user, @now)",
                activityId, userId, now, cancellationToken);
        }

        await WithdrawNoticeAsync(connection, transaction, activityId, hostId, userId, from, now, cancellationToken);
    }

    // A request that no longer waits is taken back from the host, and an answered invitation from the person.
    private static async Task WithdrawNoticeAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid activityId, Guid hostId, Guid userId, ActivityMemberState? from, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (from is ActivityMemberState.Pending)
        {
            await ActivitySql.WithdrawRequestNoticeAsync(connection, transaction, activityId, hostId, now,
                cancellationToken);
        }
        else if (from is ActivityMemberState.Invited)
        {
            await Outbox.WithdrawAsync(connection, transaction, NotificationKind.ActivityInvited, userId, activityId,
                now, cancellationToken);
        }
    }

    private static async Task ChangeChatAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, string change,
        Guid activityId, Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
#pragma warning disable CA2100 // The statement is one of the two constants above. Every value is a parameter.
        await using var command = new NpgsqlCommand(change, connection, transaction);
#pragma warning restore CA2100
        command.Add("activity", NpgsqlDbType.Uuid, activityId);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    // An activity of somebody else does not exist for the actions of a host.
    private static async Task<ActivitySql.LockedActivity?> LockOwnAsync(NpgsqlConnection connection,
        NpgsqlTransaction transaction, Guid userId, Guid activityId, CancellationToken cancellationToken) =>
        await ActivitySql.LockAsync(connection, transaction, activityId, cancellationToken) is { } activity
            && activity.HostId == userId
            ? activity
            : null;

    private static async Task<bool> SeesAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid userId,
        Guid activityId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand($"""
            SELECT EXISTS (SELECT FROM wecan.activities a
                           LEFT JOIN wecan.activity_members me ON me.activity_id = a.id AND me.user_id = @user
                           WHERE a.id = @id AND {ActivitySql.Visible})
            """, connection, transaction);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("id", NpgsqlDbType.Uuid, activityId);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        return (bool)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    private static async Task<MemberRow?> FindAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid activityId, Guid userId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT state, asked_count, invited_at IS NOT NULL FROM wecan.activity_members
            WHERE activity_id = @activity AND user_id = @user FOR UPDATE
            """, connection, transaction);
        command.Add("activity", NpgsqlDbType.Uuid, activityId);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new MemberRow((ActivityMemberState)reader.GetInt16(0), reader.GetInt16(1), reader.GetBoolean(2))
            : null;
    }

    private static async Task<bool> AreConnectedAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid userId, Guid otherId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT wecan.may_interact(@user, @other)
                   AND EXISTS (SELECT FROM wecan.connections WHERE status = 2 AND low_id = least(@user, @other)
                                 AND high_id = greatest(@user, @other))
            """, connection, transaction);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("other", NpgsqlDbType.Uuid, otherId);
        return (bool)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    private static async Task<bool> MayInteractAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid userId, Guid otherId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("SELECT wecan.may_interact(@user, @other)", connection, transaction);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("other", NpgsqlDbType.Uuid, otherId);
        return (bool)(await command.ExecuteScalarAsync(cancellationToken))!;
    }
}
