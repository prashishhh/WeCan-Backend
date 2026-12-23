using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Login.SignIn;

namespace WeCan.Infrastructure.Features.Login.SignIn;

/// <summary>Writes sign-in security events through the sign-in role, which may only insert them.</summary>
internal sealed class PostgresLoginEvents(
    [FromKeyedServices(DependencyInjection.SignInDatabase)] NpgsqlDataSource dataSource) : ILoginEvents
{
    public async Task RecordAsync(string eventType, Guid? userId, DateTimeOffset occurredAt,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(eventType);
        await using var command = dataSource.CreateCommand("""
            INSERT INTO wecan.user_security_events (id, user_id, event_type, created_at)
            VALUES (@id, @user, @type, @at)
            """);
        command.Parameters.Add(new NpgsqlParameter("id", NpgsqlDbType.Uuid) { Value = Guid.CreateVersion7() });
        command.Parameters.Add(new NpgsqlParameter("user", NpgsqlDbType.Uuid) { Value = userId ?? (object)DBNull.Value });
        command.Parameters.Add(new NpgsqlParameter("type", NpgsqlDbType.Text) { Value = eventType });
        command.Parameters.Add(new NpgsqlParameter("at", NpgsqlDbType.TimestampTz) { Value = occurredAt.UtcDateTime });
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
