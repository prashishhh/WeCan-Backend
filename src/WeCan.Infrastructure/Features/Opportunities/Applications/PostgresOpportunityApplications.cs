using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Media.Storage;
using WeCan.Application.Features.Opportunities.Applications;
using WeCan.Application.Features.Opportunities.Opportunities;
using WeCan.Application.Outcomes;
using WeCan.Application.Paging;
using WeCan.Domain.Features.Chat;
using WeCan.Domain.Features.Notifications;
using WeCan.Domain.Features.Opportunities;
using WeCan.Infrastructure.Features.Notifications;
using WeCan.Infrastructure.Features.Profiles;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Opportunities.Applications;

/// <summary>Applications on the role of Opportunities.</summary>
/// <remarks>
/// Locks are always taken in the same order: the caller's account, the caller's own turn and profile, the other account,
/// the pair, the listing, the application, then the chat.
/// </remarks>
internal sealed class PostgresOpportunityApplications(
    [FromKeyedServices(DependencyInjection.OpportunitiesDatabase)] NpgsqlDataSource dataSource, IPhotoStorage storage)
    : IOpportunityApplications
{
    public async Task<Outcome<OwnApplication>> ApplyAsync(Guid userId, Guid opportunityId, string introduction,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        now = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (!await DiscoveryAccountSql.LockAsync(connection, transaction, userId, cancellationToken))
        {
            return Refused(new Refusal.NotEligible());
        }

        // The applications of one person take turns, so several at once cannot pass the limit.
        await DiscoveryAccountSql.TakeTurnAsync(connection, transaction, "applications", userId, cancellationToken);
        var missing = await ProfileSetupSql.MissingAsync(connection, transaction, userId, needsPhoto: true,
            cancellationToken);
        if (missing.Count > 0)
        {
            return Refused(new Refusal.Incomplete(missing));
        }

        var visible = await DiscoveryAccountSql.LockVisibilityAsync(connection, transaction, userId, cancellationToken);
        if (await FindPublisherAsync(connection, transaction, opportunityId, cancellationToken) is not { } publisherId
            || publisherId == userId)
        {
            return Refused(new Refusal.NotFound());
        }

        await DiscoveryAccountSql.LockPairAsync(connection, transaction, userId, publisherId, cancellationToken);
        if (await OpportunitySql.LockAsync(connection, transaction, opportunityId, cancellationToken) is not
            { PublishedAt: not null } listing
            || !await MayInteractAsync(connection, transaction, userId, publisherId, cancellationToken))
        {
            return Refused(new Refusal.NotFound());
        }

        // The first application counts, whatever became of the listing since.
        var own = await FindOwnAsync(connection, transaction, userId, opportunityId, cancellationToken);
        if (own is { State: ApplicationState.Pending or ApplicationState.Accepted })
        {
            return new Outcome<OwnApplication>.Done(new OwnApplication(own.Id, own.State, own.ConversationId,
                own.Introduction, own.AppliedAt));
        }

        if (ApplyRefusal(listing, own, visible, now) is { } conflict)
        {
            return Refused(new Refusal.Conflict(conflict));
        }

        if (await LimitEndsAsync(connection, transaction, userId, now, cancellationToken) is { } ends)
        {
            return Refused(new Refusal.LimitReached(ends - now));
        }

        // One notification stands for everybody who waits.
        if (!await AnybodyWaitsAsync(connection, transaction, opportunityId, cancellationToken))
        {
            await Outbox.AddAsync(connection, transaction, NotificationKind.ApplicationReceived, publisherId,
                actorId: null, opportunityId, now, cancellationToken);
        }

        var (id, appliedAt) = await SaveAsync(connection, transaction, userId, opportunityId, introduction, now,
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new Outcome<OwnApplication>.Done(new OwnApplication(id, ApplicationState.Pending, null,
            introduction, appliedAt));
    }

    public async Task<Outcome<Guid>> AcceptAsync(Guid userId, Guid opportunityId, Guid applicationId,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        now = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        var (refusal, row) = await LockReceivedAsync(connection, transaction, userId, opportunityId, applicationId,
            cancellationToken);
        if (row is null)
        {
            return new Outcome<Guid>.Refused(refusal!);
        }

        if (row.State is ApplicationState.Accepted)
        {
            return new Outcome<Guid>.Done(row.ConversationId!.Value);
        }

        if (row.State is not ApplicationState.Pending)
        {
            return new Outcome<Guid>.Refused(new Refusal.Conflict(OpportunityConflicts.ApplicationClosed));
        }

        await AnswerAsync(connection, transaction, userId, opportunityId, applicationId, ApplicationState.Accepted, now,
            cancellationToken);
        await Outbox.AddAsync(connection, transaction, NotificationKind.ApplicationAccepted, row.ApplicantId, userId,
            opportunityId, now, cancellationToken);
        var chat = await OpenChatAsync(connection, transaction, userId, row.ApplicantId, applicationId, now,
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new Outcome<Guid>.Done(chat);
    }

    public async Task<Refusal?> DeclineAsync(Guid userId, Guid opportunityId, Guid applicationId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        now = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        var (refusal, row) = await LockReceivedAsync(connection, transaction, userId, opportunityId, applicationId,
            cancellationToken);
        if (row is null || row.State is ApplicationState.Declined)
        {
            return refusal;
        }

        if (row.State is not ApplicationState.Pending)
        {
            return new Refusal.Conflict(OpportunityConflicts.ApplicationClosed);
        }

        await AnswerAsync(connection, transaction, userId, opportunityId, applicationId, ApplicationState.Declined, now,
            cancellationToken);
        await Outbox.AddAsync(connection, transaction, NotificationKind.ApplicationDeclined, row.ApplicantId,
            actorId: null, opportunityId, now, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return null;
    }

    // A person can take back an application whatever became of the listing, so nothing about it is asked.
    public async Task<Refusal?> WithdrawAsync(Guid userId, Guid opportunityId, Guid applicationId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        now = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (!await DiscoveryAccountSql.LockAsync(connection, transaction, userId, cancellationToken))
        {
            return new Refusal.NotEligible();
        }

        if (await FindPublisherAsync(connection, transaction, opportunityId, cancellationToken) is not { } publisherId)
        {
            return new Refusal.NotFound();
        }

        await DiscoveryAccountSql.LockPairAsync(connection, transaction, userId, publisherId, cancellationToken);
        await OpportunitySql.LockAsync(connection, transaction, opportunityId, cancellationToken);
        if (await FindOwnAsync(connection, transaction, userId, opportunityId, cancellationToken) is not { } own
            || own.Id != applicationId)
        {
            return new Refusal.NotFound();
        }

        if (own.State is not ApplicationState.Pending)
        {
            return own.State is ApplicationState.Withdrawn
                ? null
                : new Refusal.Conflict(OpportunityConflicts.ApplicationClosed);
        }

        await using (var command = new NpgsqlCommand("SELECT wecan.withdraw_applications(@listing, @user, @now)",
            connection, transaction))
        {
            command.Add("listing", NpgsqlDbType.Uuid, opportunityId);
            command.Add("user", NpgsqlDbType.Uuid, userId);
            command.Add("now", NpgsqlDbType.TimestampTz, now);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return null;
    }

    // The first row says that the account may use Discovery and whether the listing is the caller's, so an empty list and
    // a refusal differ. A person who is blocked, suspended or leaving is left out before paging.
    public async Task<Outcome<Page<OpportunityApplication>>> ListAsync(Guid userId, Guid opportunityId,
        ApplicationState state, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        await using var command = dataSource.CreateCommand($"""
            SELECT allowed.is_own, f.id, f.introduction, f.applied_at, c.conversation_id,
                   {GroupPersonSql.Columns("f.applicant_id")}
            FROM (SELECT EXISTS (SELECT FROM wecan.opportunities l
                                 WHERE l.id = @listing AND l.publisher_id = @user AND l.removed_at IS NULL) AS is_own
                  WHERE wecan.can_use_discovery(@user)) allowed
            LEFT JOIN LATERAL (
                SELECT a.id, a.applicant_id, a.introduction, a.applied_at
                FROM wecan.opportunity_applications a
                WHERE a.opportunity_id = @listing AND a.state = @state
                  AND (@at::timestamptz IS NULL OR (a.applied_at, a.id) < (@at, @after))
                  AND wecan.may_interact(@user, a.applicant_id)
                ORDER BY a.applied_at DESC, a.id DESC
                LIMIT @limit
            ) f ON allowed.is_own
            LEFT JOIN wecan.conversation_links c ON c.kind = {(short)ChatLinkKind.Application} AND c.source_id = f.id
            {GroupPersonSql.Joins("f.applicant_id")}
            ORDER BY f.applied_at DESC, f.id DESC
            """);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("listing", NpgsqlDbType.Uuid, opportunityId);
        command.Add("state", NpgsqlDbType.Smallint, (short)state);
        command.Add("at", NpgsqlDbType.TimestampTz, (object?)page.After?.At ?? DBNull.Value);
        command.Add("after", NpgsqlDbType.Uuid, (object?)page.After?.Id ?? DBNull.Value);
        command.Add("limit", NpgsqlDbType.Integer, page.Fetch);
        List<OpportunityApplication>? items = null;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            if (!reader.GetBoolean(0))
            {
                return new Outcome<Page<OpportunityApplication>>.Refused(new Refusal.NotFound());
            }

            items ??= [];
            if (!await reader.IsDBNullAsync(1, cancellationToken))
            {
                items.Add(new OpportunityApplication(reader.GetGuid(1), GroupPersonSql.Read(reader, 5, storage), state,
                    await reader.IsDBNullAsync(2, cancellationToken) ? null : reader.GetString(2),
                    await reader.IsDBNullAsync(4, cancellationToken) ? null : reader.GetGuid(4),
                    await reader.GetFieldValueAsync<DateTimeOffset>(3, cancellationToken)));
            }
        }

        return items is null
            ? new Outcome<Page<OpportunityApplication>>.Refused(new Refusal.NotEligible())
            : new Outcome<Page<OpportunityApplication>>.Done(
                page.ToPage(items, item => new PageCursor(item.AppliedAt, item.Id)));
    }

    /// <summary>The caller's own application to a listing.</summary>
    private sealed record OwnRow(Guid Id, ApplicationState State, int Asked, Guid? ConversationId,
        string? Introduction, DateTimeOffset AppliedAt);

    /// <summary>An application that the caller received.</summary>
    private sealed record ReceivedRow(Guid ApplicantId, ApplicationState State, Guid? ConversationId);

    private static Outcome<OwnApplication>.Refused Refused(Refusal reason) => new(reason);

    private static string? ApplyRefusal(OpportunitySql.LockedListing listing, OwnRow? own, bool visible,
        DateTimeOffset now)
    {
        // The publisher's word stands, and withdrawing is no way to write again and again.
        if (own is { State: ApplicationState.Declined } or { Asked: >= OpportunityRules.ApplicationsPerListing })
        {
            return OpportunityConflicts.AlreadyApplied;
        }

        if (listing.IsOver(now) || listing.ClosesAt <= now)
        {
            return OpportunityConflicts.Closed;
        }

        if (listing.State is not OpportunityState.Published)
        {
            return OpportunityConflicts.WaitingForCheck;
        }

        // The publisher has to be able to see who asks, as for a connection request (decision C13).
        return visible ? null : OpportunityConflicts.ProfileHidden;
    }

    // The two people have to be known before they can be locked, and everything else is read again under the locks.
    private static async Task<Guid?> FindPublisherAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid opportunityId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("SELECT publisher_id FROM wecan.opportunities WHERE id = @id",
            connection, transaction);
        command.Add("id", NpgsqlDbType.Uuid, opportunityId);
        return await command.ExecuteScalarAsync(cancellationToken) as Guid?;
    }

    private static async Task<bool> MayInteractAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid userId, Guid otherId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("SELECT wecan.may_interact(@user, @other)", connection, transaction);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("other", NpgsqlDbType.Uuid, otherId);
        return (bool)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    private static async Task<OwnRow?> FindOwnAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid userId, Guid opportunityId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand($"""
            SELECT a.id, a.state, a.asked_count, c.conversation_id, a.introduction, a.applied_at
            FROM wecan.opportunity_applications a
            LEFT JOIN wecan.conversation_links c ON c.kind = {(short)ChatLinkKind.Application} AND c.source_id = a.id
            WHERE a.opportunity_id = @listing AND a.applicant_id = @user
            """, connection, transaction);
        command.Add("listing", NpgsqlDbType.Uuid, opportunityId);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new OwnRow(reader.GetGuid(0), (ApplicationState)reader.GetInt16(1), reader.GetInt16(2),
                await reader.IsDBNullAsync(3, cancellationToken) ? null : reader.GetGuid(3),
                await reader.IsDBNullAsync(4, cancellationToken) ? null : reader.GetString(4),
                await reader.GetFieldValueAsync<DateTimeOffset>(5, cancellationToken))
            : null;
    }

    // Locks what an answer changes. An application to a listing of somebody else, and one of a person that the publisher
    // may not deal with any more, do not exist.
    private static async Task<(Refusal? Refusal, ReceivedRow? Row)> LockReceivedAsync(NpgsqlConnection connection,
        NpgsqlTransaction transaction, Guid userId, Guid opportunityId, Guid applicationId,
        CancellationToken cancellationToken)
    {
        if (!await DiscoveryAccountSql.LockAsync(connection, transaction, userId, cancellationToken))
        {
            return (new Refusal.NotEligible(), null);
        }

        if (await FindPublisherAsync(connection, transaction, opportunityId, cancellationToken) != userId
            || await ReadReceivedAsync(connection, transaction, opportunityId, applicationId, cancellationToken) is not
            { } found)
        {
            return (new Refusal.NotFound(), null);
        }

        await DiscoveryAccountSql.LockPairAsync(connection, transaction, userId, found.ApplicantId, cancellationToken);
        return await OpportunitySql.LockAsync(connection, transaction, opportunityId, cancellationToken) is not null
            && await MayInteractAsync(connection, transaction, userId, found.ApplicantId, cancellationToken)
            && await ReadReceivedAsync(connection, transaction, opportunityId, applicationId, cancellationToken) is
            { } row
                ? (null, row)
                : (new Refusal.NotFound(), null);
    }

    private static async Task<ReceivedRow?> ReadReceivedAsync(NpgsqlConnection connection,
        NpgsqlTransaction transaction, Guid opportunityId, Guid applicationId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand($"""
            SELECT a.applicant_id, a.state, c.conversation_id
            FROM wecan.opportunity_applications a
            LEFT JOIN wecan.conversation_links c ON c.kind = {(short)ChatLinkKind.Application} AND c.source_id = a.id
            WHERE a.id = @id AND a.opportunity_id = @listing
            """, connection, transaction);
        command.Add("id", NpgsqlDbType.Uuid, applicationId);
        command.Add("listing", NpgsqlDbType.Uuid, opportunityId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new ReceivedRow(reader.GetGuid(0), (ApplicationState)reader.GetInt16(1),
                await reader.IsDBNullAsync(2, cancellationToken) ? null : reader.GetGuid(2))
            : null;
    }

    private static async Task<bool> AnybodyWaitsAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid opportunityId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand($"""
            SELECT EXISTS (SELECT FROM wecan.opportunity_applications
                           WHERE opportunity_id = @listing AND state = {(short)ApplicationState.Pending})
            """, connection, transaction);
        command.Add("listing", NpgsqlDbType.Uuid, opportunityId);
        return (bool)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    // A person who withdrew uses their application again, with the title of today.
    private static async Task<(Guid Id, DateTimeOffset AppliedAt)> SaveAsync(NpgsqlConnection connection,
        NpgsqlTransaction transaction, Guid userId, Guid opportunityId, string introduction, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand($"""
            INSERT INTO wecan.opportunity_applications AS a (id, opportunity_id, applicant_id, title, introduction,
                                                             applied_at)
            SELECT @id, l.id, @user, l.title, @introduction, @now FROM wecan.opportunities l WHERE l.id = @listing
            ON CONFLICT (opportunity_id, applicant_id) DO UPDATE
            SET state = {(short)ApplicationState.Pending}, title = EXCLUDED.title,
                introduction = EXCLUDED.introduction, applied_at = greatest(a.closed_at, EXCLUDED.applied_at),
                closed_at = NULL, asked_count = a.asked_count + 1
            RETURNING id, applied_at
            """, connection, transaction);
        command.Add("id", NpgsqlDbType.Uuid, Guid.CreateVersion7());
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("listing", NpgsqlDbType.Uuid, opportunityId);
        command.Add("introduction", NpgsqlDbType.Text, introduction);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        await reader.ReadAsync(cancellationToken);
        return (reader.GetGuid(0), await reader.GetFieldValueAsync<DateTimeOffset>(1, cancellationToken));
    }

    // The notification that somebody waits ends with the last one who does.
    private static async Task AnswerAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid publisherId,
        Guid opportunityId, Guid applicationId, ApplicationState state, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using (var command = new NpgsqlCommand("""
            UPDATE wecan.opportunity_applications SET state = @state, closed_at = greatest(@now, applied_at)
            WHERE id = @id
            """, connection, transaction))
        {
            command.Add("state", NpgsqlDbType.Smallint, (short)state);
            command.Add("now", NpgsqlDbType.TimestampTz, now);
            command.Add("id", NpgsqlDbType.Uuid, applicationId);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        if (!await AnybodyWaitsAsync(connection, transaction, opportunityId, cancellationToken))
        {
            await Outbox.WithdrawAsync(connection, transaction, NotificationKind.ApplicationReceived, publisherId,
                opportunityId, now, cancellationToken);
        }
    }

    // The chat has no end of its own: it stays open until a block or until one of the two leaves it.
    private static async Task<Guid> OpenChatAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid publisherId, Guid applicantId, Guid applicationId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            "SELECT wecan.open_private_chat(@one, @other, @kind, @id, @now, NULL)", connection, transaction);
        command.Add("one", NpgsqlDbType.Uuid, publisherId);
        command.Add("other", NpgsqlDbType.Uuid, applicantId);
        command.Add("kind", NpgsqlDbType.Smallint, (short)ChatLinkKind.Application);
        command.Add("id", NpgsqlDbType.Uuid, applicationId);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        return (Guid)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    // The limit is reached while its last allowed application is younger than the window, and ends when that one leaves
    // it.
    private static async Task<DateTimeOffset?> LimitEndsAsync(NpgsqlConnection connection,
        NpgsqlTransaction transaction, Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT applied_at + @window FROM wecan.opportunity_applications
            WHERE applicant_id = @user AND applied_at > @now - @window
            ORDER BY applied_at DESC OFFSET @before LIMIT 1
            """, connection, transaction);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        command.Add("window", NpgsqlDbType.Interval, OpportunityRules.Window);
        command.Add("before", NpgsqlDbType.Integer, OpportunityRules.AppliedPerWindow - 1);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? OpportunitySql.ReadTime(reader, 0) : null;
    }
}
