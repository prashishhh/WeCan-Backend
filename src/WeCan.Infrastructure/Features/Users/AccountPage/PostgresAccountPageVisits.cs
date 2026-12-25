using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Users.AccountPage;
using WeCan.Domain.Features.Moderation;
using WeCan.Domain.Features.Safety;
using WeCan.Domain.Features.Users;
using WeCan.Infrastructure.Features.Moderation;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Users.AccountPage;

/// <summary>
/// Visits of the account page on the account deletion role. Restrictions and appeals are reached only through functions
/// that answer for one account.
/// </summary>
internal sealed class PostgresAccountPageVisits(
    [FromKeyedServices(DependencyInjection.AccountDeletionDatabase)] NpgsqlDataSource dataSource) : IAccountPageVisits
{
    public async Task<AccountStanding?> FindStandingAsync(Guid userId, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand("""
            SELECT u.status, u.deletion_due_at, r.kind, r.rule, r.started_at, r.ends_at, r.appeal
            FROM wecan.users u LEFT JOIN LATERAL wecan.restriction_in_force(u.id) r ON true
            WHERE u.id = @user AND u.status <> 5
            """);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return null;
        }

        var restriction = await reader.IsDBNullAsync(2, cancellationToken) ? null
            : new OwnRestriction((RestrictionKind)reader.GetInt16(2), (ReportReason)reader.GetInt16(3),
                await reader.GetFieldValueAsync<DateTimeOffset>(4, cancellationToken),
                await reader.TimeAsync(5, cancellationToken), (AppealState)reader.GetInt16(6));
        return new AccountStanding((AccountStatus)reader.GetInt16(0), await reader.TimeAsync(1, cancellationToken),
            restriction);
    }

    public async Task CreateAsync(Guid userId, string token, string? credentialStamp, DateTimeOffset now,
        DateTimeOffset expiresAt, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(token);
        await using var command = dataSource.CreateCommand("""
            INSERT INTO wecan.account_page_visits (id, user_id, token_hash, credential_stamp, created_at, expires_at)
            VALUES (@id, @user, @hash, @stamp, @now, @expires)
            """);
        command.Add("id", NpgsqlDbType.Uuid, Guid.CreateVersion7());
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("hash", NpgsqlDbType.Bytea, Hash(token));
        command.Add("stamp", NpgsqlDbType.Text, (object?)credentialStamp ?? DBNull.Value);
        command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(now));
        command.Add("expires", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(expiresAt));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<ProvenAccount?> UseAsync(string token, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(token);
        // A password reset since the proof changed the stamp, and the password that opened the page is no longer valid.
        await using var command = dataSource.CreateCommand("""
            WITH used AS (
                UPDATE wecan.account_page_visits SET used_at = @now
                WHERE token_hash = @hash AND used_at IS NULL AND expires_at > @now
                RETURNING user_id, credential_stamp
            )
            SELECT v.user_id, v.credential_stamp FROM used v JOIN wecan.users u ON u.id = v.user_id
            WHERE v.credential_stamp IS NULL OR v.credential_stamp = u.security_stamp
            """);
        command.Add("hash", NpgsqlDbType.Bytea, Hash(token));
        command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(now));
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new ProvenAccount(reader.GetGuid(0), await reader.TextAsync(1, cancellationToken)) : null;
    }

    public async Task<bool> AppealAsync(Guid userId, string text, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand("SELECT wecan.send_appeal(@id, @user, @text, @now)");
        command.Add("id", NpgsqlDbType.Uuid, Guid.CreateVersion7());
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("text", NpgsqlDbType.Text, text);
        command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(now));
        return (bool)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    // Only a hash of the random token is stored; the token itself has 256 bits, so no key is needed.
    private static byte[] Hash(string token) => SHA256.HashData(Encoding.UTF8.GetBytes(token));
}
