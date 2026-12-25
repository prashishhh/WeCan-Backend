using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Discovery.CleanUpDiscovery;
using WeCan.Domain.Features.Staff;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Staff.Sessions;

/// <summary>
/// Removes staff sessions and invitations 30 days after they stopped working. The record of staff actions keeps every
/// sign-in and invitation for good.
/// </summary>
internal sealed class PostgresStaffCleanup(
    [FromKeyedServices(DependencyInjection.StaffDatabase)] NpgsqlDataSource dataSource, TimeProvider clock)
    : IDiscoveryCleanup
{
    public string Name => "staff sessions";

    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand("""
            DELETE FROM wecan.staff_sessions WHERE least(expires_at, ended_at) <= @before;
            DELETE FROM wecan.staff_invitations WHERE least(expires_at, ended_at) <= @before;
            """);
        command.Add("before", NpgsqlDbType.TimestampTz, clock.GetUtcNow() - StaffRules.EndedKeptFor);
        return await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
