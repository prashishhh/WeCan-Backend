using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Places.RefreshPlaces;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Places;

/// <summary>Refreshes on the Places role. One function applies a reading, so the role never changes a place itself.</summary>
internal sealed class PostgresPlaceRefreshes(
    [FromKeyedServices(DependencyInjection.PlacesDatabase)] NpgsqlDataSource dataSource) : IPlaceRefreshes
{
    /// <summary>The first refresh finds the area of every place, which takes some seconds.</summary>
    private const int ApplySeconds = 300;

    private static readonly JsonSerializerOptions Format = new(JsonSerializerDefaults.Web);

    /// <summary>The names under which the database keeps what the source says.</summary>
    private sealed record Content(string Name, string Category, string? Address, decimal Latitude, decimal Longitude,
        string? OpeningHours, IReadOnlyList<string> Facilities);

    public async Task<Guid?> BeginAsync(TimeSpan every, TimeSpan again, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand("SELECT wecan.begin_place_refresh(@every, @again, @now)");
        command.Add("every", NpgsqlDbType.Interval, every);
        command.Add("again", NpgsqlDbType.Interval, again);
        command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(now));
        return await command.ExecuteScalarAsync(cancellationToken) as Guid?;
    }

    public async Task<PlaceRefresh> ApplyAsync(Guid refreshId, IReadOnlyList<SourcePlace> places, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(places);
        await using var command = dataSource.CreateCommand("""
            SELECT new_outcome, new_added, new_changed, new_missing
            FROM wecan.refresh_places(@refresh, @ids, @contents, @now)
            """);
        command.CommandTimeout = ApplySeconds;
        command.Add("refresh", NpgsqlDbType.Uuid, refreshId);
        command.Add("ids", NpgsqlDbType.Array | NpgsqlDbType.Text, places.Select(place => place.ExternalId).ToArray());
        command.Add("contents", NpgsqlDbType.Array | NpgsqlDbType.Jsonb, places.Select(place =>
            JsonSerializer.Serialize(new Content(place.Name, place.CategoryCode, place.Address, place.Latitude,
                place.Longitude, place.OpeningHours, place.Facilities), Format)).ToArray());
        command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(now));
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        await reader.ReadAsync(cancellationToken);
        const short Refused = 2;
        return new PlaceRefresh(reader.GetInt16(0) == Refused, reader.GetInt32(1), reader.GetInt32(2),
            reader.GetInt32(3));
    }

    public async Task FailAsync(Guid refreshId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand("""
            UPDATE wecan.place_refreshes SET outcome = 3, finished_at = greatest(@now, started_at)
            WHERE id = @refresh AND outcome IS NULL
            """);
        command.Add("refresh", NpgsqlDbType.Uuid, refreshId);
        command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(now));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
