using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Login.AddPassword;
using WeCan.Domain.Features.Login;
using WeCan.Infrastructure.Features.Registration;
using WeCan.Infrastructure.Identity;

namespace WeCan.Infrastructure.Features.Login.AddPassword;

/// <summary>Adds a first password to a Google or Apple account, on the password reset role.</summary>
/// <remarks>
/// <para>
/// The password reset role is the one role that writes password hashes, and it never reads them; whether a password
/// exists is answered by <c>wecan.user_has_password</c>, which returns only a yes or no.
/// </para>
/// <para>
/// The password is checked and hashed before the transaction, so no lock is held while Identity works. The transaction
/// then locks the account row and rechecks, in this order, that the account is active, that the calling session is
/// live and signed in recently, that the account has a confirmed email address or phone number to sign in with, and
/// that it still has no password. Two requests at once therefore add one password; the other is told one exists. A
/// new security stamp marks the credential change, as Identity does; sessions are kept.
/// </para>
/// </remarks>
internal sealed class PostgresPasswordAdditions(
    [FromKeyedServices(DependencyInjection.PasswordResetDatabase)] NpgsqlDataSource dataSource,
    IServiceScopeFactory scopes) : IPasswordAdditions
{
    public async Task<PasswordAdditionOutcome> AddAsync(Guid userId, Guid sessionId, DateTimeOffset signedInSince,
        string password, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(password);
        now = RegistrationSql.Truncate(now);
        var (problem, hash) = await PasswordHashing.HashAsync(scopes, userId, password);

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        string? email;
        bool hasContact;
        await using (var account = new NpgsqlCommand("""
            SELECT CASE WHEN email_confirmed THEN email END, email_confirmed OR phone_number_confirmed
            FROM wecan.users WHERE id = @user AND status = 1
            FOR UPDATE
            """, connection, transaction))
        {
            account.Add("user", NpgsqlDbType.Uuid, userId);
            await using var reader = await account.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken))
            {
                return new PasswordAdditionOutcome.Unavailable();
            }

            email = await reader.IsDBNullAsync(0, cancellationToken) ? null : reader.GetString(0);
            hasContact = reader.GetBoolean(1);
        }

        await using (var session = new NpgsqlCommand("""
            SELECT greatest(created_at, confirmed_at) >= @since FROM wecan.user_sessions
            WHERE id = @session AND user_id = @user AND revoked_at IS NULL AND expires_at > @now
            """, connection, transaction))
        {
            session.Add("session", NpgsqlDbType.Uuid, sessionId);
            session.Add("user", NpgsqlDbType.Uuid, userId);
            session.Add("since", NpgsqlDbType.TimestampTz, signedInSince);
            session.Add("now", NpgsqlDbType.TimestampTz, now);
            switch (await session.ExecuteScalarAsync(cancellationToken))
            {
                case null:
                    return new PasswordAdditionOutcome.Unavailable();
                case false:
                    return new PasswordAdditionOutcome.SignInTooOld();
            }
        }

        if (!hasContact)
        {
            return new PasswordAdditionOutcome.NoSignInContact();
        }

        await using (var existing = new NpgsqlCommand("SELECT wecan.user_has_password(@user)", connection, transaction))
        {
            existing.Add("user", NpgsqlDbType.Uuid, userId);
            if ((bool)(await existing.ExecuteScalarAsync(cancellationToken))!)
            {
                return new PasswordAdditionOutcome.AlreadySet();
            }
        }

        if (problem is { } refused)
        {
            return new PasswordAdditionOutcome.Rejected(refused);
        }

        await using (var command = new NpgsqlCommand("""
            UPDATE wecan.users
            SET password_hash = @hash, security_stamp = @stamp, concurrency_stamp = @concurrency
            WHERE id = @user
            """, connection, transaction))
        {
            command.Add("user", NpgsqlDbType.Uuid, userId);
            command.Add("hash", NpgsqlDbType.Text, hash!);
            command.Add("stamp", NpgsqlDbType.Text, Guid.NewGuid().ToString("N").ToUpperInvariant());
            command.Add("concurrency", NpgsqlDbType.Text, Guid.NewGuid().ToString("D"));
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await RegistrationSql.RecordEventAsync(connection, transaction, LoginEvents.PasswordAdded, now,
            cancellationToken, userId);
        await transaction.CommitAsync(cancellationToken);
        return new PasswordAdditionOutcome.Added(email);
    }
}
