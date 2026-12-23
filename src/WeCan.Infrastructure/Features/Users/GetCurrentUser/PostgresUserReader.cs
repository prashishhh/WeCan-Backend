using Npgsql;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Domain.Features.Users;

namespace WeCan.Infrastructure.Features.Users.GetCurrentUser;

/// <summary>Reads profile accounts through the read-only <c>wecan_reader</c> role.</summary>
internal sealed class PostgresUserReader(NpgsqlDataSource dataSource) : IUserReader
{
    private const string Columns = """
        SELECT u.id, p.display_name, u.status, u.is_suspended
        FROM wecan.users AS u
        JOIN wecan.user_profiles AS p ON p.user_id = u.id
        """;

    public async Task<User?> FindAsync(string issuer, string subject, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand(Columns + "\nWHERE issuer = $1 AND subject = $2");
        command.Parameters.AddWithValue(issuer);
        command.Parameters.AddWithValue(subject);
        return await ReadAsync(command, cancellationToken);
    }

    public async Task<User?> FindByIdAsync(Guid userId, CancellationToken cancellationToken)
    {
        // Accounts linked to an external issuer are reachable only through that issuer's tokens.
        await using var command = dataSource.CreateCommand(Columns + "\nWHERE u.id = $1 AND u.issuer IS NULL");
        command.Parameters.AddWithValue(userId);
        return await ReadAsync(command, cancellationToken);
    }

    private static async Task<User?> ReadAsync(NpgsqlCommand command, CancellationToken cancellationToken)
    {
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new User(reader.GetGuid(0), reader.GetString(1), (AccountStatus)reader.GetInt16(2), reader.GetBoolean(3))
            : null;
    }
}
