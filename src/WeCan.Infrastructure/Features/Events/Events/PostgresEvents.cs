using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Events.Events;
using WeCan.Application.Features.Media.Storage;
using WeCan.Application.Features.Plans;
using WeCan.Application.Features.Plans.KeepPlanTime;
using WeCan.Application.Outcomes;
using WeCan.Application.Paging;
using WeCan.Domain.Features.Events;
using WeCan.Domain.Features.Notifications;
using WeCan.Domain.Features.Plans;
using WeCan.Domain.Features.Safety;
using WeCan.Infrastructure.Features.Media.Covers;
using WeCan.Infrastructure.Features.Plans;
using WeCan.Infrastructure.Features.Profiles;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Events.Events;

/// <summary>Events on their own role.</summary>
/// <remarks>
/// Locks are always taken in the same order: the caller's account, the caller's own turn, the other accounts, the event,
/// then its registrations. The role cannot change the state of an event: functions do, and decide what staff check.
/// </remarks>
internal sealed class PostgresEvents(
    [FromKeyedServices(DependencyInjection.EventsDatabase)] NpgsqlDataSource dataSource, IPhotoStorage storage)
    : IEvents, IPlanTimes
{
    /// <summary>The events the job reads at once.</summary>
    private const int BatchSize = 200;

    public async Task<Outcome<Guid>> CreateAsync(Guid userId, EventPlan plan, Guid? clientId, DateTimeOffset now,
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

        // New events of one person take turns, so several at once cannot pass the limit.
        await DiscoveryAccountSql.TakeTurnAsync(connection, transaction, "events", userId, cancellationToken);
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
            plan.Venue, current: null, cancellationToken);
        if (place is Outcome<string?>.Refused notThere)
        {
            return new Outcome<Guid>.Refused(notThere.Reason);
        }

        plan = plan with { Venue = ((Outcome<string?>.Done)place).Value };

        if (await LimitEndsAsync(connection, transaction, userId, now, cancellationToken) is { } ends)
        {
            return new Outcome<Guid>.Refused(new Refusal.LimitReached(ends - now));
        }

        var id = Guid.CreateVersion7();
        await using (var command = new NpgsqlCommand("""
            INSERT INTO wecan.events (id, organizer_id, title, description, category_code, area_code, starts_at, ends_at,
                                      time_zone, venue, place_id, online_link, capacity, registration_ends_at,
                                      visibility, community_id, created_at, updated_at, client_id)
            VALUES (@id, @user, @title, @description, @category, @area, @starts, @ends, @zone, @venue, @placeId,
                    @link, @capacity, @registration, @visibility, @community, @now, @now, @client)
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

    public async Task<Outcome<EventAllowance>> ReadAllowanceAsync(Guid userId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand($"""
            SELECT wecan.can_use_discovery(@user), {PlanSql.AllowanceColumns}, wecan.checks_events_of(@user)
            FROM (SELECT created_at FROM wecan.events WHERE organizer_id = @user AND created_at > @now - @window
                  ORDER BY created_at DESC LIMIT @most) recent
            """);
        return await PlanSql.ReadAllowanceAsync(command, userId, EventRules.CreatedPerWindow, EventRules.Window, now,
            (reader, allowance) => new EventAllowance(allowance, reader.GetBoolean(PlanSql.AllowanceWidth)),
            cancellationToken);
    }

    public async Task<Outcome<ChangedContent>> UpdateAsync(Guid userId, Guid eventId, EventPlan plan,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(plan);
        now = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (!await DiscoveryAccountSql.LockAsync(connection, transaction, userId, cancellationToken))
        {
            return NotChanged(new Refusal.NotEligible());
        }

        await EventSql.HoldPeopleAsync(connection, transaction, eventId, cancellationToken);
        if (await EventSql.LockAsync(connection, transaction, eventId, cancellationToken) is not { } item
            || item.OrganizerId != userId)
        {
            return NotChanged(new Refusal.NotFound());
        }

        if (ChangeRefusal(item, plan, now) is { } conflict)
        {
            return NotChanged(new Refusal.Conflict(conflict));
        }

        if (await PlanSql.UnknownChoiceAsync(connection, transaction, userId, plan.CategoryCode, plan.AreaCode,
            plan.CommunityId, item.CommunityId, cancellationToken) is { } unknown)
        {
            return NotChanged(unknown);
        }

        var place = await PlanSql.PlaceTextAsync(connection, transaction, new PlanPlace(plan.PlaceId, plan.AreaCode),
            plan.Venue, item.Place, cancellationToken);
        if (place is Outcome<string?>.Refused notThere)
        {
            return NotChanged(notThere.Reason);
        }

        plan = plan with { Venue = ((Outcome<string?>.Done)place).Value };

        // Others keep seeing what staff approved, and the rest applies at once. A draft changes as a whole.
        var published = item.State is EventState.Published;
        var atOnce = published
            ? await EventChangeSql.AtOnceAsync(connection, transaction, eventId, plan, cancellationToken)
            : plan;
        var (moved, rescheduled) = await CompareAsync(connection, transaction, eventId, atOnce, cancellationToken);
        await using (var command = new NpgsqlCommand("""
            UPDATE wecan.events
            SET title = @title, description = @description, category_code = @category, area_code = @area,
                starts_at = @starts, ends_at = @ends, time_zone = @zone, venue = @venue, place_id = @placeId,
                online_link = @link, capacity = @capacity, registration_ends_at = @registration, visibility = @visibility,
                community_id = @community, updated_at = greatest(updated_at, @now),
                reminder_at = CASE WHEN @rescheduled THEN @reminder ELSE reminder_at END
            WHERE id = @id
            """, connection, transaction))
        {
            AddPlan(command, eventId, atOnce, now);
            command.Add("rescheduled", NpgsqlDbType.Boolean, published && rescheduled);
            command.Add("reminder", NpgsqlDbType.TimestampTz,
                (object?)PlanTime.ReminderAt(plan.Time.StartsAt, now) ?? DBNull.Value);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        if (published && (moved || rescheduled))
        {
            await EventSql.TellRegisteredAsync(connection, transaction, eventId, NotificationKind.EventChanged,
                alsoOrganizer: false, now, cancellationToken, PlanSql.Changes(moved, rescheduled));
        }

        var waits = atOnce != plan;
        if (waits)
        {
            await EventChangeSql.ProposeAsync(connection, transaction, eventId, plan, now, cancellationToken);
        }
        else if (published)
        {
            await ContentChangeSql.WithdrawAsync(connection, transaction, ReportTarget.Event, eventId, cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return new Outcome<ChangedContent>.Done(new ChangedContent(EventCodes.Code(item.State), waits));
    }

    public async Task<Outcome<EventState>> PublishAsync(Guid userId, Guid eventId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        now = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (!await DiscoveryAccountSql.LockAsync(connection, transaction, userId, cancellationToken))
        {
            return Refused(new Refusal.NotEligible());
        }

        if (await EventSql.LockAsync(connection, transaction, eventId, cancellationToken) is not { } item
            || item.OrganizerId != userId)
        {
            return Refused(new Refusal.NotFound());
        }

        if (item.State is EventState.Waiting or EventState.Published)
        {
            return new Outcome<EventState>.Done(item.State);
        }

        if (item.State is not EventState.Draft)
        {
            return Refused(new Refusal.Conflict(EventConflicts.Closed));
        }

        if (item.StartsAt <= now)
        {
            return Refused(new Refusal.Conflict(EventConflicts.AlreadyStarted));
        }

        var missing = await ProfileSetupSql.MissingAsync(connection, transaction, userId, needsPhoto: true,
            cancellationToken);
        if (missing.Count > 0)
        {
            return Refused(new Refusal.Incomplete(missing));
        }

        if (!await PlanSql.MayLinkAsync(connection, transaction, userId, item.CommunityId, cancellationToken))
        {
            return Refused(new Refusal.Conflict(EventConflicts.NotInCommunity));
        }

        if (!await PlanSql.IsPlaceListedAsync(connection, transaction, item.Place, cancellationToken))
        {
            return Refused(new Refusal.Conflict(EventConflicts.PlaceNotListed));
        }

        // The database knows whether staff trust the organizer already. Otherwise the event waits for their check.
        var state = await OpenAsync(connection, transaction, eventId, now, cancellationToken)
            ? EventState.Published
            : EventState.Waiting;
        if (state is EventState.Waiting)
        {
            await SendToStaffAsync(connection, transaction, eventId, now, cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return new Outcome<EventState>.Done(state);
    }

    public async Task<Refusal?> CancelAsync(Guid userId, Guid eventId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        now = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (!await DiscoveryAccountSql.LockAsync(connection, transaction, userId, cancellationToken))
        {
            return new Refusal.NotEligible();
        }

        await EventSql.HoldPeopleAsync(connection, transaction, eventId, cancellationToken);
        if (await EventSql.LockAsync(connection, transaction, eventId, cancellationToken) is not { } item
            || item.OrganizerId != userId)
        {
            return new Refusal.NotFound();
        }

        if (item.State is EventState.Cancelled)
        {
            return null;
        }

        if (item.IsOver(now))
        {
            return new Refusal.Conflict(EventConflicts.Closed);
        }

        await EventSql.CloseAsync(connection, transaction, eventId, EventState.Cancelled, now, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return null;
    }

    public async Task<Outcome<EventDetails>> GetAsync(Guid userId, Guid eventId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand($"""
            SELECT {EventSql.CardColumns}, e.description, e.venue, wecan.shown_place(e.place_id),
                   CASE WHEN e.organizer_id = @user OR me.state = 1 THEN e.online_link END,
                   CASE WHEN e.organizer_id = @user THEN e.refusal END,
                   CASE WHEN e.organizer_id = @user
                        THEN wecan.waiting_change({(short)ReportTarget.Event}::smallint, e.id) END, {CoverSql.NewColumns}
            FROM (SELECT WHERE wecan.can_use_discovery(@user)) eligible
            LEFT JOIN LATERAL (
                SELECT e.id FROM wecan.events e
                LEFT JOIN wecan.event_registrations me ON me.event_id = e.id AND me.user_id = @user
                WHERE e.id = @id AND {EventSql.Visible}) f ON true
            LEFT JOIN wecan.events e ON e.id = f.id
            {EventSql.CardJoins}
            {CoverSql.NewOf("e.id", "e.organizer_id = @user")}
            """);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("id", NpgsqlDbType.Uuid, eventId);
        command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(now));
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return new Outcome<EventDetails>.Refused(new Refusal.NotEligible());
        }

        const int Start = EventSql.CardWidth;
        return await reader.IsDBNullAsync(0, cancellationToken)
            ? new Outcome<EventDetails>.Refused(new Refusal.NotFound())
            : new Outcome<EventDetails>.Done(new EventDetails(EventSql.ReadCard(reader, storage),
                reader.GetString(Start), Text(Start + 1),
                await reader.IsDBNullAsync(Start + 2, cancellationToken) ? null : reader.GetGuid(Start + 2),
                Text(Start + 3), Text(Start + 4), ContentChangeSql.Read<EventChange>(reader, Start + 5),
                CoverSql.ReadNew(reader, Start + 6, storage)));

        string? Text(int column) => reader.IsDBNull(column) ? null : reader.GetString(column);
    }

    // The page is chosen first, so the details are read only for the events it shows. The first row says that the account
    // may use Discovery, so an empty list and a refused account differ.
    public async Task<Outcome<Page<EventCard>>> BrowseAsync(Guid userId, PlanFilter filter, PageRequest page,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        // The page of a community shows its public events, and to its members also those for them.
        var listed = filter.CommunityId is null
            ? "e.visibility = 1"
            : """
              e.community_id = @community
              AND EXISTS (SELECT FROM wecan.community_link(@user, e.organizer_id, e.community_id) l
                          WHERE e.visibility = 1 OR l.is_member)
              """;
        await using var command = dataSource.CreateCommand($"""
            SELECT {EventSql.CardColumns}
            FROM (SELECT WHERE wecan.can_use_discovery(@user)) eligible
            LEFT JOIN LATERAL (
                SELECT i.id FROM (
                    SELECT e.id, e.organizer_id, e.starts_at FROM wecan.events e
                    WHERE e.state = {(short)EventState.Published} AND {listed}
                      AND e.starts_at > @now
                      AND (@area::text IS NULL OR e.area_code = @area)
                      AND (@place::uuid IS NULL OR e.place_id = @place)
                      AND (cardinality(@categories) = 0 OR e.category_code = ANY(@categories))
                      AND (@text::text IS NULL OR e.search_words @@ wecan.search_query(@text))
                      AND (@from::timestamptz IS NULL OR e.starts_at >= @from)
                      AND (@to::timestamptz IS NULL OR e.starts_at < @to)
                      AND (@at::timestamptz IS NULL OR (e.starts_at, e.id) > (@at, @after))
                    ORDER BY e.starts_at, e.id
                    OFFSET 0
                ) i
                WHERE i.organizer_id = @user OR wecan.may_interact(@user, i.organizer_id)
                ORDER BY i.starts_at, i.id
                LIMIT @limit
            ) f ON true
            LEFT JOIN wecan.events e ON e.id = f.id
            {EventSql.CardJoins}
            ORDER BY e.starts_at, e.id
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
            ? new Outcome<Page<EventCard>>.Done(page.ToPage(items, item => new PageCursor(item.StartsAt, item.Id)))
            : new Outcome<Page<EventCard>>.Refused(new Refusal.NotEligible());
    }

    public async Task<IReadOnlyList<EventCard>> FindAsync(Guid userId, IReadOnlyCollection<Guid> eventIds,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(eventIds);
        await using var command = dataSource.CreateCommand($"""
            SELECT {EventSql.CardColumns}
            FROM wecan.events e
            {EventSql.CardJoins}
            WHERE e.id = ANY(@ids) AND {EventSql.Visible} AND wecan.can_use_discovery(@user)
            """);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("ids", NpgsqlDbType.Array | NpgsqlDbType.Uuid, eventIds.ToArray());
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
        await using var command = dataSource.CreateCommand("""
            WITH leftovers AS (
                DELETE FROM wecan.event_registrations r USING wecan.events e
                WHERE e.id = r.event_id AND e.state > 3 AND e.closed_at <= @before AND r.state <> 1
                RETURNING 1
            ), drafts AS (
                DELETE FROM wecan.events WHERE state = 5 AND published_at IS NULL AND closed_at <= @before RETURNING 1
            )
            SELECT ((SELECT count(*) FROM leftovers) + (SELECT count(*) FROM drafts))::int
            """);
        command.Add("before", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(now) - EventRules.LeftoversKeptFor);
        return (int)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    private static Outcome<EventState>.Refused Refused(Refusal reason) => new(reason);

    private static Outcome<ChangedContent>.Refused NotChanged(Refusal reason) => new(reason);

    // What staff look at stays as it was sent, and what has started stays as people know it.
    private static string? ChangeRefusal(EventSql.LockedEvent item, EventPlan plan, DateTimeOffset now) =>
        item.State is EventState.Waiting ? EventConflicts.WaitingForCheck
        : item.State > EventState.Published ? EventConflicts.Closed
        : item.State is EventState.Published && item.StartsAt <= now ? EventConflicts.AlreadyStarted
        : plan.Capacity < item.Registered ? EventConflicts.CapacityBelowRegistered
        : null;

    private static async Task<bool> OpenAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid eventId,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("SELECT wecan.publish_event(@id, @now)", connection, transaction);
        command.Add("id", NpgsqlDbType.Uuid, eventId);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        return (bool)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    private static async Task SendToStaffAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid eventId,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand($"""
            SELECT wecan.send_check({(short)ReportTarget.Event}::smallint, e.id, e.organizer_id, {EventChangeSql.Copy},
                                    @now)
            FROM wecan.events e JOIN wecan.events v ON v.id = e.id
            {EventChangeSql.CopyJoins}
            WHERE e.id = @id
            """, connection, transaction);
        command.Add("id", NpgsqlDbType.Uuid, eventId);
        EventChangeSql.AddVisibilities(command);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task<List<Guid>> ReadDueAsync(NpgsqlConnection connection, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT id FROM wecan.events
            WHERE (state = 3 AND (ends_at <= @now OR reminder_at <= @now)) OR (state = 2 AND starts_at <= @now)
               OR (state = 3 AND starts_at <= @now AND wecan.waiting_change(11::smallint, id) IS NOT NULL)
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

    // Everything is asked again under the lock, because another server, staff or the organizer may have been faster.
    private static async Task KeepOneAsync(NpgsqlConnection connection, Guid id, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await EventSql.HoldPeopleAsync(connection, transaction, id, cancellationToken);
        var item = await EventSql.LockAsync(connection, transaction, id, cancellationToken);
        if (item is { State: EventState.Waiting })
        {
            await using var expire = new NpgsqlCommand("SELECT wecan.expire_event_check(@id, @now)", connection,
                transaction);
            expire.Add("id", NpgsqlDbType.Uuid, id);
            expire.Add("now", NpgsqlDbType.TimestampTz, now);
            await expire.ExecuteNonQueryAsync(cancellationToken);
        }
        else if (item is { State: EventState.Published } && item.EndsAt <= now)
        {
            await EventSql.CloseAsync(connection, transaction, id, EventState.Completed, item.EndsAt, cancellationToken);
        }
        else if (item is { State: EventState.Published } && item.StartsAt <= now)
        {
            await TakeReminderAsync(connection, transaction, id, now, cancellationToken);
            await using var expire = new NpgsqlCommand("SELECT wecan.expire_event_change(@id, @now)", connection,
                transaction);
            expire.Add("id", NpgsqlDbType.Uuid, id);
            expire.Add("now", NpgsqlDbType.TimestampTz, now);
            await expire.ExecuteNonQueryAsync(cancellationToken);
        }
        else if (item is { State: EventState.Published }
            && await TakeReminderAsync(connection, transaction, id, now, cancellationToken))
        {
            await EventSql.TellRegisteredAsync(connection, transaction, id, NotificationKind.EventReminder,
                alsoOrganizer: true, now, cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    private static async Task<bool> TakeReminderAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid id, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            "UPDATE wecan.events SET reminder_at = NULL WHERE id = @id AND reminder_at <= @now", connection, transaction);
        command.Add("id", NpgsqlDbType.Uuid, id);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        return await command.ExecuteNonQueryAsync(cancellationToken) == 1;
    }

    private static void AddPlan(NpgsqlCommand command, Guid id, EventPlan plan, DateTimeOffset now)
    {
        command.Add("id", NpgsqlDbType.Uuid, id);
        command.Add("title", NpgsqlDbType.Text, plan.Title);
        command.Add("description", NpgsqlDbType.Text, plan.Description);
        command.Add("category", NpgsqlDbType.Text, plan.CategoryCode);
        command.Add("area", NpgsqlDbType.Text, plan.AreaCode);
        command.Add("starts", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(plan.Time.StartsAt));
        command.Add("ends", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(plan.Time.EndsAt));
        command.Add("zone", NpgsqlDbType.Text, plan.Time.TimeZone);
        command.Add("venue", NpgsqlDbType.Text, (object?)plan.Venue ?? DBNull.Value);
        command.Add("placeId", NpgsqlDbType.Uuid, (object?)plan.PlaceId ?? DBNull.Value);
        command.Add("link", NpgsqlDbType.Text, (object?)plan.OnlineLink?.Value ?? DBNull.Value);
        command.Add("capacity", NpgsqlDbType.Smallint, (short)plan.Capacity);
        command.Add("registration", NpgsqlDbType.TimestampTz,
            plan.RegistrationEndsAt is { } ends ? RegistrationSql.Truncate(ends) : DBNull.Value);
        command.Add("visibility", NpgsqlDbType.Smallint, (short)plan.Visibility);
        command.Add("community", NpgsqlDbType.Uuid, (object?)plan.CommunityId ?? DBNull.Value);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
    }

    // What registered people have to hear about at once: another place, or another time. A new link waits for staff.
    private static async Task<(bool Moved, bool Rescheduled)> CompareAsync(NpgsqlConnection connection,
        NpgsqlTransaction transaction, Guid eventId, EventPlan plan, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT area_code <> @area OR venue IS DISTINCT FROM @venue
                   OR (@placeId IS NOT NULL AND place_id IS DISTINCT FROM @placeId),
                   starts_at <> @starts OR ends_at <> @ends
            FROM wecan.events WHERE id = @id
            """, connection, transaction);
        command.Add("id", NpgsqlDbType.Uuid, eventId);
        command.Add("area", NpgsqlDbType.Text, plan.AreaCode);
        command.Add("venue", NpgsqlDbType.Text, (object?)plan.Venue ?? DBNull.Value);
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
            "SELECT id FROM wecan.events WHERE organizer_id = @user AND client_id = @client", connection, transaction);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("client", NpgsqlDbType.Uuid, clientId.Value);
        return await command.ExecuteScalarAsync(cancellationToken) as Guid?;
    }

    // The limit is reached while its last allowed event is younger than the window, and ends when that one leaves it.
    private static async Task<DateTimeOffset?> LimitEndsAsync(NpgsqlConnection connection,
        NpgsqlTransaction transaction, Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT created_at + @window FROM wecan.events WHERE organizer_id = @user AND created_at > @now - @window
            ORDER BY created_at DESC OFFSET @before LIMIT 1
            """, connection, transaction);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        command.Add("window", NpgsqlDbType.Interval, EventRules.Window);
        command.Add("before", NpgsqlDbType.Integer, EventRules.CreatedPerWindow - 1);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? await reader.GetFieldValueAsync<DateTimeOffset>(0, cancellationToken)
            : null;
    }

    private async Task<List<EventCard>?> ReadCardsAsync(NpgsqlCommand command, CancellationToken cancellationToken)
    {
        List<EventCard>? items = null;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            items ??= [];
            if (!await reader.IsDBNullAsync(0, cancellationToken))
            {
                items.Add(EventSql.ReadCard(reader, storage));
            }
        }

        return items;
    }
}
