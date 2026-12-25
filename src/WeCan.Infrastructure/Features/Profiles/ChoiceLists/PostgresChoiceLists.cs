using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Profiles.ChoiceLists;
using WeCan.Domain.Features.Profiles;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Profiles.ChoiceLists;

/// <summary>The choice lists on the Discovery profile role.</summary>
/// <remarks>
/// Every query starts from one row that says whether the account may use Discovery and joins the list to it, so an
/// eligible account always gets at least that row and an ineligible one gets none.
/// </remarks>
internal sealed class PostgresChoiceLists(
    [FromKeyedServices(DependencyInjection.DiscoveryProfileDatabase)] NpgsqlDataSource dataSource) : IChoiceLists
{
    public Task<IReadOnlyList<Choice>?> InterestsAsync(Guid userId, CancellationToken cancellationToken) =>
        ListAsync("""
            SELECT c.code, c.name_en, c.name_ne
            FROM (SELECT WHERE wecan.can_use_discovery(@user)) eligible
            LEFT JOIN wecan.interests c ON c.is_active
            ORDER BY c.name_en
            """, userId, cancellationToken);

    public Task<IReadOnlyList<Choice>?> LanguagesAsync(Guid userId, CancellationToken cancellationToken) =>
        ListAsync("""
            SELECT c.code, c.name_en, c.name_ne
            FROM (SELECT WHERE wecan.can_use_discovery(@user)) eligible
            LEFT JOIN wecan.languages c ON c.is_active
            ORDER BY c.name_en
            """, userId, cancellationToken);

    public Task<IReadOnlyList<Choice>?> ActivityCategoriesAsync(Guid userId, CancellationToken cancellationToken) =>
        ListAsync("""
            SELECT c.code, c.name_en, c.name_ne
            FROM (SELECT WHERE wecan.can_use_discovery(@user)) eligible
            LEFT JOIN wecan.activity_categories c ON c.is_active
            ORDER BY c.code = 'other', c.name_en
            """, userId, cancellationToken);

    // The text is compared as a plain string, never as a pattern, so % and _ have no special meaning.
    public async Task<IReadOnlyList<AreaChoice>?> SearchAreasAsync(Guid userId, AreaQuery query,
        CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand($"""
            SELECT {AreaRow.Columns}
            FROM (SELECT wecan.fold_area_name(@query) AS text WHERE wecan.can_use_discovery(@user)) q
            LEFT JOIN LATERAL (
                SELECT c.*,
                       CASE WHEN starts_with(wecan.fold_area_name(c.name_en), q.text)
                              OR starts_with(wecan.fold_area_name(c.name_ne), q.text) THEN 1
                            WHEN strpos(wecan.fold_area_name(c.name_en), q.text) > 0
                              OR strpos(wecan.fold_area_name(c.name_ne), q.text) > 0 THEN 2
                            WHEN starts_with(wecan.fold_area_name(c.district_en), q.text)
                              OR starts_with(wecan.fold_area_name(c.district_ne), q.text) THEN 3
                       END AS rank
                FROM wecan.area_choices c WHERE c.is_active
            ) a ON a.rank IS NOT NULL
            ORDER BY a.rank, a.kind, a.name_en, a.code
            LIMIT @limit
            """);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("query", NpgsqlDbType.Text, query.Value);
        command.Add("limit", NpgsqlDbType.Integer, AreaQuery.ResultLimit);
        return await ReadAsync(command, reader => AreaRow.Read(reader, 0), cancellationToken);
    }

    private async Task<IReadOnlyList<Choice>?> ListAsync(string sql, Guid userId, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand(sql);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        return await ReadAsync(command,
            reader => new Choice(reader.GetString(0), reader.GetString(1), reader.GetString(2)), cancellationToken);
    }

    private static async Task<IReadOnlyList<T>?> ReadAsync<T>(NpgsqlCommand command, Func<NpgsqlDataReader, T> read,
        CancellationToken cancellationToken)
    {
        List<T>? items = null;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            items ??= [];
            if (!await reader.IsDBNullAsync(0, cancellationToken))
            {
                items.Add(read(reader));
            }
        }

        return items;
    }
}
