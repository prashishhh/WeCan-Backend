using System.Collections.Frozen;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using WeCan.Application.Features.Discovery.Switches;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Infrastructure.Features.Discovery.Switches;

/// <summary>The feature switches from the database, kept in memory for 15 seconds.</summary>
/// <remarks>
/// A feature that is turned off therefore closes on every server within 15 seconds, without a new release. When the
/// switches cannot be read, the request fails rather than opening a feature.
/// </remarks>
internal sealed class PostgresFeatureSwitches(
    [FromKeyedServices(DependencyInjection.DiscoveryDatabase)] NpgsqlDataSource dataSource, TimeProvider clock)
    : IFeatureSwitches
{
    private static readonly TimeSpan KeptFor = TimeSpan.FromSeconds(15);
    private volatile Loaded? loaded;

    private sealed record Loaded(FrozenSet<DiscoveryFeature> On, long At);

    public async Task<IReadOnlySet<DiscoveryFeature>> OnAsync(CancellationToken cancellationToken)
    {
        var current = loaded;
        if (current is null || clock.GetElapsedTime(current.At) >= KeptFor)
        {
            var at = clock.GetTimestamp();
            loaded = current = new Loaded(await ReadAsync(cancellationToken), at);
        }

        return current.On;
    }

    private async Task<FrozenSet<DiscoveryFeature>> ReadAsync(CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand("SELECT feature FROM wecan.feature_switches WHERE is_on");
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var on = new List<DiscoveryFeature>();
        while (await reader.ReadAsync(cancellationToken))
        {
            on.Add((DiscoveryFeature)reader.GetInt16(0));
        }

        return on.ToFrozenSet();
    }
}
