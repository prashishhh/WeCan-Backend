using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Plans;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Plans;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Plans;

/// <summary>What activities and events ask the database about a plan in the same way.</summary>
internal static class PlanSql
{
    /// <summary>How many columns come before those that a feature adds to its allowance.</summary>
    public const int AllowanceWidth = 3;

    /// <summary>
    /// What <see cref="ReadAllowanceAsync{T}"/> expects after the check of the account, from the newest <c>@most</c> plans
    /// of the window: how many there are, and when the oldest of them leaves it.
    /// </summary>
    public const string AllowanceColumns = "count(*)::int, min(created_at) + @window";

    /// <summary>Reads how many plans a person can still create, by the rule that creating one asks again.</summary>
    /// <param name="command">One row with whether the account may use Discovery and <see cref="AllowanceColumns"/>.</param>
    /// <param name="userId">Whose plans they are.</param>
    /// <param name="most">The most plans within the window.</param>
    /// <param name="window">How long each one counts.</param>
    /// <param name="now">The current time.</param>
    /// <param name="read">Adds what the feature selected after <see cref="AllowanceWidth"/> columns.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    public static async Task<Outcome<T>> ReadAllowanceAsync<T>(NpgsqlCommand command, Guid userId, int most,
        TimeSpan window, DateTimeOffset now, Func<NpgsqlDataReader, PlanAllowance, T> read,
        CancellationToken cancellationToken)
    {
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(now));
        command.Add("window", NpgsqlDbType.Interval, window);
        command.Add("most", NpgsqlDbType.Integer, most);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        await reader.ReadAsync(cancellationToken);
        if (!reader.GetBoolean(0))
        {
            return new Outcome<T>.Refused(new Refusal.NotEligible());
        }

        var left = most - reader.GetInt32(1);
        return new Outcome<T>.Done(read(reader, new PlanAllowance(left,
            left > 0 ? null : await reader.GetFieldValueAsync<DateTimeOffset>(2, cancellationToken))));
    }

    /// <summary>What the people of a published plan are told about a change that applied at once.</summary>
    public static PlanChanges Changes(bool moved, bool rescheduled) =>
        (moved ? PlanChanges.Place : PlanChanges.None) | (rescheduled ? PlanChanges.Time : PlanChanges.None);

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

    /// <summary>
    /// Checks the place that a plan names, and returns the text that says where it is. A chosen place has to be listed and
    /// in the area of the plan. The one that the stored plan names already may stay after it left the list, so its owner
    /// can still correct the time.
    /// </summary>
    /// <param name="connection">An open connection of a role that keeps plans.</param>
    /// <param name="transaction">The transaction of the change.</param>
    /// <param name="wanted">The place and the area of the changed plan.</param>
    /// <param name="text">What the owner wrote about the place, or null to name it by its name and address.</param>
    /// <param name="current">The place and the area of the stored plan, or null for a new one.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    public static async Task<Outcome<string?>> PlaceTextAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        PlanPlace wanted, string? text, PlanPlace? current, CancellationToken cancellationToken)
    {
        if (wanted.Id is not { } placeId || (text is not null && wanted == current))
        {
            return new Outcome<string?>.Done(text);
        }

        return await FindPlaceAsync(connection, transaction, placeId, cancellationToken) is { } place
            && place.AreaCode == wanted.AreaCode
                ? new Outcome<string?>.Done(text ?? place.Label)
                : new Outcome<string?>.Refused(new Refusal.Invalid("placeId"));
    }

    /// <summary>
    /// Whether a draft may go public with the place that it names. The place can leave the list while the draft waits.
    /// </summary>
    public static async Task<bool> IsPlaceListedAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        PlanPlace place, CancellationToken cancellationToken) => place.Id is not { } placeId
            || await FindPlaceAsync(connection, transaction, placeId, cancellationToken) is not null;

    private static async Task<(string AreaCode, string Label)?> FindPlaceAsync(NpgsqlConnection connection,
        NpgsqlTransaction transaction, Guid placeId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("SELECT area_code, label FROM wecan.plan_place(@place)", connection,
            transaction);
        command.Add("place", NpgsqlDbType.Uuid, placeId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? (reader.GetString(0), reader.GetString(1)) : null;
    }
}

/// <summary>Where a plan takes place.</summary>
/// <param name="Id">The place chosen from the list, or null.</param>
/// <param name="AreaCode">The city or municipality.</param>
internal sealed record PlanPlace(Guid? Id, string AreaCode);
