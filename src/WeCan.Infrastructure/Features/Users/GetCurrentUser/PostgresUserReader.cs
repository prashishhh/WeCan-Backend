using Npgsql;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Domain.Features.Users;

namespace WeCan.Infrastructure.Features.Users.GetCurrentUser;

internal sealed class PostgresUserReader(NpgsqlDataSource dataSource) : IUserReader
{
    public async Task<User?> FindAsync(string issuer, string subject, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand("""
            SELECT u.id, p.display_name, u.status, u.is_suspended
            FROM wecan.users AS u
            JOIN wecan.user_profiles AS p ON p.user_id = u.id
            WHERE issuer = $1 AND subject = $2
            """);
        command.Parameters.AddWithValue(issuer);
        command.Parameters.AddWithValue(subject);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new User(reader.GetGuid(0), reader.GetString(1), (AccountStatus)reader.GetInt16(2), reader.GetBoolean(3))
            : null;
    }
}
