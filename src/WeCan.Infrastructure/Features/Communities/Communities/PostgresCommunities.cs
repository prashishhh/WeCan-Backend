using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Communities.Communities;
using WeCan.Application.Features.Media.Storage;
using WeCan.Application.Features.Plans;
using WeCan.Application.Outcomes;
using WeCan.Application.Paging;
using WeCan.Domain.Features.Communities;
using WeCan.Domain.Features.Safety;
using WeCan.Infrastructure.Features.Media.Covers;
using WeCan.Infrastructure.Features.Plans;
using WeCan.Infrastructure.Features.Profiles;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Communities.Communities;

/// <summary>Communities on their own role.</summary>
/// <remarks>
/// Locks are always taken in the same order: the caller's account, the caller's own turn, the other accounts, the
/// community, its members, then its check.
/// </remarks>
internal sealed class PostgresCommunities(
    [FromKeyedServices(DependencyInjection.CommunitiesDatabase)] NpgsqlDataSource dataSource, IPhotoStorage storage)
    : ICommunities
{
    public async Task<Outcome<Guid>> CreateAsync(Guid userId, CommunityPlan plan, DateTimeOffset now,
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

        // New communities of one person take turns, so several at once cannot pass the limit.
        await DiscoveryAccountSql.TakeTurnAsync(connection, transaction, "communities", userId, cancellationToken);
        // A draft can be written while the photo still waits for staff. Sending it needs the photo.
        var missing = await ProfileSetupSql.MissingAsync(connection, transaction, userId, needsPhoto: false,
            cancellationToken);
        if (missing.Count > 0)
        {
            return new Outcome<Guid>.Refused(new Refusal.Incomplete(missing));
        }

        if (await UnknownChoiceAsync(connection, transaction, plan, cancellationToken) is { } unknown)
        {
            return new Outcome<Guid>.Refused(unknown);
        }

        if (await LimitEndsAsync(connection, transaction, userId, now, cancellationToken) is { } ends)
        {
            return new Outcome<Guid>.Refused(new Refusal.LimitReached(ends - now));
        }

        var id = Guid.CreateVersion7();
        await using (var command = new NpgsqlCommand($"""
            INSERT INTO wecan.communities (id, name, description, rules, category_code, scope, area_code, visibility,
                                           joining, founder_id, created_at, updated_at)
            VALUES (@id, @name, @description, @rules, @category, @scope, @area, @visibility, @joining, @user, @now,
                    @now);
            INSERT INTO wecan.community_members (community_id, user_id, role, state, created_at, joined_at, role_at)
            VALUES (@id, @user, {(short)CommunityRole.Owner}, {(short)CommunityMemberState.Accepted}, @now, @now, @now);
            """, connection, transaction))
        {
            command.Add("user", NpgsqlDbType.Uuid, userId);
            AddPlan(command, id, plan, now);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return new Outcome<Guid>.Done(id);
    }

    public async Task<Outcome<ChangedContent>> UpdateAsync(Guid userId, Guid communityId, CommunityPlan plan,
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

        if (await CommunitySql.LockAsync(connection, transaction, communityId, userId, cancellationToken)
            is not { } community)
        {
            return NotChanged(new Refusal.NotFound());
        }

        if (community.Lacks(CommunityRole.Admin) is { } lacking)
        {
            return NotChanged(lacking);
        }

        // What staff read is what they open, so nothing changes while they look at it.
        if (community.State is CommunityState.Waiting)
        {
            return NotChanged(new Refusal.Conflict(CommunityConflicts.WaitingForCheck));
        }

        if (community.State is not CommunityState.Draft && community.Inactive is { } inactive)
        {
            return NotChanged(inactive);
        }

        if (await UnknownChoiceAsync(connection, transaction, plan, cancellationToken) is { } unknown)
        {
            return NotChanged(unknown);
        }

        // Others keep seeing what staff approved, and the rest applies at once. A draft changes as a whole.
        var active = community.State is CommunityState.Active;
        var atOnce = active
            ? await CommunityChangeSql.AtOnceAsync(connection, transaction, communityId, plan, cancellationToken)
            : plan;
        await using (var command = new NpgsqlCommand("""
            UPDATE wecan.communities
            SET name = @name, description = @description, rules = @rules, category_code = @category, scope = @scope,
                area_code = @area, visibility = @visibility, joining = @joining, updated_at = greatest(updated_at, @now)
            WHERE id = @id
            """, connection, transaction))
        {
            AddPlan(command, communityId, atOnce, now);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        var waits = atOnce != plan;
        if (waits)
        {
            await CommunityChangeSql.ProposeAsync(connection, transaction, communityId, userId, plan, now,
                cancellationToken);
        }
        else if (active)
        {
            await ContentChangeSql.WithdrawAsync(connection, transaction, ReportTarget.Community, communityId,
                cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return new Outcome<ChangedContent>.Done(new ChangedContent(CommunityCodes.Code(community.State), waits));
    }

    public async Task<Refusal?> SubmitAsync(Guid userId, Guid communityId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        now = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (!await DiscoveryAccountSql.LockAsync(connection, transaction, userId, cancellationToken))
        {
            return new Refusal.NotEligible();
        }

        if (await CommunitySql.LockAsync(connection, transaction, communityId, userId, cancellationToken)
            is not { } community)
        {
            return new Refusal.NotFound();
        }

        if (community.Lacks(CommunityRole.Owner) is { } lacking)
        {
            return lacking;
        }

        if (community.State is CommunityState.Waiting or CommunityState.Active)
        {
            return null;
        }

        if (community.State is not CommunityState.Draft)
        {
            return community.Inactive;
        }

        var missing = await ProfileSetupSql.MissingAsync(connection, transaction, userId, needsPhoto: true,
            cancellationToken);
        if (missing.Count > 0)
        {
            return new Refusal.Incomplete(missing);
        }

        await using (var command = new NpgsqlCommand($"""
            SELECT wecan.send_check({(short)ReportTarget.Community}::smallint, c.id, @user, {CommunityChangeSql.Copy}, @now)
            FROM wecan.communities c JOIN wecan.communities v ON v.id = c.id
            {CommunityChangeSql.CopyJoins}
            WHERE c.id = @id
            """, connection, transaction))
        {
            command.Add("id", NpgsqlDbType.Uuid, communityId);
            command.Add("user", NpgsqlDbType.Uuid, userId);
            CommunityChangeSql.AddCodes(command);
            command.Add("now", NpgsqlDbType.TimestampTz, now);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return null;
    }

    public async Task<Refusal?> CloseAsync(Guid userId, Guid communityId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        now = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (!await DiscoveryAccountSql.LockAsync(connection, transaction, userId, cancellationToken))
        {
            return new Refusal.NotEligible();
        }

        await CommunitySql.HoldPeopleAsync(connection, transaction, communityId, cancellationToken);
        if (await CommunitySql.LockAsync(connection, transaction, communityId, userId, cancellationToken)
            is not { } community)
        {
            return new Refusal.NotFound();
        }

        if (community.Lacks(CommunityRole.Owner) is { } lacking)
        {
            return lacking;
        }

        if (community.State is CommunityState.Closed)
        {
            return null;
        }

        await CommunitySql.CloseAsync(connection, transaction, communityId, now, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return null;
    }

    public async Task<Outcome<CommunityDetails>> GetAsync(Guid userId, Guid communityId,
        CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand($"""
            SELECT {CommunitySql.CardColumns}, c.description, c.rules, CASE WHEN me.role >= 3 THEN c.refusal END,
                   CASE WHEN me.role >= 3
                        THEN (SELECT count(*)::int FROM wecan.community_members w
                              WHERE w.community_id = c.id AND w.state = 1) END,
                   c.read_only_at, {CoverSql.NewColumns},
                   CASE WHEN me.role >= 3
                        THEN wecan.waiting_change({(short)ReportTarget.Community}::smallint, c.id) END,
                   {GroupPersonSql.Columns("h.user_id")}
            FROM (SELECT WHERE wecan.can_use_discovery(@user)) eligible
            LEFT JOIN LATERAL (
                SELECT c.id FROM wecan.communities c
                LEFT JOIN wecan.community_members me ON me.community_id = c.id AND me.user_id = @user
                WHERE c.id = @id AND {CommunitySql.Visible}) f ON true
            LEFT JOIN wecan.communities c ON c.id = f.id
            {CommunitySql.CardJoins}
            LEFT JOIN wecan.community_members h ON h.community_id = c.id AND h.role = 4
            {GroupPersonSql.Joins("h.user_id")}
            {CoverSql.NewOf("c.id", "me.state = 2 AND me.role >= 3")}
            """);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("id", NpgsqlDbType.Uuid, communityId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return new Outcome<CommunityDetails>.Refused(new Refusal.NotEligible());
        }

        const int Start = CommunitySql.CardWidth;
        return await reader.IsDBNullAsync(0, cancellationToken)
            ? new Outcome<CommunityDetails>.Refused(new Refusal.NotFound())
            : new Outcome<CommunityDetails>.Done(new CommunityDetails(CommunitySql.ReadCard(reader, storage),
                reader.GetString(Start), reader.GetString(Start + 1),
                await reader.IsDBNullAsync(Start + 9, cancellationToken)
                    ? null : GroupPersonSql.Read(reader, Start + 9, storage),
                await reader.IsDBNullAsync(Start + 2, cancellationToken) ? null : reader.GetString(Start + 2),
                await reader.IsDBNullAsync(Start + 3, cancellationToken) ? null : reader.GetInt32(Start + 3),
                await reader.IsDBNullAsync(Start + 4, cancellationToken)
                    ? null
                    : await reader.GetFieldValueAsync<DateTimeOffset>(Start + 4, cancellationToken)
                        + CommunityRules.ReadOnlyFor,
                ContentChangeSql.Read<CommunityChange>(reader, Start + 8), CoverSql.ReadNew(reader, Start + 5, storage)));
    }

    // The page is chosen first, so the details are read only for the communities it shows. The first row says that the
    // account may use Discovery, so an empty list and a refused account differ.
    public async Task<Outcome<Page<CommunityCard>>> BrowseAsync(Guid userId, CommunityFilter filter, PageRequest page,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        await using var command = dataSource.CreateCommand($"""
            SELECT {CommunitySql.CardColumns}
            FROM (SELECT WHERE wecan.can_use_discovery(@user)) eligible
            LEFT JOIN LATERAL (
                SELECT c.id FROM wecan.communities c
                WHERE c.state = 3 AND c.visibility < 3
                  AND (@area::text IS NULL OR c.area_code = @area OR (@everywhere AND c.area_code IS NULL))
                  AND (@scope::smallint IS NULL OR c.scope = @scope)
                  AND (cardinality(@categories) = 0 OR c.category_code = ANY(@categories))
                  AND (@text::text IS NULL OR c.search_words @@ wecan.search_query(@text))
                  AND (@at::timestamptz IS NULL OR (c.opened_at, c.id) < (@at, @after))
                  AND NOT EXISTS (SELECT FROM wecan.community_members b
                                  WHERE b.community_id = c.id AND b.user_id = @user AND b.state = 6)
                ORDER BY c.opened_at DESC, c.id DESC
                LIMIT @limit
            ) f ON true
            LEFT JOIN wecan.communities c ON c.id = f.id
            {CommunitySql.CardJoins}
            ORDER BY c.opened_at DESC, c.id DESC
            """);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("area", NpgsqlDbType.Text, (object?)filter.AreaCode ?? DBNull.Value);
        command.Add("everywhere", NpgsqlDbType.Boolean, filter.OrWithoutArea);
        command.Add("scope", NpgsqlDbType.Smallint, filter.Scope is { } scope ? (short)scope : DBNull.Value);
        command.Add("categories", NpgsqlDbType.Array | NpgsqlDbType.Text, filter.Categories.ToArray());
        command.Add("text", NpgsqlDbType.Text, (object?)filter.Text?.Value ?? DBNull.Value);
        command.Add("at", NpgsqlDbType.TimestampTz, (object?)page.After?.At ?? DBNull.Value);
        command.Add("after", NpgsqlDbType.Uuid, (object?)page.After?.Id ?? DBNull.Value);
        command.Add("limit", NpgsqlDbType.Integer, page.Fetch);
        return await ReadCardsAsync(command, cancellationToken) is { } items
            ? new Outcome<Page<CommunityCard>>.Done(
                page.ToPage(items, item => new PageCursor(item.OpenedAt!.Value, item.Id)))
            : new Outcome<Page<CommunityCard>>.Refused(new Refusal.NotEligible());
    }

    public async Task<IReadOnlyList<CommunityCard>> FindAsync(Guid userId, IReadOnlyCollection<Guid> communityIds,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(communityIds);
        await using var command = dataSource.CreateCommand($"""
            SELECT {CommunitySql.CardColumns}
            FROM wecan.communities c
            {CommunitySql.CardJoins}
            WHERE c.id = ANY(@ids) AND {CommunitySql.Visible} AND wecan.can_use_discovery(@user)
            """);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("ids", NpgsqlDbType.Array | NpgsqlDbType.Uuid, communityIds.ToArray());
        return await ReadCardsAsync(command, cancellationToken) ?? [];
    }

    public async Task<int> CleanUpAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        now = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var closed = await CloseOwnerlessAsync(connection, now, cancellationToken);
        await using var command = new NpgsqlCommand("""
            WITH leftovers AS (
                DELETE FROM wecan.community_members
                WHERE state IN (3, 4) AND NOT needs_approval AND closed_at <= @before
                RETURNING 1
            ), drafts AS (
                DELETE FROM wecan.communities WHERE state = 5 AND opened_at IS NULL AND closed_at <= @before
                RETURNING 1
            )
            SELECT ((SELECT count(*) FROM leftovers) + (SELECT count(*) FROM drafts))::int
            """, connection);
        command.Add("before", NpgsqlDbType.TimestampTz, now - CommunityRules.LeftoversKeptFor);
        return closed + (int)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    // Each community is closed on its own. One that got an owner in the meantime stays open.
    private static async Task<int> CloseOwnerlessAsync(NpgsqlConnection connection, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var due = new List<Guid>();
        await using (var command = new NpgsqlCommand(
            "SELECT id FROM wecan.communities WHERE state = 4 AND read_only_at <= @before", connection))
        {
            command.Add("before", NpgsqlDbType.TimestampTz, now - CommunityRules.ReadOnlyFor);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                due.Add(reader.GetGuid(0));
            }
        }

        foreach (var id in due)
        {
            await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
            await CommunitySql.HoldPeopleAsync(connection, transaction, id, cancellationToken);
            if (await CommunitySql.LockAsync(connection, transaction, id, Guid.Empty, cancellationToken)
                is { State: CommunityState.ReadOnly })
            {
                await CommunitySql.CloseAsync(connection, transaction, id, now, cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
        }

        return due.Count;
    }

    private static Outcome<ChangedContent>.Refused NotChanged(Refusal reason) => new(reason);

    private static void AddPlan(NpgsqlCommand command, Guid id, CommunityPlan plan, DateTimeOffset now)
    {
        command.Add("id", NpgsqlDbType.Uuid, id);
        command.Add("name", NpgsqlDbType.Text, plan.Name);
        command.Add("description", NpgsqlDbType.Text, plan.Description);
        command.Add("rules", NpgsqlDbType.Text, plan.Rules);
        command.Add("category", NpgsqlDbType.Text, plan.CategoryCode);
        command.Add("scope", NpgsqlDbType.Smallint, (short)plan.Scope);
        command.Add("area", NpgsqlDbType.Text, (object?)plan.AreaCode ?? DBNull.Value);
        command.Add("visibility", NpgsqlDbType.Smallint, (short)plan.Visibility);
        command.Add("joining", NpgsqlDbType.Smallint, (short)plan.Joining);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
    }

    private static async Task<Refusal?> UnknownChoiceAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        CommunityPlan plan, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT EXISTS (SELECT FROM wecan.activity_categories WHERE is_active AND code = @category),
                   @area::text IS NULL OR EXISTS (SELECT FROM wecan.area_choices WHERE is_active AND code = @area)
            """, connection, transaction);
        command.Add("category", NpgsqlDbType.Text, plan.CategoryCode);
        command.Add("area", NpgsqlDbType.Text, (object?)plan.AreaCode ?? DBNull.Value);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        await reader.ReadAsync(cancellationToken);
        return !reader.GetBoolean(0) ? new Refusal.Invalid("category")
            : !reader.GetBoolean(1) ? new Refusal.Invalid("areaCode")
            : null;
    }

    // The limit is reached while its last allowed community is younger than the window. Leaving or handing over a
    // community does not make room for another one.
    private static async Task<DateTimeOffset?> LimitEndsAsync(NpgsqlConnection connection,
        NpgsqlTransaction transaction, Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT created_at + @window FROM wecan.communities
            WHERE founder_id = @user AND created_at > @now - @window
            ORDER BY created_at DESC OFFSET @before LIMIT 1
            """, connection, transaction);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        command.Add("window", NpgsqlDbType.Interval, CommunityRules.Window);
        command.Add("before", NpgsqlDbType.Integer, CommunityRules.CreatedPerWindow - 1);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? await reader.GetFieldValueAsync<DateTimeOffset>(0, cancellationToken)
            : null;
    }

    private async Task<List<CommunityCard>?> ReadCardsAsync(NpgsqlCommand command, CancellationToken cancellationToken)
    {
        List<CommunityCard>? items = null;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            items ??= [];
            if (!await reader.IsDBNullAsync(0, cancellationToken))
            {
                items.Add(CommunitySql.ReadCard(reader, storage));
            }
        }

        return items;
    }
}
