using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Opportunities.Opportunities;
using WeCan.Domain.Features.Opportunities;
using WeCan.Domain.Features.Safety;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Opportunities;

/// <summary>The part of a published listing that only staff change (decision C47), and what they read about it.</summary>
internal static class OpportunityChangeSql
{
    /// <summary>
    /// The copy that staff decide about, of a version <c>v</c> of the listing <c>l</c>. Its names are the members of the
    /// application's <c>CheckedContent</c>.
    /// </summary>
    public const string Copy = """
        jsonb_build_object(
            'title', v.title, 'description', v.description, 'category', c.name_en,
            'area', concat_ws(', ', a.name_en, a.district_en), 'workArrangement', @arrangements[v.arrangement],
            'closesAt', l.closes_at,
            'skills', (SELECT coalesce(jsonb_agg(k.name_en ORDER BY k.name_en), '[]')
                       FROM wecan.skills k WHERE k.code = ANY(v.skills)))
        """;

    /// <summary>The names in <see cref="Copy"/>, after a version <c>v</c>.</summary>
    public const string CopyJoins = """
        JOIN wecan.opportunity_categories c ON c.code = v.category_code
        LEFT JOIN wecan.area_choices a ON a.code = v.area_code
        """;

    /// <summary>The version of a stored listing <c>@id</c>, for <see cref="Copy"/>.</summary>
    public const string Stored = """
        SELECT false AS is_new, title, description, category_code, arrangement, area_code,
               ARRAY(SELECT skill_code FROM wecan.opportunity_skills WHERE opportunity_id = @id ORDER BY skill_code)
                   AS skills
        FROM wecan.opportunities WHERE id = @id
        """;

    /// <summary>The codes that <see cref="Copy"/> names.</summary>
    public static void AddArrangements(NpgsqlCommand command) => command.Add("arrangements",
        NpgsqlDbType.Array | NpgsqlDbType.Text, Enum.GetValues<WorkArrangement>().Select(OpportunityCodes.Code).ToArray());

    /// <summary>
    /// Splits a change of a published listing. Returns what applies at once, which is the deadline and the community, with
    /// everything else as staff approved it.
    /// </summary>
    public static async Task<(Listing AtOnce, bool Waits)> SplitAsync(NpgsqlConnection connection,
        NpgsqlTransaction transaction, Guid opportunityId, Listing listing, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(Stored, connection, transaction);
        command.Add("id", NpgsqlDbType.Uuid, opportunityId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        await reader.ReadAsync(cancellationToken);
        var approved = listing with
        {
            Title = reader.GetString(1),
            Description = reader.GetString(2),
            CategoryCode = reader.GetString(3),
            Arrangement = (WorkArrangement)reader.GetInt16(4),
            AreaCode = await reader.IsDBNullAsync(5, cancellationToken) ? null : reader.GetString(5)
        };
        // The skills are a list, which records compare by reference, so they are compared on their own.
        var skills = await reader.GetFieldValueAsync<string[]>(6, cancellationToken);
        return (approved with { Skills = skills }, approved != listing || !listing.Skills.ToHashSet().SetEquals(skills));
    }

    /// <summary>Sends the new version to staff, beside the one that others see.</summary>
    public static async Task ProposeAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid opportunityId, Listing listing, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand($"""
            WITH versions AS (
                {Stored}
                UNION ALL
                SELECT true, @title, @description, @category, @arrangement, @area, @skills
            ), copies AS (
                SELECT v.is_new, {Copy} AS copy
                FROM wecan.opportunities l CROSS JOIN versions v
                {CopyJoins}
                WHERE l.id = @id
            )
            SELECT wecan.propose_change({(short)ReportTarget.Opportunity}::smallint, l.id, l.publisher_id,
                jsonb_build_object('title', @title, 'description', @description, 'category', @category,
                                   'arrangement', @arrangement, 'areaCode', @area, 'skills', to_jsonb(@skills)),
                (SELECT copy FROM copies WHERE is_new), (SELECT copy FROM copies WHERE NOT is_new), @now)
            FROM wecan.opportunities l WHERE l.id = @id
            """, connection, transaction);
        command.Add("id", NpgsqlDbType.Uuid, opportunityId);
        command.Add("title", NpgsqlDbType.Text, listing.Title);
        command.Add("description", NpgsqlDbType.Text, listing.Description);
        command.Add("category", NpgsqlDbType.Text, listing.CategoryCode);
        command.Add("arrangement", NpgsqlDbType.Smallint, (short)listing.Arrangement);
        command.Add("area", NpgsqlDbType.Text, (object?)listing.AreaCode ?? DBNull.Value);
        // In one order, so the same change sent again is recognized.
        command.Add("skills", NpgsqlDbType.Array | NpgsqlDbType.Text,
            listing.Skills.Order(StringComparer.Ordinal).ToArray());
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        AddArrangements(command);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
