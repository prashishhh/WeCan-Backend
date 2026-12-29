using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Media.Storage;
using WeCan.Application.Features.Opportunities.Opportunities;
using WeCan.Application.Features.Plans;
using WeCan.Application.Features.Profiles.ChoiceLists;
using WeCan.Domain.Features.Opportunities;
using WeCan.Infrastructure.Features.Profiles;
using WeCan.Infrastructure.Features.Profiles.ChoiceLists;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Opportunities;

/// <summary>The parts of the queries about listings that several operations share.</summary>
internal static class OpportunitySql
{
    /// <summary>
    /// Whether <c>@user</c> may see the listing <c>l</c>. Its publisher always may. Others may while it is open and no
    /// block stands between them.
    /// </summary>
    public const string Visible = """
        (l.removed_at IS NULL
         AND (l.publisher_id = @user
              OR (l.state = 3 AND l.closes_at > @now AND wecan.may_interact(@user, l.publisher_id))))
        """;

    /// <summary>How many applications to the listing <c>l</c> of <c>@user</c> wait for an answer.</summary>
    public const string Waiting = """
        (SELECT count(*)::int FROM wecan.opportunity_applications w
         WHERE w.opportunity_id = l.id AND w.state = 1 AND wecan.may_interact(@user, w.applicant_id))
        """;

    /// <summary>The columns <see cref="ReadCard"/> expects, from <see cref="CardJoins"/>.</summary>
    public static readonly string CardColumns = $"""
        l.id, l.title, c.code, c.name_en, c.name_ne, s.codes, s.names_en, s.names_ne, l.arrangement, l.published_at,
        l.closes_at, l.state, l.publisher_id = @user, b.id, b.name, {GroupPersonSql.Columns("l.publisher_id")},
        {AreaRow.Columns}
        """;

    /// <summary>How many columns a card has.</summary>
    public const int CardWidth = 27;

    /// <summary>The joins of a card, after a listing <c>l</c>.</summary>
    public static readonly string CardJoins = $"""
        LEFT JOIN wecan.opportunity_categories c ON c.code = l.category_code
        LEFT JOIN wecan.area_choices a ON a.code = l.area_code
        LEFT JOIN LATERAL wecan.community_link(@user, l.publisher_id, l.community_id) b ON l.community_id IS NOT NULL
        LEFT JOIN LATERAL (
            SELECT array_agg(k.code ORDER BY k.name_en) AS codes, array_agg(k.name_en ORDER BY k.name_en) AS names_en,
                   array_agg(k.name_ne ORDER BY k.name_en) AS names_ne
            FROM wecan.opportunity_skills w JOIN wecan.skills k ON k.code = w.skill_code
            WHERE w.opportunity_id = l.id) s ON true
        {GroupPersonSql.Joins("l.publisher_id")}
        """;

    /// <summary>Reads a card whose columns start at the first one.</summary>
    public static OpportunityCard ReadCard(NpgsqlDataReader reader, IPhotoStorage storage) => new(reader.GetGuid(0),
        reader.GetString(1), new Choice(reader.GetString(2), reader.GetString(3), reader.GetString(4)),
        ReadSkills(reader), (WorkArrangement)reader.GetInt16(8),
        reader.IsDBNull(19) ? null : AreaRow.Read(reader, 19), GroupPersonSql.Read(reader, 15, storage),
        ReadTime(reader, 9), ReadTime(reader, 10), (OpportunityState)reader.GetInt16(11), reader.GetBoolean(12),
        reader.IsDBNull(13) ? null : new PlanCommunity(reader.GetGuid(13), reader.GetString(14)));

    /// <summary>A moment, or null.</summary>
    public static DateTimeOffset? ReadTime(NpgsqlDataReader reader, int column) =>
        reader.IsDBNull(column) ? null : reader.GetFieldValue<DateTimeOffset>(column);

    /// <summary>A listing under a lock that lets its changes take turns.</summary>
    public sealed record LockedListing(Guid PublisherId, OpportunityState State, DateTimeOffset? PublishedAt,
        DateTimeOffset? ClosesAt, Guid? CommunityId)
    {
        /// <summary>
        /// Whether it is closed or expired. The time counts, also when the job that ends a public one is late.
        /// </summary>
        public bool IsOver(DateTimeOffset now) => State > OpportunityState.Published
            || (State is OpportunityState.Published && ClosesAt <= now);
    }

    /// <summary>Locks a listing and reads it. Returns null when there is none or staff removed it.</summary>
    public static async Task<LockedListing?> LockAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid opportunityId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT publisher_id, state, published_at, closes_at, community_id
            FROM wecan.opportunities WHERE id = @id AND removed_at IS NULL FOR UPDATE
            """, connection, transaction);
        command.Add("id", NpgsqlDbType.Uuid, opportunityId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new LockedListing(reader.GetGuid(0), (OpportunityState)reader.GetInt16(1), ReadTime(reader, 2),
                ReadTime(reader, 3), await reader.IsDBNullAsync(4, cancellationToken) ? null : reader.GetGuid(4))
            : null;
    }

    /// <summary>Closes or expires a listing with everything that belongs to it.</summary>
    public static async Task CloseAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid opportunityId,
        OpportunityState state, DateTimeOffset at, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("SELECT wecan.close_opportunity(@id, @state, @at)", connection,
            transaction);
        command.Add("id", NpgsqlDbType.Uuid, opportunityId);
        command.Add("state", NpgsqlDbType.Smallint, (short)state);
        command.Add("at", NpgsqlDbType.TimestampTz, at);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static Choice[] ReadSkills(NpgsqlDataReader reader)
    {
        if (reader.IsDBNull(5))
        {
            return [];
        }

        var english = reader.GetFieldValue<string[]>(6);
        var nepali = reader.GetFieldValue<string[]>(7);
        return [.. reader.GetFieldValue<string[]>(5).Select((code, i) => new Choice(code, english[i], nepali[i]))];
    }
}
