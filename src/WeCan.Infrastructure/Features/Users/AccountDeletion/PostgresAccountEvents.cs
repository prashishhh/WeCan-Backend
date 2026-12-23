using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using WeCan.Application.Features.Users.AccountDeletion;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Users.AccountDeletion;

/// <summary>Records account events on the account deletion role, which may add events but never read them.</summary>
internal sealed class PostgresAccountEvents(
    [FromKeyedServices(DependencyInjection.AccountDeletionDatabase)] NpgsqlDataSource dataSource) : IAccountEvents
{
    public async Task RecordAsync(string eventType, Guid userId, DateTimeOffset occurredAt,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(eventType);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await RegistrationSql.RecordEventAsync(connection, transaction, eventType,
            RegistrationSql.Truncate(occurredAt), cancellationToken, userId);
        await transaction.CommitAsync(cancellationToken);
    }
}
