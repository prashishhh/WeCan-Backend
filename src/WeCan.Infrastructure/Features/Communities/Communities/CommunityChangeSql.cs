using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Communities.Communities;
using WeCan.Domain.Features.Communities;
using WeCan.Domain.Features.Safety;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Communities.Communities;

/// <summary>The part of an active community that only staff change (decision C47), and what they read about it.</summary>
internal static class CommunityChangeSql
{
    /// <summary>
    /// The copy that staff decide about, of a version <c>v</c> of the community <c>c</c>. Its names are the members of the
    /// application's <c>CheckedContent</c>.
    /// </summary>
    public const string Copy = """
        jsonb_build_object(
            'title', v.name, 'description', v.description, 'rules', v.rules, 'category', k.name_en,
            'scope', @scopes[v.scope], 'area', concat_ws(', ', z.name_en, z.district_en),
            'visibility', @visibilities[v.visibility], 'joining', @joinings[c.joining])
        """;

    /// <summary>The names in <see cref="Copy"/>, after a version <c>v</c>.</summary>
    public const string CopyJoins = """
        JOIN wecan.activity_categories k ON k.code = v.category_code
        LEFT JOIN wecan.area_choices z ON z.code = v.area_code
        """;

    /// <summary>The codes that <see cref="Copy"/> names.</summary>
    public static void AddCodes(NpgsqlCommand command)
    {
        command.Add("scopes", NpgsqlDbType.Array | NpgsqlDbType.Text,
            Enum.GetValues<CommunityScope>().Select(CommunityCodes.Code).ToArray());
        command.Add("visibilities", NpgsqlDbType.Array | NpgsqlDbType.Text,
            Enum.GetValues<CommunityVisibility>().Select(CommunityCodes.Code).ToArray());
        command.Add("joinings", NpgsqlDbType.Array | NpgsqlDbType.Text,
            Enum.GetValues<CommunityJoining>().Select(CommunityCodes.Code).ToArray());
    }

    /// <summary>
    /// Splits a change of an active community. Returns what applies at once: how people join, and a visibility for fewer
    /// people. The rest stays as staff approved it. Something waits when the result differs from the plan.
    /// </summary>
    public static async Task<CommunityPlan> AtOnceAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid communityId, CommunityPlan plan, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT name, description, rules, category_code, scope, area_code, visibility
            FROM wecan.communities WHERE id = @id
            """, connection, transaction);
        command.Add("id", NpgsqlDbType.Uuid, communityId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        await reader.ReadAsync(cancellationToken);
        var visibility = (CommunityVisibility)reader.GetInt16(6);
        return plan with
        {
            Name = reader.GetString(0),
            Description = reader.GetString(1),
            Rules = reader.GetString(2),
            CategoryCode = reader.GetString(3),
            Scope = (CommunityScope)reader.GetInt16(4),
            AreaCode = await reader.IsDBNullAsync(5, cancellationToken) ? null : reader.GetString(5),
            Visibility = plan.Visibility > visibility ? plan.Visibility : visibility
        };
    }

    /// <summary>Sends the new version to staff, beside the one that others see.</summary>
    public static async Task ProposeAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid communityId,
        Guid userId, CommunityPlan plan, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand($"""
            WITH versions AS (
                SELECT false AS is_new, name, description, rules, category_code, scope, area_code, visibility
                FROM wecan.communities WHERE id = @id
                UNION ALL
                SELECT true, @name, @description, @rules, @category, @scope, @area, @visibility
            ), copies AS (
                SELECT v.is_new, {Copy} AS copy
                FROM wecan.communities c CROSS JOIN versions v
                {CopyJoins}
                WHERE c.id = @id
            )
            SELECT wecan.propose_change({(short)ReportTarget.Community}::smallint, @id, @user,
                jsonb_build_object('name', @name, 'description', @description, 'rules', @rules, 'category', @category,
                                   'scope', @scope, 'areaCode', @area, 'visibility', @visibility),
                (SELECT copy FROM copies WHERE is_new), (SELECT copy FROM copies WHERE NOT is_new), @now)
            """, connection, transaction);
        command.Add("id", NpgsqlDbType.Uuid, communityId);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("name", NpgsqlDbType.Text, plan.Name);
        command.Add("description", NpgsqlDbType.Text, plan.Description);
        command.Add("rules", NpgsqlDbType.Text, plan.Rules);
        command.Add("category", NpgsqlDbType.Text, plan.CategoryCode);
        command.Add("scope", NpgsqlDbType.Smallint, (short)plan.Scope);
        command.Add("area", NpgsqlDbType.Text, (object?)plan.AreaCode ?? DBNull.Value);
        command.Add("visibility", NpgsqlDbType.Smallint, (short)plan.Visibility);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        AddCodes(command);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
