using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Activities.Activities;
using WeCan.Application.Features.Media.Storage;
using WeCan.Application.Features.Plans;
using WeCan.Application.Features.Plans.KeepPlanTime;
using WeCan.Application.Outcomes;
using WeCan.Application.Paging;
using WeCan.Domain.Features.Activities;
using WeCan.Domain.Features.Notifications;
using WeCan.Domain.Features.Plans;
using WeCan.Infrastructure.Features.Plans;
using WeCan.Infrastructure.Features.Profiles;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Activities.Activities;

/// <summary>Activities on their own role.</summary>
/// <remarks>
/// Locks are always taken in the same order: the caller's account, the caller's own turn, the other accounts, the pair,
/// the activity, its members, then the chat.
/// </remarks>
internal sealed class PostgresActivities(
    [FromKeyedServices(DependencyInjection.ActivitiesDatabase)] NpgsqlDataSource dataSource, IPhotoStorage storage)
    : IActivities, IPlanTimes
{
    /// <summary>The activities the job reads at once.</summary>
    private const int BatchSize = 200;

    public async Task<Outcome<Guid>> CreateAsync(Guid userId, ActivityPlan plan, Guid? clientId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(plan);
        now = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (!await DiscoveryAccountSql.LockAsync(connection, transaction, userId, cancellationToken))
        {
            return new Outcome<Guid>.Refused(new Refusal.NotEligible());
        }

        // New activities of one person take turns, so several at once cannot pass the limit.
        await DiscoveryAccountSql.TakeTurnAsync(connection, transaction, "activities", userId, cancellationToken);
        if (await FindSavedAsync(connection, transaction, userId, clientId, cancellationToken) is { } saved)
        {
            return new Outcome<Guid>.Done(saved);
        }

        // A draft can be written while the photo still waits for staff. Publishing needs it.
        var missing = await ProfileSetupSql.MissingAsync(connection, transaction, userId, needsPhoto: false,
            cancellationToken);
        if (missing.Count > 0)
        {
            return new Outcome<Guid>.Refused(new Refusal.Incomplete(missing));
        }

        if (await PlanSql.UnknownChoiceAsync(connection, transaction, userId, plan.CategoryCode, plan.AreaCode,
            plan.CommunityId, currentCommunityId: null, cancellationToken) is { } unknown)
        {
            return new Outcome<Guid>.Refused(unknown);
        }

        var place = await PlanSql.PlaceTextAsync(connection, transaction, new PlanPlace(plan.PlaceId, plan.AreaCode),
            plan.MeetingPlace, current: null, cancellationToken);
        if (place is Outcome<string?>.Refused notThere)
        {
            return new Outcome<Guid>.Refused(notThere.Reason);
        }

        plan = plan with { MeetingPlace = ((Outcome<string?>.Done)place).Value };

        if (await LimitEndsAsync(connection, transaction, userId, now, cancellationToken) is { } ends)
        {
            return new Outcome<Guid>.Refused(new Refusal.LimitReached(ends - now));
        }

        var id = Guid.CreateVersion7();
        await using (var command = new NpgsqlCommand("""
            INSERT INTO wecan.activities (id, host_id, title, description, category_code, area_code, starts_at, ends_at,
                                          time_zone, meeting_place, place_id, place_for_everyone, capacity, joining,
                                          visibility, community_id, cost_note, created_at, updated_at, client_id)
            VALUES (@id, @user, @title, @description, @category, @area, @starts, @ends, @zone, @place, @placeId,
                    @everyone, @capacity, @joining, @visibility, @community, @cost, @now, @now, @client)
            """, connection, transaction))
        {
            command.Add("user", NpgsqlDbType.Uuid, userId);
            command.Add("client", NpgsqlDbType.Uuid, (object?)clientId ?? DBNull.Value);
            AddPlan(command, id, plan, now);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return new Outcome<Guid>.Done(id);
    }

    public async Task<Outcome<PlanAllowance>> ReadAllowanceAsync(Guid userId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand($"""
            SELECT wecan.can_use_discovery(@user), {PlanSql.AllowanceColumns}
            FROM (SELECT created_at FROM wecan.activities WHERE host_id = @user AND created_at > @now - @window
                  ORDER BY created_at DESC LIMIT @most) recent
            """);
        return await PlanSql.ReadAllowanceAsync(command, userId, ActivityRules.CreatedPerWindow, ActivityRules.Window,
            now, (_, allowance) => allowance, cancellationToken);
    }

    public async Task<Refusal?> UpdateAsync(Guid userId, Guid activityId, ActivityPlan plan, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(plan);
        now = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (!await DiscoveryAccountSql.LockAsync(connection, transaction, userId, cancellationToken))
        {
            return new Refusal.NotEligible();
        }

        await ActivitySql.HoldPeopleAsync(connection, transaction, activityId, cancellationToken);
        if (await ActivitySql.LockAsync(connection, transaction, activityId, cancellationToken) is not { } activity
            || activity.HostId != userId)
        {
            return new Refusal.NotFound();
        }

        if (activity.State > ActivityState.Published)
        {
            return new Refusal.Conflict(ActivityConflicts.Closed);
        }

        var published = activity.State is ActivityState.Published;
        if (published && activity.StartsAt <= now)
        {
            return new Refusal.Conflict(ActivityConflicts.AlreadyStarted);
        }

        if (plan.Capacity < activity.Going)
        {
            return new Refusal.Conflict(ActivityConflicts.CapacityBelowMembers);
        }

        if (await PlanSql.UnknownChoiceAsync(connection, transaction, userId, plan.CategoryCode, plan.AreaCode,
            plan.CommunityId, activity.CommunityId, cancellationToken) is { } unknown)
        {
            return unknown;
        }

        var place = await PlanSql.PlaceTextAsync(connection, transaction, new PlanPlace(plan.PlaceId, plan.AreaCode),
            plan.MeetingPlace, activity.Place, cancellationToken);
        if (place is Outcome<string?>.Refused notThere)
        {
            return notThere.Reason;
        }

        plan = plan with { MeetingPlace = ((Outcome<string?>.Done)place).Value };

        var (moved, rescheduled) = await CompareAsync(connection, transaction, activityId, plan, cancellationToken);
        await using (var command = new NpgsqlCommand("""
            UPDATE wecan.activities
            SET title = @title, description = @description, category_code = @category, area_code = @area,
                starts_at = @starts, ends_at = @ends, time_zone = @zone, meeting_place = @place, place_id = @placeId,
                place_for_everyone = @everyone, capacity = @capacity, joining = @joining, visibility = @visibility,
                community_id = @community, cost_note = @cost, updated_at = greatest(updated_at, @now),
                reminder_at = CASE WHEN @rescheduled THEN @reminder ELSE reminder_at END
            WHERE id = @id
            """, connection, transaction))
        {
            AddPlan(command, activityId, plan, now);
            command.Add("rescheduled", NpgsqlDbType.Boolean, published && rescheduled);
            command.Add("reminder", NpgsqlDbType.TimestampTz,
                (object?)PlanTime.ReminderAt(plan.Time.StartsAt, now) ?? DBNull.Value);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        if (published && (moved || rescheduled))
        {
            await ActivitySql.TellMembersAsync(connection, transaction, activityId, NotificationKind.ActivityChanged,
                alsoHost: false, now, cancellationToken, PlanSql.Changes(moved, rescheduled));
            await using var chat = new NpgsqlCommand("SELECT wecan.close_group_chat(@id, @closes)", connection,
                transaction);
            chat.Add("id", NpgsqlDbType.Uuid, activityId);
            chat.Add("closes", NpgsqlDbType.TimestampTz,
                RegistrationSql.Truncate(plan.Time.EndsAt) + ActivityRules.ChatStaysOpen);
            await chat.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return null;
    }

    public async Task<Refusal?> PublishAsync(Guid userId, Guid activityId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        now = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (!await DiscoveryAccountSql.LockAsync(connection, transaction, userId, cancellationToken))
        {
            return new Refusal.NotEligible();
        }

        if (await ActivitySql.LockAsync(connection, transaction, activityId, cancellationToken) is not { } activity
            || activity.HostId != userId)
        {
            return new Refusal.NotFound();
        }

        if (activity.State is ActivityState.Published)
        {
            return null;
        }

        if (activity.State is not ActivityState.Draft)
        {
            return new Refusal.Conflict(ActivityConflicts.Closed);
        }

        if (activity.StartsAt <= now)
        {
            return new Refusal.Conflict(ActivityConflicts.AlreadyStarted);
        }

        var missing = await ProfileSetupSql.MissingAsync(connection, transaction, userId, needsPhoto: true,
            cancellationToken);
        if (missing.Count > 0)
        {
            return new Refusal.Incomplete(missing);
        }

        if (!await PlanSql.MayLinkAsync(connection, transaction, userId, activity.CommunityId, cancellationToken))
        {
            return new Refusal.Conflict(ActivityConflicts.NotInCommunity);
        }

        if (!await PlanSql.IsPlaceListedAsync(connection, transaction, activity.Place, cancellationToken))
        {
            return new Refusal.Conflict(ActivityConflicts.PlaceNotListed);
        }

        await using (var command = new NpgsqlCommand("""
            UPDATE wecan.activities
            SET state = @state, published_at = greatest(@now, created_at), reminder_at = @reminder WHERE id = @id;
            """, connection, transaction))
        {
            command.Add("state", NpgsqlDbType.Smallint, (short)ActivityState.Published);
            command.Add("now", NpgsqlDbType.TimestampTz, now);
            command.Add("reminder", NpgsqlDbType.TimestampTz,
                (object?)PlanTime.ReminderAt(activity.StartsAt, now) ?? DBNull.Value);
            command.Add("id", NpgsqlDbType.Uuid, activityId);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await using (var chat = new NpgsqlCommand("SELECT wecan.open_group_chat(@id, @user, @now, @closes)",
            connection, transaction))
        {
            chat.Add("id", NpgsqlDbType.Uuid, activityId);
            chat.Add("user", NpgsqlDbType.Uuid, userId);
            chat.Add("now", NpgsqlDbType.TimestampTz, now);
            chat.Add("closes", NpgsqlDbType.TimestampTz, activity.EndsAt + ActivityRules.ChatStaysOpen);
            await chat.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return null;
    }

    public async Task<Refusal?> CancelAsync(Guid userId, Guid activityId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        now = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (!await DiscoveryAccountSql.LockAsync(connection, transaction, userId, cancellationToken))
        {
            return new Refusal.NotEligible();
        }

        await ActivitySql.HoldPeopleAsync(connection, transaction, activityId, cancellationToken);
        if (await ActivitySql.LockAsync(connection, transaction, activityId, cancellationToken) is not { } activity
            || activity.HostId != userId)
        {
            return new Refusal.NotFound();
        }

        if (activity.State is ActivityState.Cancelled)
        {
            return null;
        }

        if (activity.State is ActivityState.Completed
            || (activity.State is ActivityState.Published && activity.EndsAt <= now))
        {
            return new Refusal.Conflict(ActivityConflicts.Closed);
        }

        await ActivitySql.CloseAsync(connection, transaction, activityId, ActivityState.Cancelled, now,
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return null;
    }

    public async Task<Outcome<ActivityDetails>> GetAsync(Guid userId, Guid activityId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand($"""
            SELECT {ActivitySql.CardColumns}, a.description, a.cost_note, a.meeting_place IS NOT NULL,
                   CASE WHEN a.host_id = @user OR me.state = 2 OR a.place_for_everyone THEN a.meeting_place END,
                   CASE WHEN a.host_id = @user OR me.state = 2 OR a.place_for_everyone
                        THEN wecan.shown_place(a.place_id) END,
                   a.place_for_everyone, h.id, {ActivitySql.Waiting}
            FROM (SELECT WHERE wecan.can_use_discovery(@user)) eligible
            LEFT JOIN LATERAL (
                SELECT a.id FROM wecan.activities a
                LEFT JOIN wecan.activity_members me ON me.activity_id = a.id AND me.user_id = @user
                WHERE a.id = @id AND {ActivitySql.Visible}) f ON true
            LEFT JOIN wecan.activities a ON a.id = f.id
            {ActivitySql.CardJoins}
            LEFT JOIN wecan.conversations h ON h.activity_id = a.id AND (a.host_id = @user OR me.state = 2)
            """);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("id", NpgsqlDbType.Uuid, activityId);
        command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(now));
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return new Outcome<ActivityDetails>.Refused(new Refusal.NotEligible());
        }

        const int Start = ActivitySql.CardWidth;
        return await reader.IsDBNullAsync(0, cancellationToken)
            ? new Outcome<ActivityDetails>.Refused(new Refusal.NotFound())
            : new Outcome<ActivityDetails>.Done(new ActivityDetails(ActivitySql.ReadCard(reader, storage),
                reader.GetString(Start),
                await reader.IsDBNullAsync(Start + 1, cancellationToken) ? null : reader.GetString(Start + 1),
                reader.GetBoolean(Start + 2),
                await reader.IsDBNullAsync(Start + 3, cancellationToken) ? null : reader.GetString(Start + 3),
                await reader.IsDBNullAsync(Start + 4, cancellationToken) ? null : reader.GetGuid(Start + 4),
                reader.GetBoolean(Start + 5),
                await reader.IsDBNullAsync(Start + 6, cancellationToken) ? null : reader.GetGuid(Start + 6))
            {
                Waiting = await reader.IsDBNullAsync(Start + 7, cancellationToken) ? null : reader.GetInt32(Start + 7)
            });
    }

    // The page is chosen first, so the details are read only for the activities it shows. The first row says that the
    // account may use Discovery, so an empty list and a refused account differ.
    public async Task<Outcome<Page<ActivityCard>>> BrowseAsync(Guid userId, PlanFilter filter, PageRequest page,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        // The page of a community shows its public activities, and to its members also those for them.
        var listed = filter.CommunityId is null
            ? "a.visibility = 1"
            : """
              a.community_id = @community
              AND EXISTS (SELECT FROM wecan.community_link(@user, a.host_id, a.community_id) l
                          WHERE a.visibility = 1 OR l.is_member)
              """;
        await using var command = dataSource.CreateCommand($"""
            SELECT {ActivitySql.CardColumns}
            FROM (SELECT WHERE wecan.can_use_discovery(@user)) eligible
            LEFT JOIN LATERAL (
                SELECT i.id FROM (
                    SELECT a.id, a.host_id, a.starts_at FROM wecan.activities a
                    WHERE a.state = {(short)ActivityState.Published} AND {listed}
                      AND a.starts_at > @now AND a.removed_at IS NULL
                      AND (@area::text IS NULL OR a.area_code = @area)
                      AND (@place::uuid IS NULL OR (a.place_id = @place AND a.place_for_everyone))
                      AND (cardinality(@categories) = 0 OR a.category_code = ANY(@categories))
                      AND (@text::text IS NULL OR a.search_words @@ wecan.search_query(@text))
                      AND (@from::timestamptz IS NULL OR a.starts_at >= @from)
                      AND (@to::timestamptz IS NULL OR a.starts_at < @to)
                      AND (@at::timestamptz IS NULL OR (a.starts_at, a.id) > (@at, @after))
                    ORDER BY a.starts_at, a.id
                    OFFSET 0
                ) i
                WHERE i.host_id = @user OR wecan.may_interact(@user, i.host_id)
                ORDER BY i.starts_at, i.id
                LIMIT @limit
            ) f ON true
            LEFT JOIN wecan.activities a ON a.id = f.id
            {ActivitySql.CardJoins}
            ORDER BY a.starts_at, a.id
            """);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(now));
        command.Add("area", NpgsqlDbType.Text, (object?)filter.AreaCode ?? DBNull.Value);
        command.Add("community", NpgsqlDbType.Uuid, (object?)filter.CommunityId ?? DBNull.Value);
        command.Add("place", NpgsqlDbType.Uuid, (object?)filter.PlaceId ?? DBNull.Value);
        command.Add("categories", NpgsqlDbType.Array | NpgsqlDbType.Text, filter.Categories.ToArray());
        command.Add("text", NpgsqlDbType.Text, (object?)filter.Text?.Value ?? DBNull.Value);
        command.Add("from", NpgsqlDbType.TimestampTz, (object?)filter.From ?? DBNull.Value);
        command.Add("to", NpgsqlDbType.TimestampTz, (object?)filter.To ?? DBNull.Value);
        command.Add("at", NpgsqlDbType.TimestampTz, (object?)page.After?.At ?? DBNull.Value);
        command.Add("after", NpgsqlDbType.Uuid, (object?)page.After?.Id ?? DBNull.Value);
        command.Add("limit", NpgsqlDbType.Integer, page.Fetch);
        return await ReadCardsAsync(command, cancellationToken) is { } items
            ? new Outcome<Page<ActivityCard>>.Done(page.ToPage(items, item => new PageCursor(item.StartsAt, item.Id)))
            : new Outcome<Page<ActivityCard>>.Refused(new Refusal.NotEligible());
    }

    public async Task<IReadOnlyList<ActivityCard>> FindAsync(Guid userId, IReadOnlyCollection<Guid> activityIds,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(activityIds);
        await using var command = dataSource.CreateCommand($"""
            SELECT {ActivitySql.CardColumns}
            FROM wecan.activities a
            {ActivitySql.CardJoins}
            WHERE a.id = ANY(@ids) AND {ActivitySql.Visible} AND wecan.can_use_discovery(@user)
            """);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("ids", NpgsqlDbType.Array | NpgsqlDbType.Uuid, activityIds.ToArray());
        command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(now));
        return await ReadCardsAsync(command, cancellationToken) ?? [];
    }

    public async Task<int> KeepTimeAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        now = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var handled = 0;
        List<Guid> due;
        do
        {
            due = await ReadDueAsync(connection, now, cancellationToken);
            foreach (var id in due)
            {
                await KeepOneAsync(connection, id, now, cancellationToken);
                handled++;
            }
        }
        while (due.Count == BatchSize);

        return handled;
    }

    public async Task<int> CleanUpAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var command = new NpgsqlCommand("""
            WITH leftovers AS (
                DELETE FROM wecan.activity_members m USING wecan.activities a
                WHERE a.id = m.activity_id AND a.state > 2 AND a.closed_at <= @before AND m.state <> 2
                RETURNING 1
            ), drafts AS (
                DELETE FROM wecan.activities WHERE state = 4 AND published_at IS NULL AND closed_at <= @before
                RETURNING 1
            )
            SELECT ((SELECT count(*) FROM leftovers) + (SELECT count(*) FROM drafts))::int
            """, connection);
        command.Add("before", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(now) - ActivityRules.LeftoversKeptFor);
        return (int)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    private static async Task<List<Guid>> ReadDueAsync(NpgsqlConnection connection, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT id FROM wecan.activities WHERE state = 2 AND (ends_at <= @now OR reminder_at <= @now)
            ORDER BY starts_at LIMIT @limit
            """, connection);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        command.Add("limit", NpgsqlDbType.Integer, BatchSize);
        var due = new List<Guid>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            due.Add(reader.GetGuid(0));
        }

        return due;
    }

    // Everything is asked again under the lock, because another server or the host may have been faster.
    private static async Task KeepOneAsync(NpgsqlConnection connection, Guid id, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await ActivitySql.HoldPeopleAsync(connection, transaction, id, cancellationToken);
        if (await ActivitySql.LockAsync(connection, transaction, id, cancellationToken)
            is { State: ActivityState.Published } activity)
        {
            if (activity.EndsAt <= now)
            {
                await ActivitySql.CloseAsync(connection, transaction, id, ActivityState.Completed, activity.EndsAt,
                    cancellationToken);
            }
            else if (await TakeReminderAsync(connection, transaction, id, now, cancellationToken)
                && activity.StartsAt > now)
            {
                await ActivitySql.TellMembersAsync(connection, transaction, id, NotificationKind.ActivityReminder,
                    alsoHost: true, now, cancellationToken);
            }
        }

        await transaction.CommitAsync(cancellationToken);
    }

    private static async Task<bool> TakeReminderAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid id, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            "UPDATE wecan.activities SET reminder_at = NULL WHERE id = @id AND reminder_at <= @now", connection,
            transaction);
        command.Add("id", NpgsqlDbType.Uuid, id);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        return await command.ExecuteNonQueryAsync(cancellationToken) == 1;
    }

    private static void AddPlan(NpgsqlCommand command, Guid id, ActivityPlan plan, DateTimeOffset now)
    {
        command.Add("id", NpgsqlDbType.Uuid, id);
        command.Add("title", NpgsqlDbType.Text, plan.Title);
        command.Add("description", NpgsqlDbType.Text, plan.Description);
        command.Add("category", NpgsqlDbType.Text, plan.CategoryCode);
        command.Add("area", NpgsqlDbType.Text, plan.AreaCode);
        command.Add("starts", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(plan.Time.StartsAt));
        command.Add("ends", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(plan.Time.EndsAt));
        command.Add("zone", NpgsqlDbType.Text, plan.Time.TimeZone);
        command.Add("place", NpgsqlDbType.Text, (object?)plan.MeetingPlace ?? DBNull.Value);
        command.Add("placeId", NpgsqlDbType.Uuid, (object?)plan.PlaceId ?? DBNull.Value);
        command.Add("everyone", NpgsqlDbType.Boolean, plan.PlaceForEveryone);
        command.Add("capacity", NpgsqlDbType.Smallint, (short)plan.Capacity);
        command.Add("joining", NpgsqlDbType.Smallint, (short)plan.Joining);
        command.Add("visibility", NpgsqlDbType.Smallint, (short)plan.Visibility);
        command.Add("community", NpgsqlDbType.Uuid, (object?)plan.CommunityId ?? DBNull.Value);
        command.Add("cost", NpgsqlDbType.Text, (object?)plan.CostNote ?? DBNull.Value);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
    }

    // What the members have to hear about: another place, or another time.
    private static async Task<(bool Moved, bool Rescheduled)> CompareAsync(NpgsqlConnection connection,
        NpgsqlTransaction transaction, Guid activityId, ActivityPlan plan, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT area_code <> @area OR meeting_place IS DISTINCT FROM @place
                   OR (@placeId IS NOT NULL AND place_id IS DISTINCT FROM @placeId),
                   starts_at <> @starts OR ends_at <> @ends
            FROM wecan.activities WHERE id = @id
            """, connection, transaction);
        command.Add("id", NpgsqlDbType.Uuid, activityId);
        command.Add("area", NpgsqlDbType.Text, plan.AreaCode);
        command.Add("place", NpgsqlDbType.Text, (object?)plan.MeetingPlace ?? DBNull.Value);
        command.Add("placeId", NpgsqlDbType.Uuid, (object?)plan.PlaceId ?? DBNull.Value);
        command.Add("starts", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(plan.Time.StartsAt));
        command.Add("ends", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(plan.Time.EndsAt));
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        await reader.ReadAsync(cancellationToken);
        return (reader.GetBoolean(0), reader.GetBoolean(1));
    }

    private static async Task<Guid?> FindSavedAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid userId, Guid? clientId, CancellationToken cancellationToken)
    {
        if (clientId is null)
        {
            return null;
        }

        await using var command = new NpgsqlCommand(
            "SELECT id FROM wecan.activities WHERE host_id = @user AND client_id = @client", connection, transaction);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("client", NpgsqlDbType.Uuid, clientId.Value);
        return await command.ExecuteScalarAsync(cancellationToken) as Guid?;
    }

    // The limit is reached while its last allowed activity is younger than the window, and ends when that one leaves it.
    private static async Task<DateTimeOffset?> LimitEndsAsync(NpgsqlConnection connection,
        NpgsqlTransaction transaction, Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT created_at + @window FROM wecan.activities WHERE host_id = @user AND created_at > @now - @window
            ORDER BY created_at DESC OFFSET @before LIMIT 1
            """, connection, transaction);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        command.Add("window", NpgsqlDbType.Interval, ActivityRules.Window);
        command.Add("before", NpgsqlDbType.Integer, ActivityRules.CreatedPerWindow - 1);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? await reader.GetFieldValueAsync<DateTimeOffset>(0, cancellationToken)
            : null;
    }

    private async Task<List<ActivityCard>?> ReadCardsAsync(NpgsqlCommand command, CancellationToken cancellationToken)
    {
        List<ActivityCard>? items = null;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            items ??= [];
            if (!await reader.IsDBNullAsync(0, cancellationToken))
            {
                items.Add(ActivitySql.ReadCard(reader, storage));
            }
        }

        return items;
    }
}
