using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Discovery.Switches;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Discovery.Switches;

/// <summary>Asks <c>wecan.can_use_discovery</c>, which answers yes or no without exposing the account.</summary>
internal sealed class PostgresDiscoveryAccess(
    [FromKeyedServices(DependencyInjection.DiscoveryDatabase)] NpgsqlDataSource dataSource) : IDiscoveryAccess
{
    public async Task<bool> IsAllowedAsync(Guid userId, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand("SELECT wecan.can_use_discovery(@user)");
        command.Add("user", NpgsqlDbType.Uuid, userId);
        return (bool)(await command.ExecuteScalarAsync(cancellationToken))!;
    }
}
