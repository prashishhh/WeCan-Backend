using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Staff.Invitations;
using WeCan.Domain.Features.Staff;
using WeCan.Infrastructure.Features.Registration;
using WeCan.Infrastructure.Identity;

namespace WeCan.Infrastructure.Features.Staff.Invitations;

/// <summary>Opening and using staff invitations on the staff role.</summary>
/// <remarks>
/// Both lock the account and then the invitation, the order in which a manager's reset or close changes them. Two browsers
/// with one link therefore see one secret, only one of them can use it, and none can after a reset.
/// </remarks>
internal sealed class PostgresStaffInvitations(
    [FromKeyedServices(DependencyInjection.StaffDatabase)] NpgsqlDataSource dataSource,
    AuthenticatorSecretProtector protector, IServiceScopeFactory scopes) : IStaffInvitations
{
    public async Task<PendingStaffInvitation?> OpenAsync(byte[] tokenVerifier, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (await FindAsync(connection, transaction, tokenVerifier, now, cancellationToken) is not { } found)
        {
            return null;
        }

        // A secret made with an earlier verification key cannot be read. It was never used, so a new one replaces it.
        var secret = found.Secret is null ? null : protector.Unprotect(found.StaffId, found.Secret);
        if (secret is null)
        {
            secret = AuthenticatorCode.GenerateSecret();
            await using var command = new NpgsqlCommand(
                "UPDATE wecan.staff_invitations SET authenticator_secret = @secret WHERE id = @id", connection, transaction);
            command.Add("secret", NpgsqlDbType.Bytea, protector.Protect(found.StaffId, secret));
            command.Add("id", NpgsqlDbType.Uuid, found.Id);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return new PendingStaffInvitation(found.Name, found.Email, found.Role, secret, found.ExpiresAt);
    }

    public async Task<StaffSetUpOutcome> AcceptAsync(byte[] tokenVerifier, string password, string code,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(password);
        now = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (await FindAsync(connection, transaction, tokenVerifier, now, cancellationToken) is not { Secret: { } stored } found
            || protector.Unprotect(found.StaffId, stored) is not { } secret)
        {
            return new StaffSetUpOutcome.InvalidInvitation();
        }

        // The password is hashed only for somebody with a working invitation and code.
        if (AuthenticatorCode.Match(secret, code, now, lastStep: null) is not { } step)
        {
            return new StaffSetUpOutcome.WrongCode();
        }

        var (problem, hash) = await PasswordHashing.HashAsync(scopes, found.StaffId, password);
        if (problem is { } refused)
        {
            return new StaffSetUpOutcome.PasswordRefused(refused);
        }

        await using (var command = new NpgsqlCommand("""
            UPDATE wecan.staff_accounts SET status = 2, password_hash = @hash, authenticator_secret = @secret,
                authenticator_step = @step, set_up_at = @now
            WHERE id = @staff;
            UPDATE wecan.staff_invitations SET ended_at = @now, authenticator_secret = NULL WHERE id = @id;
            """, connection, transaction))
        {
            command.Add("hash", NpgsqlDbType.Text, hash!);
            command.Add("secret", NpgsqlDbType.Bytea, stored);
            command.Add("step", NpgsqlDbType.Bigint, step);
            command.Add("now", NpgsqlDbType.TimestampTz, now);
            command.Add("staff", NpgsqlDbType.Uuid, found.StaffId);
            command.Add("id", NpgsqlDbType.Uuid, found.Id);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await StaffSql.RecordAsync(connection, transaction, StaffActionKind.SetUp, found.StaffId, subjectStaffId: null,
            reason: null, now, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new StaffSetUpOutcome.Done();
    }

    private static async Task<Invitation?> FindAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        byte[] tokenVerifier, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using (var account = new NpgsqlCommand("""
            SELECT s.id FROM wecan.staff_accounts s JOIN wecan.staff_invitations i ON i.staff_id = s.id
            WHERE i.token_verifier = @verifier FOR UPDATE OF s
            """, connection, transaction))
        {
            account.Add("verifier", NpgsqlDbType.Bytea, tokenVerifier);
            if (await account.ExecuteScalarAsync(cancellationToken) is null)
            {
                return null;
            }
        }

        await using var command = new NpgsqlCommand("""
            SELECT i.id, i.staff_id, i.authenticator_secret, i.expires_at, s.name, s.email, s.role
            FROM wecan.staff_invitations i JOIN wecan.staff_accounts s ON s.id = i.staff_id
            WHERE i.token_verifier = @verifier AND i.ended_at IS NULL AND i.expires_at > @now AND s.status = 1
            FOR UPDATE OF i
            """, connection, transaction);
        command.Add("verifier", NpgsqlDbType.Bytea, tokenVerifier);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new Invitation(reader.GetGuid(0), reader.GetGuid(1),
                await reader.IsDBNullAsync(2, cancellationToken)
                    ? null : await reader.GetFieldValueAsync<byte[]>(2, cancellationToken),
                await reader.GetFieldValueAsync<DateTimeOffset>(3, cancellationToken), reader.GetString(4),
                reader.GetString(5), (StaffRole)reader.GetInt16(6))
            : null;
    }

    private sealed record Invitation(Guid Id, Guid StaffId, byte[]? Secret, DateTimeOffset ExpiresAt, string Name,
        string Email, StaffRole Role);
}
