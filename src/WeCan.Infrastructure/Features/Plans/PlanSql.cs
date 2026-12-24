using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Outcomes;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Plans;

/// <summary>What activities and events ask the database about a plan in the same way.</summary>
internal static class PlanSql
{
    /// <summary>
    /// The first of the category, area and community that a person may not choose, or null. The community that the plan
    /// names already may stay, so somebody who left it can still correct the time.
    /// </summary>
    /// <param name="connection">An open connection of a role that keeps plans.</param>
    /// <param name="transaction">The transaction of the change.</param>
    /// <param name="userId">Whose plan it is.</param>
    /// <param name="categoryCode">The chosen category.</param>
    /// <param name="areaCode">The chosen city or municipality.</param>
    /// <param name="communityId">The chosen community, or null.</param>
    /// <param name="currentCommunityId">The community that the stored plan names, or null.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    public static async Task<Refusal?> UnknownChoiceAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid userId, string categoryCode, string areaCode, Guid? communityId, Guid? currentCommunityId,
        CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT EXISTS (SELECT FROM wecan.activity_categories WHERE is_active AND code = @category),
                   EXISTS (SELECT FROM wecan.area_choices WHERE is_active AND code = @area)
            """, connection, transaction);
        command.Add("category", NpgsqlDbType.Text, categoryCode);
        command.Add("area", NpgsqlDbType.Text, areaCode);
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
        {
            await reader.ReadAsync(cancellationToken);
            if (!reader.GetBoolean(0) || !reader.GetBoolean(1))
            {
                return new Refusal.Invalid(reader.GetBoolean(0) ? "areaCode" : "category");
            }
        }

        return communityId == currentCommunityId
            || await MayLinkAsync(connection, transaction, userId, communityId, cancellationToken)
                ? null
                : new Refusal.Invalid("communityId");
    }

    /// <summary>
    /// Whether a person may make a plan for a community now. A draft can wait while its owner leaves the community that it
    /// names, or while that one closes, so publishing asks again. No community is always fine.
    /// </summary>
    public static async Task<bool> MayLinkAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid userId,
        Guid? communityId, CancellationToken cancellationToken)
    {
        if (communityId is null)
        {
            return true;
        }

        await using var command = new NpgsqlCommand("SELECT wecan.may_link_community(@user, @community)", connection,
            transaction);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("community", NpgsqlDbType.Uuid, communityId);
        return (bool)(await command.ExecuteScalarAsync(cancellationToken))!;
    }
}
