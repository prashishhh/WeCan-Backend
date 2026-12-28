using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Media.Storage;
using WeCan.Application.Features.Moderation.Decisions;
using WeCan.Application.Features.Moderation.Places;
using WeCan.Application.Features.Places.Places;
using WeCan.Application.Paging;
using WeCan.Domain.Features.Moderation;
using WeCan.Domain.Features.Places;
using WeCan.Domain.Features.Safety;
using WeCan.Domain.Features.Staff;
using WeCan.Infrastructure.Features.Profiles.ChoiceLists;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Moderation.Places;

/// <summary>Places on the moderation role, which cannot change what their source says.</summary>
/// <remarks>
/// Decisions and the refresh take one lock for all places, then the place, then its case. Decisions are rare and quick, and
/// a refresh takes seconds once a week.
/// </remarks>
internal sealed class PostgresPlaceDesk(
    [FromKeyedServices(DependencyInjection.ModerationDatabase)] NpgsqlDataSource dataSource,
    IPhotoStorage storage) : IPlaceDesk
{
    // An area starts at column 4, and what only the page of a place shows at DetailStart.
    private const string CardColumns =
        $"p.id, p.name, p.category_code, p.address, {AreaRow.Columns}, p.source, p.state";

    private const int DetailStart = 14;

    private static readonly JsonSerializerOptions Format = new(JsonSerializerDefaults.Web);

    private sealed record LockedPlace(PlaceSource Source, PlaceState State);

    private sealed record OpenCase(Guid Id, int Reports);

    public async Task<Page<StaffPlaceCard>> ListAsync(StaffPlaceFilter filter, PageRequest page,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        await using var command = dataSource.CreateCommand($"""
            SELECT {CardColumns}
            FROM wecan.places p
            JOIN wecan.area_choices a ON a.code = p.area_code
            WHERE (@name::text IS NULL OR strpos(lower(p.name), lower(@name)) > 0)
              AND (@state::smallint IS NULL OR p.state = @state)
              AND (@area::text IS NULL OR p.area_code = @area)
              AND (@after::uuid IS NULL
                   OR (p.name, p.id) > ((SELECT x.name FROM wecan.places x WHERE x.id = @after), @after))
            ORDER BY p.name, p.id
            LIMIT @limit
            """);
        command.Add("name", NpgsqlDbType.Text, (object?)filter.Name ?? DBNull.Value);
        command.Add("state", NpgsqlDbType.Smallint, filter.State is { } state ? (short)state : DBNull.Value);
        command.Add("area", NpgsqlDbType.Text, (object?)filter.AreaCode ?? DBNull.Value);
        command.Add("after", NpgsqlDbType.Uuid, (object?)page.After?.Id ?? DBNull.Value);
        command.Add("limit", NpgsqlDbType.Integer, page.Fetch);
        var cards = new List<StaffPlaceCard>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            cards.Add(await ReadCardAsync(reader, cancellationToken));
        }

        return page.ToPage(cards, card => new PageCursor(DateTimeOffset.UnixEpoch, card.Id));
    }

    public async Task<StaffPlace?> FindAsync(Guid placeId, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        StaffPlace place;
        await using (var command = new NpgsqlCommand($"""
            SELECT {CardColumns}, p.latitude, p.longitude, p.opening_hours, p.facilities, e.external_id, p.checked_at,
                   e.missing_since, c.corrected_at,
                   (SELECT count(*)::int FROM wecan.reports r
                    WHERE r.target_type = {(short)ReportTarget.Place} AND r.target_id = p.id AND r.status = 1)
            FROM wecan.places p
            JOIN wecan.area_choices a ON a.code = p.area_code
            LEFT JOIN wecan.place_source_entries e ON e.place_id = p.id
            LEFT JOIN wecan.place_corrections c ON c.place_id = p.id
            WHERE p.id = @place
            """, connection))
        {
            command.Add("place", NpgsqlDbType.Uuid, placeId);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken))
            {
                return null;
            }

            place = new StaffPlace(await ReadCardAsync(reader, cancellationToken), reader.GetDecimal(DetailStart),
                reader.GetDecimal(DetailStart + 1), await reader.TextAsync(DetailStart + 2, cancellationToken),
                await reader.GetFieldValueAsync<string[]>(DetailStart + 3, cancellationToken),
                await reader.TextAsync(DetailStart + 4, cancellationToken),
                await reader.TimeAsync(DetailStart + 5, cancellationToken),
                await reader.TimeAsync(DetailStart + 6, cancellationToken),
                await reader.TimeAsync(DetailStart + 7, cancellationToken), [], reader.GetInt32(DetailStart + 8), [],
                Cover: null);
        }

        return place with
        {
            Corrections = await ReadCorrectionsAsync(connection, placeId, cancellationToken),
            Cover = await ReadCoverAsync(connection, placeId, cancellationToken),
            Reports = await ReadReportsAsync(connection, placeId, cancellationToken)
        };
    }

    public async Task<DecisionOutcome> AddAsync(Guid placeId, PlaceContent content, bool isListed,
        StaffDecision decision, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(decision);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (await RefuseAsync(connection, transaction, content, cancellationToken) is { } refusal)
        {
            return refusal;
        }

        await using (var command = new NpgsqlCommand("""
            INSERT INTO wecan.places (id, source, state, name, category_code, address, area_code, latitude, longitude,
                                      opening_hours, facilities, created_at, updated_at, checked_at)
            VALUES (@id, @source, @state, @name, @category, @address, wecan.area_at(@latitude, @longitude), @latitude,
                    @longitude, @hours, @facilities, @now, @now, @now)
            """, connection, transaction))
        {
            command.Add("id", NpgsqlDbType.Uuid, placeId);
            command.Add("source", NpgsqlDbType.Smallint, (short)PlaceSource.Team);
            command.Add("state", NpgsqlDbType.Smallint, (short)(isListed ? PlaceState.Listed : PlaceState.Draft));
            AddContent(command, content);
            command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(decision.At));
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await RecordAsync(connection, transaction, StaffActionKind.PlaceAdded, placeId, caseId: null, decision,
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new DecisionOutcome.Done();
    }

    public async Task<DecisionOutcome> CorrectAsync(Guid placeId, PlaceContent content, int seenReports,
        StaffDecision decision, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(decision);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (await LockAsync(connection, transaction, placeId, cancellationToken) is not { } place)
        {
            return new DecisionOutcome.NotFound();
        }

        var open = await LockCaseAsync(connection, transaction, placeId, cancellationToken);
        if (open?.Reports > seenReports)
        {
            return new DecisionOutcome.CaseChanged();
        }

        if (await RefuseAsync(connection, transaction, content, cancellationToken) is { } refusal)
        {
            return refusal;
        }

        if (place.Source == PlaceSource.Team)
        {
            await SaveOwnAsync(connection, transaction, placeId, content, decision.At, cancellationToken);
        }
        else
        {
            await SaveCorrectionAsync(connection, transaction, placeId, content, decision, cancellationToken);
        }

        await SetCheckedAsync(connection, transaction, placeId, decision.At, cancellationToken);
        await CloseAsync(connection, transaction, open, ReportCaseOutcome.PlaceChanged, decision, cancellationToken);
        await RecordAsync(connection, transaction, StaffActionKind.PlaceCorrected, placeId, open?.Id, decision,
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new DecisionOutcome.Done();
    }

    public async Task<DecisionOutcome> ListPlaceAsync(Guid placeId, StaffDecision decision,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(decision);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (await LockAsync(connection, transaction, placeId, cancellationToken) is not { } place)
        {
            return new DecisionOutcome.NotFound();
        }

        if (place.State == PlaceState.Listed)
        {
            return new DecisionOutcome.Done();
        }

        await SetStateAsync(connection, transaction, placeId, PlaceState.Listed, decision.At, cancellationToken);
        await SetCheckedAsync(connection, transaction, placeId, decision.At, cancellationToken);
        await RecordAsync(connection, transaction, StaffActionKind.PlaceListed, placeId, caseId: null, decision,
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new DecisionOutcome.Done();
    }

    public async Task<DecisionOutcome> HideAsync(Guid placeId, int seenReports, StaffDecision decision,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(decision);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (await LockAsync(connection, transaction, placeId, cancellationToken) is not { } place)
        {
            return new DecisionOutcome.NotFound();
        }

        var open = await LockCaseAsync(connection, transaction, placeId, cancellationToken);
        if (open?.Reports > seenReports)
        {
            return new DecisionOutcome.CaseChanged();
        }

        if (place.State == PlaceState.Hidden && open is null)
        {
            return new DecisionOutcome.Done();
        }

        await SetStateAsync(connection, transaction, placeId, PlaceState.Hidden, decision.At, cancellationToken);
        await KeepCorrectionAsync(connection, transaction, placeId, cancellationToken);
        await SetCheckedAsync(connection, transaction, placeId, decision.At, cancellationToken);
        await CloseAsync(connection, transaction, open, ReportCaseOutcome.PlaceChanged, decision, cancellationToken);
        await RecordAsync(connection, transaction, StaffActionKind.PlaceHidden, placeId, open?.Id, decision,
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new DecisionOutcome.Done();
    }

    public async Task<DecisionOutcome> CheckAsync(Guid placeId, int seenReports, StaffDecision decision,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(decision);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (await LockAsync(connection, transaction, placeId, cancellationToken) is not { } place)
        {
            return new DecisionOutcome.NotFound();
        }

        if (place.State == PlaceState.NeedsChecking)
        {
            return new DecisionOutcome.PlaceUndecided();
        }

        var open = await LockCaseAsync(connection, transaction, placeId, cancellationToken);
        if (open?.Reports > seenReports)
        {
            return new DecisionOutcome.CaseChanged();
        }

        await KeepCorrectionAsync(connection, transaction, placeId, cancellationToken);
        await SetCheckedAsync(connection, transaction, placeId, decision.At, cancellationToken);
        await CloseAsync(connection, transaction, open, ReportCaseOutcome.NoAction, decision, cancellationToken);
        await RecordAsync(connection, transaction, StaffActionKind.PlaceChecked, placeId, open?.Id, decision,
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new DecisionOutcome.Done();
    }

    public async Task<DecisionOutcome> SetCoverAsync(Guid placeId, string storageKey, PlacePhotoSource source,
        StaffDecision decision, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(decision);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (await LockAsync(connection, transaction, placeId, cancellationToken) is null)
        {
            return new DecisionOutcome.NotFound();
        }

        await DeleteCoverAsync(connection, transaction, placeId, cancellationToken);
        await using (var command = new NpgsqlCommand("""
            INSERT INTO wecan.place_covers (place_id, storage_key, origin, origin_note, credit_text, credit_url, added_by,
                                            added_at)
            VALUES (@place, @key, @origin, @note, @text, @url, @staff, @now)
            """, connection, transaction))
        {
            command.Add("place", NpgsqlDbType.Uuid, placeId);
            command.Add("key", NpgsqlDbType.Text, storageKey);
            command.Add("origin", NpgsqlDbType.Smallint, (short)source.Origin);
            command.Add("note", NpgsqlDbType.Text, source.Source);
            command.Add("text", NpgsqlDbType.Text, (object?)source.Credit?.Text ?? DBNull.Value);
            command.Add("url", NpgsqlDbType.Text, (object?)source.Credit?.Url ?? DBNull.Value);
            command.Add("staff", NpgsqlDbType.Uuid, decision.StaffId);
            command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(decision.At));
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await RecordAsync(connection, transaction, StaffActionKind.PlaceCoverSet, placeId, caseId: null, decision,
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new DecisionOutcome.Done();
    }

    public async Task<DecisionOutcome> RemoveCoverAsync(Guid placeId, StaffDecision decision,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(decision);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (await LockAsync(connection, transaction, placeId, cancellationToken) is null)
        {
            return new DecisionOutcome.NotFound();
        }

        if (await DeleteCoverAsync(connection, transaction, placeId, cancellationToken))
        {
            await RecordAsync(connection, transaction, StaffActionKind.PlaceCoverRemoved, placeId, caseId: null,
                decision, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        return new DecisionOutcome.Done();
    }

    // Its files are noted for deletion by a trigger.
    private static async Task<bool> DeleteCoverAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid placeId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("DELETE FROM wecan.place_covers WHERE place_id = @place",
            connection, transaction);
        command.Add("place", NpgsqlDbType.Uuid, placeId);
        return await command.ExecuteNonQueryAsync(cancellationToken) == 1;
    }

    private async Task<StaffPlaceCover?> ReadCoverAsync(NpgsqlConnection connection, Guid placeId,
        CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT storage_key, origin, origin_note, credit_text, credit_url, added_at
            FROM wecan.place_covers WHERE place_id = @place
            """, connection);
        command.Add("place", NpgsqlDbType.Uuid, placeId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return null;
        }

        var credit = await reader.IsDBNullAsync(3, cancellationToken)
            ? null : new PhotoCredit(reader.GetString(3), reader.GetString(4));
        return new StaffPlaceCover(storage.Links(reader.GetString(0)),
            new PlacePhotoSource((PlacePhotoOrigin)reader.GetInt16(1), reader.GetString(2), credit),
            await reader.GetFieldValueAsync<DateTimeOffset>(5, cancellationToken));
    }

    private static async Task<LockedPlace?> LockAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid placeId, CancellationToken cancellationToken)
    {
        await using (var turn = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtextextended('places', 0))",
            connection, transaction))
        {
            await turn.ExecuteNonQueryAsync(cancellationToken);
        }

        await using var command = new NpgsqlCommand("SELECT source, state FROM wecan.places WHERE id = @place FOR NO KEY UPDATE",
            connection, transaction);
        command.Add("place", NpgsqlDbType.Uuid, placeId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new LockedPlace((PlaceSource)reader.GetInt16(0), (PlaceState)reader.GetInt16(1)) : null;
    }

    private static async Task<OpenCase?> LockCaseAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid placeId, CancellationToken cancellationToken)
    {
        Guid caseId;
        await using (var command = new NpgsqlCommand($"""
            SELECT id FROM wecan.report_cases
            WHERE target_type = {(short)ReportTarget.Place} AND target_id = @place AND closed_at IS NULL FOR UPDATE
            """, connection, transaction))
        {
            command.Add("place", NpgsqlDbType.Uuid, placeId);
            if (await command.ExecuteScalarAsync(cancellationToken) is not Guid found)
            {
                return null;
            }

            caseId = found;
        }

        // Counted under the lock, so no report arrives between the count and the decision.
        await using var count = new NpgsqlCommand("SELECT count(*)::int FROM wecan.reports WHERE case_id = @case",
            connection, transaction);
        count.Add("case", NpgsqlDbType.Uuid, caseId);
        return new OpenCase(caseId, (int)(await count.ExecuteScalarAsync(cancellationToken))!);
    }

    private static async Task<DecisionOutcome?> RefuseAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        PlaceContent content, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT EXISTS (SELECT FROM wecan.place_categories WHERE is_active AND code = @category),
                   wecan.area_at(@latitude, @longitude) IS NOT NULL
            """, connection, transaction);
        command.Add("category", NpgsqlDbType.Text, content.Category);
        command.Add("latitude", NpgsqlDbType.Numeric, content.Latitude);
        command.Add("longitude", NpgsqlDbType.Numeric, content.Longitude);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        await reader.ReadAsync(cancellationToken);
        return (reader.GetBoolean(0), reader.GetBoolean(1)) switch
        {
            (false, _) => new DecisionOutcome.UnknownCategory(),
            (_, false) => new DecisionOutcome.OutsideNepal(),
            _ => null
        };
    }

    private static async Task SaveOwnAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid placeId,
        PlaceContent content, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            UPDATE wecan.places
            SET name = @name, category_code = @category, address = @address, latitude = @latitude,
                longitude = @longitude, area_code = wecan.area_at(@latitude, @longitude), opening_hours = @hours,
                facilities = @facilities, updated_at = greatest(@now, created_at)
            WHERE id = @place
            """, connection, transaction);
        AddContent(command, content);
        command.Add("place", NpgsqlDbType.Uuid, placeId);
        command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(now));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    // Only what differs from the source is a correction. The area counts as one when the position was moved.
    private static async Task SaveCorrectionAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid placeId, PlaceContent content, StaffDecision decision, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            DELETE FROM wecan.place_corrections WHERE place_id = @place;
            INSERT INTO wecan.place_corrections (place_id, changes, replaced, corrected_by, corrected_at)
            SELECT e.place_id, jsonb_object_agg(k.key, k.value), jsonb_object_agg(k.key, e.content->k.key), @staff, @now
            FROM wecan.place_source_entries e
            CROSS JOIN LATERAL jsonb_each(@content || jsonb_build_object('area',
                CASE WHEN e.content->'latitude' = @content->'latitude' AND e.content->'longitude' = @content->'longitude'
                     THEN e.content->>'area' ELSE wecan.area_at(@latitude, @longitude) END)) k
            WHERE e.place_id = @place AND k.value IS DISTINCT FROM e.content->k.key
            GROUP BY e.place_id;
            SELECT wecan.show_places(ARRAY[@place], @now);
            """, connection, transaction);
        command.Add("place", NpgsqlDbType.Uuid, placeId);
        command.Add("content", NpgsqlDbType.Jsonb, JsonSerializer.Serialize(content, Format));
        command.Add("latitude", NpgsqlDbType.Numeric, content.Latitude);
        command.Add("longitude", NpgsqlDbType.Numeric, content.Longitude);
        command.Add("staff", NpgsqlDbType.Uuid, decision.StaffId);
        command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(decision.At));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    // The team saw what the source says now and stays with its correction.
    private static async Task KeepCorrectionAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid placeId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            UPDATE wecan.place_corrections c
            SET news_since = NULL,
                replaced = (SELECT jsonb_object_agg(k, e.content->k) FROM jsonb_object_keys(c.changes) k)
            FROM wecan.place_source_entries e
            WHERE c.place_id = @place AND e.place_id = c.place_id
            """, connection, transaction);
        command.Add("place", NpgsqlDbType.Uuid, placeId);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task SetStateAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid placeId,
        PlaceState state, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            "UPDATE wecan.places SET state = @state, updated_at = greatest(@now, created_at) WHERE id = @place",
            connection, transaction);
        command.Add("place", NpgsqlDbType.Uuid, placeId);
        command.Add("state", NpgsqlDbType.Smallint, (short)state);
        command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(now));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task SetCheckedAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid placeId,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("UPDATE wecan.places SET checked_at = @now WHERE id = @place",
            connection, transaction);
        command.Add("place", NpgsqlDbType.Uuid, placeId);
        command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(now));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static Task CloseAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, OpenCase? open,
        ReportCaseOutcome outcome, StaffDecision decision, CancellationToken cancellationToken) => open is null
            ? Task.CompletedTask
            : ModerationSql.CloseCaseAsync(connection, transaction, open.Id, outcome, decision.At, cancellationToken);

    private static Task RecordAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, StaffActionKind kind,
        Guid placeId, Guid? caseId, StaffDecision decision, CancellationToken cancellationToken) =>
        ModerationSql.RecordAsync(connection, transaction, kind, decision,
            new ModerationSql.Details(CaseId: caseId, Record: ReportTarget.Place, RecordId: placeId),
            cancellationToken);

    private static async Task<IReadOnlyList<PlaceCorrection>> ReadCorrectionsAsync(NpgsqlConnection connection,
        Guid placeId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT k, c.changes->>k, e.content->>k, c.replaced->>k
            FROM wecan.place_corrections c
            JOIN wecan.place_source_entries e ON e.place_id = c.place_id
            CROSS JOIN LATERAL jsonb_object_keys(c.changes) k
            WHERE c.place_id = @place
            ORDER BY k
            """, connection);
        command.Add("place", NpgsqlDbType.Uuid, placeId);
        var corrections = new List<PlaceCorrection>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            corrections.Add(new PlaceCorrection(reader.GetString(0), await reader.TextAsync(1, cancellationToken),
                await reader.TextAsync(2, cancellationToken), await reader.TextAsync(3, cancellationToken)));
        }

        return corrections;
    }

    private static async Task<IReadOnlyList<PlaceReport>> ReadReportsAsync(NpgsqlConnection connection, Guid placeId,
        CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand($"""
            SELECT reason, note, created_at FROM wecan.reports
            WHERE target_type = {(short)ReportTarget.Place} AND target_id = @place AND status = 1
            ORDER BY created_at, id LIMIT @most
            """, connection);
        command.Add("place", NpgsqlDbType.Uuid, placeId);
        command.Add("most", NpgsqlDbType.Integer, ModerationRules.ReportsShown);
        var reports = new List<PlaceReport>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            reports.Add(new PlaceReport((ReportReason)reader.GetInt16(0), await reader.TextAsync(1, cancellationToken),
                await reader.GetFieldValueAsync<DateTimeOffset>(2, cancellationToken)));
        }

        return reports;
    }

    private static async Task<StaffPlaceCard> ReadCardAsync(NpgsqlDataReader reader,
        CancellationToken cancellationToken) => new(reader.GetGuid(0), reader.GetString(1), reader.GetString(2),
        await reader.TextAsync(3, cancellationToken), AreaRow.Read(reader, 4), (PlaceSource)reader.GetInt16(12),
        (PlaceState)reader.GetInt16(13));

    private static void AddContent(NpgsqlCommand command, PlaceContent content)
    {
        command.Add("name", NpgsqlDbType.Text, content.Name);
        command.Add("category", NpgsqlDbType.Text, content.Category);
        command.Add("address", NpgsqlDbType.Text, (object?)content.Address ?? DBNull.Value);
        command.Add("latitude", NpgsqlDbType.Numeric, content.Latitude);
        command.Add("longitude", NpgsqlDbType.Numeric, content.Longitude);
        command.Add("hours", NpgsqlDbType.Text, (object?)content.OpeningHours ?? DBNull.Value);
        command.Add("facilities", NpgsqlDbType.Array | NpgsqlDbType.Text, content.Facilities.ToArray());
    }
}
