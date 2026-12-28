using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Media.Storage;
using WeCan.Application.Features.Places.Places;
using WeCan.Application.Features.Profiles.ChoiceLists;
using WeCan.Application.Outcomes;
using WeCan.Application.Paging;
using WeCan.Domain.Features.Places;
using WeCan.Infrastructure.Features.Media;
using WeCan.Infrastructure.Features.Profiles.ChoiceLists;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Places;

/// <summary>The listed places on their own role, which reads nothing about people.</summary>
internal sealed class PostgresPlaces(
    [FromKeyedServices(DependencyInjection.PlacesDatabase)] NpgsqlDataSource dataSource,
    IPhotoStorage storage) : IPlaces
{
    // An area starts at column 6, and what only a place page shows at DetailStart.
    private const string CardColumns =
        $"p.id, p.name, c.code, c.name_en, c.name_ne, p.address, {AreaRow.Columns}, p.source, p.cover_key";

    private const int DetailStart = 16;

    private const string CardJoins = """
        LEFT JOIN wecan.place_categories c ON c.code = p.category_code
        LEFT JOIN wecan.area_choices a ON a.code = p.area_code
        """;

    public async Task<Outcome<Page<PlaceCard>>> BrowseAsync(Guid userId, PlaceFilter filter, PageRequest page,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        // The cursor names the last place shown. Its name is looked up, so a place that left the list since still says
        // where the next page starts. The first row says that the account may use Discovery, even when nothing is found.
        await using var command = dataSource.CreateCommand($"""
            SELECT {CardColumns}
            FROM (SELECT WHERE wecan.can_use_discovery(@user)) eligible
            LEFT JOIN LATERAL (
                SELECT * FROM wecan.listed_places l
                WHERE (@area::text IS NULL OR l.area_code = @area)
                  AND (cardinality(@categories) = 0 OR l.category_code = ANY(@categories))
                  AND (@text::text IS NULL OR l.search_words @@ wecan.search_query(@text))
                  AND (@after::uuid IS NULL OR (l.name, l.id) > (wecan.place_name(@after), @after))
                ORDER BY l.name, l.id
                LIMIT @limit
            ) p ON true
            {CardJoins}
            ORDER BY p.name, p.id
            """);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("area", NpgsqlDbType.Text, (object?)filter.AreaCode ?? DBNull.Value);
        command.Add("categories", NpgsqlDbType.Array | NpgsqlDbType.Text, filter.Categories.ToArray());
        command.Add("text", NpgsqlDbType.Text, (object?)filter.Text?.Value ?? DBNull.Value);
        command.Add("after", NpgsqlDbType.Uuid, (object?)page.After?.Id ?? DBNull.Value);
        command.Add("limit", NpgsqlDbType.Integer, page.Fetch);
        return await ReadCardsAsync(command, cancellationToken) is { } items
            ? new Outcome<Page<PlaceCard>>.Done(page.ToPage(items,
                item => new PageCursor(DateTimeOffset.UnixEpoch, item.Id)))
            : new Outcome<Page<PlaceCard>>.Refused(new Refusal.NotEligible());
    }

    public async Task<Outcome<PlaceDetails>> GetAsync(Guid userId, Guid placeId, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand($"""
            SELECT {CardColumns}, p.latitude, p.longitude, p.opening_hours, p.facilities, p.external_id, p.checked_at,
                   p.cover_credit_text, p.cover_credit_url
            FROM (SELECT WHERE wecan.can_use_discovery(@user)) eligible
            LEFT JOIN wecan.listed_places p ON p.id = @place
            {CardJoins}
            """);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("place", NpgsqlDbType.Uuid, placeId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return new Outcome<PlaceDetails>.Refused(new Refusal.NotEligible());
        }

        return await reader.IsDBNullAsync(0, cancellationToken)
            ? new Outcome<PlaceDetails>.Refused(new Refusal.NotFound())
            : new Outcome<PlaceDetails>.Done(new PlaceDetails(ReadCard(reader), reader.GetDecimal(DetailStart),
                reader.GetDecimal(DetailStart + 1),
                await reader.IsDBNullAsync(DetailStart + 2, cancellationToken)
                    ? null : reader.GetString(DetailStart + 2),
                await reader.GetFieldValueAsync<string[]>(DetailStart + 3, cancellationToken),
                await reader.IsDBNullAsync(DetailStart + 4, cancellationToken)
                    ? null : reader.GetString(DetailStart + 4),
                await reader.GetFieldValueAsync<DateTimeOffset>(DetailStart + 5, cancellationToken),
                await reader.IsDBNullAsync(DetailStart + 6, cancellationToken)
                    ? null : new PhotoCredit(reader.GetString(DetailStart + 6), reader.GetString(DetailStart + 7))));
    }

    public async Task<IReadOnlyList<PlaceCard>> FindAsync(Guid userId, IReadOnlyCollection<Guid> placeIds,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(placeIds);
        await using var command = dataSource.CreateCommand($"""
            SELECT {CardColumns}
            FROM wecan.listed_places p
            {CardJoins}
            WHERE p.id = ANY(@ids) AND wecan.can_use_discovery(@user)
            """);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("ids", NpgsqlDbType.Array | NpgsqlDbType.Uuid, placeIds.ToArray());
        return await ReadCardsAsync(command, cancellationToken) ?? [];
    }

    public async Task<Outcome<IReadOnlyList<Choice>>> CategoriesAsync(Guid userId, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand("""
            SELECT c.code, c.name_en, c.name_ne
            FROM (SELECT WHERE wecan.can_use_discovery(@user)) eligible
            LEFT JOIN wecan.place_categories c ON c.is_active
            ORDER BY c.name_en
            """);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        var categories = new List<Choice>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            categories.Add(new Choice(reader.GetString(0), reader.GetString(1), reader.GetString(2)));
        }

        return categories.Count > 0
            ? new Outcome<IReadOnlyList<Choice>>.Done(categories)
            : new Outcome<IReadOnlyList<Choice>>.Refused(new Refusal.NotEligible());
    }

    // Null when no row says that the account may use Discovery.
    private async Task<IReadOnlyList<PlaceCard>?> ReadCardsAsync(NpgsqlCommand command,
        CancellationToken cancellationToken)
    {
        List<PlaceCard>? cards = null;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            cards ??= [];
            if (!await reader.IsDBNullAsync(0, cancellationToken))
            {
                cards.Add(ReadCard(reader));
            }
        }

        return cards;
    }

    private PlaceCard ReadCard(NpgsqlDataReader reader) => new(reader.GetGuid(0), reader.GetString(1),
        new Choice(reader.GetString(2), reader.GetString(3), reader.GetString(4)),
        reader.IsDBNull(5) ? null : reader.GetString(5), AreaRow.Read(reader, 6),
        (PlaceSource)reader.GetInt16(DetailStart - 2), ShownPhoto.Read(reader, DetailStart - 1, storage));
}
