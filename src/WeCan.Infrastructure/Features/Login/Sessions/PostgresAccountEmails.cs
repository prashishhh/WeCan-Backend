using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Login.Sessions;

namespace WeCan.Infrastructure.Features.Login.Sessions;

/// <summary>Reads an account's confirmed email address through the accounts role, which already holds it.</summary>
internal sealed class PostgresAccountEmails(
    [FromKeyedServices(DependencyInjection.AccountsDatabase)] NpgsqlDataSource dataSource) : IAccountEmails
{
    public async Task<string?> FindConfirmedAsync(Guid userId, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand("""
            SELECT email FROM wecan.users WHERE id = @user AND email_confirmed AND email IS NOT NULL
            """);
        command.Parameters.Add(new NpgsqlParameter("user", NpgsqlDbType.Uuid) { Value = userId });
        return await command.ExecuteScalarAsync(cancellationToken) as string;
    }
}
