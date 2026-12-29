using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Media.Storage;
using WeCan.Application.Features.Opportunities.Applications;
using WeCan.Application.Features.Opportunities.Opportunities;
using WeCan.Application.Features.Plans;
using WeCan.Application.Features.Plans.KeepPlanTime;
using WeCan.Application.Features.Profiles.ChoiceLists;
using WeCan.Application.Outcomes;
using WeCan.Application.Paging;
using WeCan.Domain.Features.Chat;
using WeCan.Domain.Features.Notifications;
using WeCan.Domain.Features.Opportunities;
using WeCan.Domain.Features.Plans;
using WeCan.Domain.Features.Safety;
using WeCan.Infrastructure.Features.Notifications;
using WeCan.Infrastructure.Features.Plans;
using WeCan.Infrastructure.Features.Profiles;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Opportunities;

/// <summary>Listings on the role of Opportunities.</summary>
/// <remarks>
/// Locks are always taken in the same order: the caller's account, the caller's own turn, then the listing. The role
/// cannot change the state of a listing: functions do, and nothing goes public without staff.
/// </remarks>
internal sealed class PostgresOpportunities(
    [FromKeyedServices(DependencyInjection.OpportunitiesDatabase)] NpgsqlDataSource dataSource, IPhotoStorage storage)
    : IOpportunities, IPlanTimes
{
    /// <summary>The listings the job reads at once.</summary>
    private const int BatchSize = 200;

    public Task<Outcome<IReadOnlyList<Choice>>> CategoriesAsync(Guid userId, CancellationToken cancellationToken) =>
        ListAsync("""
            SELECT c.code, c.name_en, c.name_ne
            FROM (SELECT WHERE wecan.can_use_discovery(@user)) eligible
            LEFT JOIN wecan.opportunity_categories c ON c.is_active
            ORDER BY c.name_en
            """, userId, cancellationToken);

    public Task<Outcome<IReadOnlyList<Choice>>> SkillsAsync(Guid userId, CancellationToken cancellationToken) =>
        ListAsync("""
            SELECT k.code, k.name_en, k.name_ne
            FROM (SELECT WHERE wecan.can_use_discovery(@user)) eligible
            LEFT JOIN wecan.skills k ON k.is_active
            ORDER BY k.name_en
            """, userId, cancellationToken);

    public async Task<Outcome<Guid>> CreateAsync(Guid userId, Listing listing, Guid? clientId,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(listing);
        now = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (!await DiscoveryAccountSql.LockAsync(connection, transaction, userId, cancellationToken))
        {
            return new Outcome<Guid>.Refused(new Refusal.NotEligible());
        }

        // New listings of one person take turns, so several at once cannot pass the limit.
        await DiscoveryAccountSql.TakeTurnAsync(connection, transaction, "opportunities", userId, cancellationToken);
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

        if (await UnknownChoiceAsync(connection, transaction, userId, listing, currentCommunityId: null,
            cancellationToken) is { } unknown)
        {
            return new Outcome<Guid>.Refused(unknown);
        }

        if (await LimitEndsAsync(connection, transaction, userId, now, cancellationToken) is { } ends)
        {
            return new Outcome<Guid>.Refused(new Refusal.LimitReached(ends - now));
        }

        var id = Guid.CreateVersion7();
        await using (var command = new NpgsqlCommand("""
            INSERT INTO wecan.opportunities (id, publisher_id, title, description, category_code, arrangement, area_code,
                                             community_id, deadline_at, created_at, updated_at,
                                             client_id)
            VALUES (@id, @user, @title, @description, @category, @arrangement, @area, @community, @deadline, @now, @now,
                    @client)
            """, connection, transaction))
        {
            command.Add("user", NpgsqlDbType.Uuid, userId);
            command.Add("client", NpgsqlDbType.Uuid, (object?)clientId ?? DBNull.Value);
            AddListing(command, id, listing, now);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await SetSkillsAsync(connection, transaction, id, listing.Skills, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new Outcome<Guid>.Done(id);
    }

    public async Task<Outcome<PlanAllowance>> ReadAllowanceAsync(Guid userId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand($"""
            SELECT wecan.can_use_discovery(@user), {PlanSql.AllowanceColumns}
            FROM (SELECT created_at FROM wecan.opportunities WHERE publisher_id = @user AND created_at > @now - @window
                  ORDER BY created_at DESC LIMIT @most) recent
            """);
        return await PlanSql.ReadAllowanceAsync(command, userId, OpportunityRules.CreatedPerWindow,
            OpportunityRules.Window, now, (_, allowance) => allowance, cancellationToken);
    }

    public async Task<Outcome<ChangedContent>> UpdateAsync(Guid userId, Guid opportunityId, Listing listing,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(listing);
        now = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (!await DiscoveryAccountSql.LockAsync(connection, transaction, userId, cancellationToken))
        {
            return NotChanged(new Refusal.NotEligible());
        }

        if (await LockOwnAsync(connection, transaction, userId, opportunityId, cancellationToken) is not { } item)
        {
            return NotChanged(new Refusal.NotFound());
        }

        // What staff look at stays as it was sent.
        if (item.State is OpportunityState.Waiting || item.IsOver(now))
        {
            return NotChanged(new Refusal.Conflict(item.State is OpportunityState.Waiting
                ? OpportunityConflicts.WaitingForCheck
                : OpportunityConflicts.Closed));
        }

        if (await UnknownChoiceAsync(connection, transaction, userId, listing, item.CommunityId, cancellationToken)
            is { } unknown)
        {
            return NotChanged(unknown);
        }

        // Without a deadline the usual time counts, which can be over already for one that was public long ago.
        var closesAt = listing.Deadline is { } deadline
            ? RegistrationSql.Truncate(deadline)
            : item.PublishedAt + OpportunityRules.OpenFor;
        if (closesAt <= now)
        {
            return NotChanged(new Refusal.Invalid("deadline"));
        }

        // Others keep seeing what staff approved, and the rest applies at once. A draft changes as a whole.
        var published = item.State is OpportunityState.Published;
        var (atOnce, waits) = published
            ? await OpportunityChangeSql.SplitAsync(connection, transaction, opportunityId, listing, cancellationToken)
            : (listing, false);
        await ChangeAsync(connection, transaction, opportunityId, atOnce, closesAt, now, cancellationToken);
        if (waits)
        {
            await OpportunityChangeSql.ProposeAsync(connection, transaction, opportunityId, listing, now,
                cancellationToken);
        }
        else if (published)
        {
            await ContentChangeSql.WithdrawAsync(connection, transaction, ReportTarget.Opportunity, opportunityId,
                cancellationToken);
        }
        else
        {
            await SetSkillsAsync(connection, transaction, opportunityId, listing.Skills, cancellationToken);
        }

        if (published && closesAt != item.ClosesAt)
        {
            await Outbox.WithdrawAsync(connection, transaction, NotificationKind.OpportunityClosing, userId,
                opportunityId, now, cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return new Outcome<ChangedContent>.Done(new ChangedContent(OpportunityCodes.Code(item.State), waits));
    }

    public async Task<Outcome<OpportunityState>> PublishAsync(Guid userId, Guid opportunityId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        now = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (!await DiscoveryAccountSql.LockAsync(connection, transaction, userId, cancellationToken))
        {
            return Refused(new Refusal.NotEligible());
        }

        if (await LockOwnAsync(connection, transaction, userId, opportunityId, cancellationToken) is not { } item)
        {
            return Refused(new Refusal.NotFound());
        }

        if (item.IsOver(now))
        {
            return Refused(new Refusal.Conflict(OpportunityConflicts.Closed));
        }

        if (item.State is not OpportunityState.Draft)
        {
            return new Outcome<OpportunityState>.Done(item.State);
        }

        if (item.ClosesAt <= now)
        {
            return Refused(new Refusal.Conflict(OpportunityConflicts.DeadlinePassed));
        }

        var missing = await ProfileSetupSql.MissingAsync(connection, transaction, userId, needsPhoto: true,
            cancellationToken);
        if (missing.Count > 0)
        {
            return Refused(new Refusal.Incomplete(missing));
        }

        if (!await PlanSql.MayLinkAsync(connection, transaction, userId, item.CommunityId, cancellationToken))
        {
            return Refused(new Refusal.Conflict(OpportunityConflicts.NotInCommunity));
        }

        await SendToStaffAsync(connection, transaction, opportunityId, now, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new Outcome<OpportunityState>.Done(OpportunityState.Waiting);
    }

    public async Task<Refusal?> CloseAsync(Guid userId, Guid opportunityId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        now = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (!await DiscoveryAccountSql.LockAsync(connection, transaction, userId, cancellationToken))
        {
            return new Refusal.NotEligible();
        }

        if (await LockOwnAsync(connection, transaction, userId, opportunityId, cancellationToken) is not { } item)
        {
            return new Refusal.NotFound();
        }

        // One that is over takes no applications either, so there is nothing to refuse.
        if (item.State <= OpportunityState.Published)
        {
            await OpportunitySql.CloseAsync(connection, transaction, opportunityId, OpportunityState.Closed, now,
                cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        return null;
    }

    public async Task<Outcome<OpportunityDetails>> GetAsync(Guid userId, Guid opportunityId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand($"""
            SELECT {OpportunitySql.CardColumns}, l.description, l.deadline_at,
                   CASE WHEN l.publisher_id = @user THEN l.refusal END, m.id, m.state, t.conversation_id,
                   CASE WHEN l.publisher_id = @user
                        THEN wecan.waiting_change({(short)ReportTarget.Opportunity}::smallint, l.id) END,
                   m.introduction, m.applied_at,
                   CASE WHEN l.publisher_id = @user THEN {OpportunitySql.Waiting} END
            FROM (SELECT WHERE wecan.can_use_discovery(@user)) eligible
            LEFT JOIN wecan.opportunities l ON l.id = @id AND {OpportunitySql.Visible}
            {OpportunitySql.CardJoins}
            LEFT JOIN wecan.opportunity_applications m ON m.opportunity_id = l.id AND m.applicant_id = @user
            LEFT JOIN wecan.conversation_links t ON t.kind = {(short)ChatLinkKind.Application} AND t.source_id = m.id
            """);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("id", NpgsqlDbType.Uuid, opportunityId);
        command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(now));
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return new Outcome<OpportunityDetails>.Refused(new Refusal.NotEligible());
        }

        const int Start = OpportunitySql.CardWidth;
        return await reader.IsDBNullAsync(0, cancellationToken)
            ? new Outcome<OpportunityDetails>.Refused(new Refusal.NotFound())
            : new Outcome<OpportunityDetails>.Done(new OpportunityDetails(OpportunitySql.ReadCard(reader, storage),
                reader.GetString(Start), OpportunitySql.ReadTime(reader, Start + 1),
                await reader.IsDBNullAsync(Start + 2, cancellationToken) ? null : reader.GetString(Start + 2),
                ContentChangeSql.Read<OpportunityChange>(reader, Start + 6),
                await reader.IsDBNullAsync(Start + 3, cancellationToken)
                    ? null
                    : new OwnApplication(reader.GetGuid(Start + 3), (ApplicationState)reader.GetInt16(Start + 4),
                        await reader.IsDBNullAsync(Start + 5, cancellationToken) ? null : reader.GetGuid(Start + 5),
                        await reader.IsDBNullAsync(Start + 7, cancellationToken) ? null : reader.GetString(Start + 7),
                        await reader.GetFieldValueAsync<DateTimeOffset>(Start + 8, cancellationToken)))
            {
                Waiting = await reader.IsDBNullAsync(Start + 9, cancellationToken) ? null : reader.GetInt32(Start + 9)
            });
    }

    // The page is chosen first, so the details are read only for the listings it shows. The first row says that the
    // account may use Discovery, so an empty list and a refused account differ.
    public async Task<Outcome<Page<OpportunityCard>>> BrowseAsync(Guid userId, OpportunityFilter filter,
        PageRequest page, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        await using var command = dataSource.CreateCommand($"""
            SELECT {OpportunitySql.CardColumns}
            FROM (SELECT WHERE wecan.can_use_discovery(@user)) eligible
            LEFT JOIN LATERAL (
                SELECT i.id FROM (
                    SELECT l.id, l.publisher_id, l.published_at FROM wecan.opportunities l
                    WHERE l.state = {(short)OpportunityState.Published} AND l.closes_at > @now
                      AND (@community::uuid IS NULL
                           OR (l.community_id = @community
                               AND EXISTS (SELECT FROM wecan.community_link(@user, l.publisher_id, l.community_id))))
                      AND (@area::text IS NULL OR l.area_code = @area OR (@everywhere AND l.area_code IS NULL))
                      AND (cardinality(@arrangements) = 0 OR l.arrangement = ANY(@arrangements))
                      AND (cardinality(@categories) = 0 OR l.category_code = ANY(@categories))
                      AND (@text::text IS NULL OR l.search_words @@ wecan.search_query(@text))
                      AND (cardinality(@skills) = 0
                           OR EXISTS (SELECT FROM wecan.opportunity_skills w
                                      WHERE w.opportunity_id = l.id AND w.skill_code = ANY(@skills)))
                      AND (@at::timestamptz IS NULL OR (l.published_at, l.id) < (@at, @after))
                    ORDER BY l.published_at DESC, l.id DESC
                    OFFSET 0
                ) i
                WHERE i.publisher_id = @user OR wecan.may_interact(@user, i.publisher_id)
                ORDER BY i.published_at DESC, i.id DESC
                LIMIT @limit
            ) f ON true
            LEFT JOIN wecan.opportunities l ON l.id = f.id
            {OpportunitySql.CardJoins}
            ORDER BY l.published_at DESC, l.id DESC
            """);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(now));
        command.Add("community", NpgsqlDbType.Uuid, (object?)filter.CommunityId ?? DBNull.Value);
        command.Add("area", NpgsqlDbType.Text, (object?)filter.AreaCode ?? DBNull.Value);
        command.Add("everywhere", NpgsqlDbType.Boolean, filter.OrWithoutArea);
        command.Add("arrangements", NpgsqlDbType.Array | NpgsqlDbType.Smallint, Matching(filter.Arrangement));
        command.Add("categories", NpgsqlDbType.Array | NpgsqlDbType.Text, filter.Categories.ToArray());
        command.Add("text", NpgsqlDbType.Text, (object?)filter.Text?.Value ?? DBNull.Value);
        command.Add("skills", NpgsqlDbType.Array | NpgsqlDbType.Text, filter.Skills.ToArray());
        command.Add("at", NpgsqlDbType.TimestampTz, (object?)page.After?.At ?? DBNull.Value);
        command.Add("after", NpgsqlDbType.Uuid, (object?)page.After?.Id ?? DBNull.Value);
        command.Add("limit", NpgsqlDbType.Integer, page.Fetch);
        return await ReadCardsAsync(command, cancellationToken) is { } items
            ? new Outcome<Page<OpportunityCard>>.Done(
                page.ToPage(items, item => new PageCursor(item.PublishedAt!.Value, item.Id)))
            : new Outcome<Page<OpportunityCard>>.Refused(new Refusal.NotEligible());
    }

    public async Task<IReadOnlyList<OpportunityCard>> FindAsync(Guid userId, IReadOnlyCollection<Guid> opportunityIds,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(opportunityIds);
        await using var command = dataSource.CreateCommand($"""
            SELECT {OpportunitySql.CardColumns}
            FROM wecan.opportunities l
            {OpportunitySql.CardJoins}
            WHERE l.id = ANY(@ids) AND {OpportunitySql.Visible} AND wecan.can_use_discovery(@user)
            """);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("ids", NpgsqlDbType.Array | NpgsqlDbType.Uuid, opportunityIds.ToArray());
        command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(now));
        return await ReadCardsAsync(command, cancellationToken) ?? [];
    }

    public async Task<int> KeepTimeAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        now = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var handled = 0;
        List<(Guid Id, Guid PublisherId)> due;
        do
        {
            due = await ReadDueAsync(connection, now, cancellationToken);
            foreach (var (id, publisherId) in due)
            {
                await KeepOneAsync(connection, id, publisherId, now, cancellationToken);
                handled++;
            }
        }
        while (due.Count == BatchSize);

        return handled;
    }

    public async Task<int> CleanUpAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        // What still waits is withdrawn first, which also takes back the notification of the publisher.
        await using var command = dataSource.CreateCommand($"""
            SELECT wecan.withdraw_applications(l.id, NULL, @now) FROM wecan.opportunities l
            WHERE l.closed_at <= @before
              AND EXISTS (SELECT FROM wecan.opportunity_applications a
                          WHERE a.opportunity_id = l.id AND a.state = {(short)ApplicationState.Pending});
            DELETE FROM wecan.opportunity_applications a USING wecan.opportunities l
            WHERE l.id = a.opportunity_id AND l.closed_at <= @before AND a.state <> {(short)ApplicationState.Accepted};
            DELETE FROM wecan.opportunities
            WHERE state = {(short)OpportunityState.Closed} AND published_at IS NULL AND closed_at <= @before
            """);
        command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(now));
        command.Add("before", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(now) - OpportunityRules.LeftoversKeptFor);
        return await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static Outcome<OpportunityState>.Refused Refused(Refusal reason) => new(reason);

    private static Outcome<ChangedContent>.Refused NotChanged(Refusal reason) => new(reason);

    // A listing that allows both fits a person who wants either.
    private static short[] Matching(WorkArrangement? wanted) => wanted switch
    {
        null => [],
        WorkArrangement.Both => [(short)WorkArrangement.Both],
        { } one => [(short)one, (short)WorkArrangement.Both]
    };

    // A listing of somebody else does not exist for the actions of a publisher.
    private static async Task<OpportunitySql.LockedListing?> LockOwnAsync(NpgsqlConnection connection,
        NpgsqlTransaction transaction, Guid userId, Guid opportunityId, CancellationToken cancellationToken) =>
        await OpportunitySql.LockAsync(connection, transaction, opportunityId, cancellationToken) is { } item
            && item.PublisherId == userId
                ? item
                : null;

    // The first of the choices that the person cannot make, or null. The community that the listing names already may
    // stay, so somebody who left it can still correct the text.
    private static async Task<Refusal?> UnknownChoiceAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid userId, Listing listing, Guid? currentCommunityId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT CASE
                WHEN NOT EXISTS (SELECT FROM wecan.opportunity_categories WHERE is_active AND code = @category)
                    THEN 'category'
                WHEN (SELECT count(*) FROM wecan.skills WHERE is_active AND code = ANY(@skills)) <> cardinality(@skills)
                    THEN 'skills'
                WHEN @area IS NOT NULL
                     AND NOT EXISTS (SELECT FROM wecan.area_choices WHERE is_active AND code = @area) THEN 'areaCode'
            END
            """, connection, transaction);
        command.Add("category", NpgsqlDbType.Text, listing.CategoryCode);
        command.Add("skills", NpgsqlDbType.Array | NpgsqlDbType.Text, listing.Skills.ToArray());
        command.Add("area", NpgsqlDbType.Text, (object?)listing.AreaCode ?? DBNull.Value);
        if (await command.ExecuteScalarAsync(cancellationToken) is string field)
        {
            return new Refusal.Invalid(field);
        }

        return listing.CommunityId == currentCommunityId
            || await PlanSql.MayLinkAsync(connection, transaction, userId, listing.CommunityId, cancellationToken)
                ? null
                : new Refusal.Invalid("communityId");
    }

    private static async Task ChangeAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid id, Listing listing, DateTimeOffset? closesAt, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            UPDATE wecan.opportunities
            SET title = @title, description = @description, category_code = @category, arrangement = @arrangement,
                area_code = @area, community_id = @community, deadline_at = @deadline,
                updated_at = greatest(updated_at, @now),
                reminder_at = CASE WHEN state = 3 AND closes_at <> @closes THEN @reminder ELSE reminder_at END
            WHERE id = @id
            """, connection, transaction);
        AddListing(command, id, listing, now);
        command.Add("closes", NpgsqlDbType.TimestampTz, (object?)closesAt ?? DBNull.Value);
        command.Add("reminder", NpgsqlDbType.TimestampTz,
            closesAt is { } at && PlanTime.ReminderAt(at, now) is { } reminder ? reminder : DBNull.Value);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task SetSkillsAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid id,
        IReadOnlyList<string> skills, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            DELETE FROM wecan.opportunity_skills WHERE opportunity_id = @id AND skill_code <> ALL(@skills);
            INSERT INTO wecan.opportunity_skills (opportunity_id, skill_code) SELECT @id, unnest(@skills)
            ON CONFLICT DO NOTHING
            """, connection, transaction);
        command.Add("id", NpgsqlDbType.Uuid, id);
        command.Add("skills", NpgsqlDbType.Array | NpgsqlDbType.Text, skills.ToArray());
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task SendToStaffAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid id,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand($"""
            SELECT wecan.send_check({(short)ReportTarget.Opportunity}::smallint, l.id, l.publisher_id,
                                    {OpportunityChangeSql.Copy}, @now)
            FROM wecan.opportunities l CROSS JOIN ({OpportunityChangeSql.Stored}) v
            {OpportunityChangeSql.CopyJoins}
            WHERE l.id = @id
            """, connection, transaction);
        command.Add("id", NpgsqlDbType.Uuid, id);
        OpportunityChangeSql.AddArrangements(command);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task<List<(Guid Id, Guid PublisherId)>> ReadDueAsync(NpgsqlConnection connection,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT id, publisher_id FROM wecan.opportunities
            WHERE (state IN (2, 3) AND closes_at <= @now) OR (state = 3 AND reminder_at <= @now)
            ORDER BY closes_at LIMIT @limit
            """, connection);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        command.Add("limit", NpgsqlDbType.Integer, BatchSize);
        var due = new List<(Guid, Guid)>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            due.Add((reader.GetGuid(0), reader.GetGuid(1)));
        }

        return due;
    }

    // Everything is asked again under the lock, because another server, staff or the publisher may have been faster.
    private static async Task KeepOneAsync(NpgsqlConnection connection, Guid id, Guid publisherId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using (var hold = new NpgsqlCommand("SELECT wecan.hold_account(@user)", connection, transaction))
        {
            hold.Add("user", NpgsqlDbType.Uuid, publisherId);
            await hold.ExecuteNonQueryAsync(cancellationToken);
        }

        var item = await OpportunitySql.LockAsync(connection, transaction, id, cancellationToken);
        if (item is { State: OpportunityState.Waiting })
        {
            await using var expire = new NpgsqlCommand("SELECT wecan.expire_opportunity_check(@id, @now)", connection,
                transaction);
            expire.Add("id", NpgsqlDbType.Uuid, id);
            expire.Add("now", NpgsqlDbType.TimestampTz, now);
            await expire.ExecuteNonQueryAsync(cancellationToken);
        }
        else if (item is { State: OpportunityState.Published } && item.ClosesAt <= now)
        {
            await OpportunitySql.CloseAsync(connection, transaction, id, OpportunityState.Expired, item.ClosesAt.Value,
                cancellationToken);
        }
        else if (item is { State: OpportunityState.Published }
            && await TakeReminderAsync(connection, transaction, id, now, cancellationToken))
        {
            await Outbox.AddAsync(connection, transaction, NotificationKind.OpportunityClosing, publisherId,
                actorId: null, id, now, cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    private static async Task<bool> TakeReminderAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid id, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            "UPDATE wecan.opportunities SET reminder_at = NULL WHERE id = @id AND reminder_at <= @now", connection,
            transaction);
        command.Add("id", NpgsqlDbType.Uuid, id);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        return await command.ExecuteNonQueryAsync(cancellationToken) == 1;
    }

    private static void AddListing(NpgsqlCommand command, Guid id, Listing listing, DateTimeOffset now)
    {
        command.Add("id", NpgsqlDbType.Uuid, id);
        command.Add("title", NpgsqlDbType.Text, listing.Title);
        command.Add("description", NpgsqlDbType.Text, listing.Description);
        command.Add("category", NpgsqlDbType.Text, listing.CategoryCode);
        command.Add("arrangement", NpgsqlDbType.Smallint, (short)listing.Arrangement);
        command.Add("area", NpgsqlDbType.Text, (object?)listing.AreaCode ?? DBNull.Value);
        command.Add("community", NpgsqlDbType.Uuid, (object?)listing.CommunityId ?? DBNull.Value);
        command.Add("deadline", NpgsqlDbType.TimestampTz,
            listing.Deadline is { } deadline ? RegistrationSql.Truncate(deadline) : DBNull.Value);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
    }

    private static async Task<Guid?> FindSavedAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid userId, Guid? clientId, CancellationToken cancellationToken)
    {
        if (clientId is null)
        {
            return null;
        }

        await using var command = new NpgsqlCommand(
            "SELECT id FROM wecan.opportunities WHERE publisher_id = @user AND client_id = @client", connection,
            transaction);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("client", NpgsqlDbType.Uuid, clientId.Value);
        return await command.ExecuteScalarAsync(cancellationToken) as Guid?;
    }

    // The limit is reached while its last allowed listing is younger than the window, and ends when that one leaves it.
    private static async Task<DateTimeOffset?> LimitEndsAsync(NpgsqlConnection connection,
        NpgsqlTransaction transaction, Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT created_at + @window FROM wecan.opportunities
            WHERE publisher_id = @user AND created_at > @now - @window
            ORDER BY created_at DESC OFFSET @before LIMIT 1
            """, connection, transaction);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        command.Add("window", NpgsqlDbType.Interval, OpportunityRules.Window);
        command.Add("before", NpgsqlDbType.Integer, OpportunityRules.CreatedPerWindow - 1);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? OpportunitySql.ReadTime(reader, 0) : null;
    }

    private async Task<Outcome<IReadOnlyList<Choice>>> ListAsync(string sql, Guid userId,
        CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand(sql);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        List<Choice> items = [];
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            items.Add(new Choice(reader.GetString(0), reader.GetString(1), reader.GetString(2)));
        }

        return items.Count > 0
            ? new Outcome<IReadOnlyList<Choice>>.Done(items)
            : new Outcome<IReadOnlyList<Choice>>.Refused(new Refusal.NotEligible());
    }

    private async Task<List<OpportunityCard>?> ReadCardsAsync(NpgsqlCommand command, CancellationToken cancellationToken)
    {
        List<OpportunityCard>? items = null;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            items ??= [];
            if (!await reader.IsDBNullAsync(0, cancellationToken))
            {
                items.Add(OpportunitySql.ReadCard(reader, storage));
            }
        }

        return items;
    }
}
