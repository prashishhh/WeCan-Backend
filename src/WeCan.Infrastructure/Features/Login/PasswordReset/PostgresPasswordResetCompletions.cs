using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using OpenIddict.Abstractions;
using WeCan.Application.Features.Login.CompletePasswordReset;
using WeCan.Application.Features.Registration.CompleteRegistration;
using WeCan.Domain.Features.Login;
using WeCan.Domain.Features.Registration;
using WeCan.Infrastructure.Features.Login.Sessions;
using WeCan.Infrastructure.Features.Registration;
using WeCan.Infrastructure.Identity;

namespace WeCan.Infrastructure.Features.Login.PasswordReset;

/// <summary>
/// Sets a new password with a reset token in one transaction on the password reset role, and signs out every device
/// of the account in the same transaction.
/// </summary>
/// <remarks>
/// <para>
/// The transaction first takes the account's device admission lock, the same lock every sign-in holds while it
/// starts a session, and then locks the token and the account rows. A sign-in either finishes before the reset, and
/// its session is signed out here, or starts after it and finds the account's credential stamp changed, so a session
/// from the old password can never outlive the reset.
/// </para>
/// <para>
/// The password is checked by the same Identity validators as at sign-up and hashed by Identity's hasher. A new
/// security stamp marks the change. The sessions are ended in the database before the commit, so every request with
/// their tokens fails from then on; the token server's authorizations and tokens are revoked after the commit.
/// </para>
/// </remarks>
internal sealed class PostgresPasswordResetCompletions(
    [FromKeyedServices(DependencyInjection.PasswordResetDatabase)] NpgsqlDataSource dataSource,
    IServiceScopeFactory scopes,
    IOpenIddictAuthorizationManager authorizations,
    IOpenIddictTokenManager tokens) : IPasswordResetCompletions
{
    // The token must be live and its account active, deactivated or pending deletion; a new password never cancels a
    // deletion or reactivates an account, which only the explicit choice at sign-in does. The token itself is not trusted to name the account twice.
    private const string LiveToken = """
        SELECT t.user_id, u.email, u.normalized_email, u.email_confirmed, u.phone_number, u.phone_number_confirmed
        FROM wecan.password_reset_tokens t
        JOIN wecan.users u ON u.id = t.user_id
        WHERE t.token_verifier = @verifier AND t.revoked_at IS NULL AND t.expires_at > @now AND u.status IN (1, 3, 4)
        FOR UPDATE OF t, u
        """;

    public async Task<ResetCompletionOutcome> CompleteAsync(byte[] tokenVerifier, string password,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(tokenVerifier);
        ArgumentException.ThrowIfNullOrEmpty(password);
        now = RegistrationSql.Truncate(now);

        // The account is not known until the token is read, and the admission lock must come before the row
        // locks, so the token is looked up once without locks to find the account.
        if (await FindAccountAsync(tokenVerifier, now, cancellationToken) is not { } userId)
        {
            return new ResetCompletionOutcome.InvalidToken();
        }

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using (var lockCommand = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtextextended(@name, 0))",
                         connection, transaction))
        {
            lockCommand.Add("name", NpgsqlDbType.Text,
                PostgresDeviceSessions.AdmissionLockPrefix + userId.ToString("D"));
            await lockCommand.ExecuteNonQueryAsync(cancellationToken);
        }

        if (await LockAccountAsync(connection, transaction, tokenVerifier, now, cancellationToken) is not { } account
            || account.UserId != userId)
        {
            return new ResetCompletionOutcome.InvalidToken();
        }

        var (problem, hash) = await HashAsync(userId, password);
        if (problem is { } refused)
        {
            // Nothing was written. The token stays usable for a better password until it expires.
            return new ResetCompletionOutcome.PasswordRejected(refused);
        }

        var ended = new List<Guid>();
        await using (var command = new NpgsqlCommand("""
            UPDATE wecan.users SET password_hash = @hash, security_stamp = @stamp, concurrency_stamp = @concurrency
            WHERE id = @user;
            UPDATE wecan.password_reset_tokens SET revoked_at = greatest(@now, issued_at)
            WHERE user_id = @user AND revoked_at IS NULL;
            UPDATE wecan.verification_challenges SET invalidated_at = @now
            WHERE user_id = @user AND purpose = @purpose AND invalidated_at IS NULL;
            UPDATE wecan.user_sessions SET revoked_at = @now
            WHERE user_id = @user AND revoked_at IS NULL
            RETURNING authorization_id;
            """, connection, transaction))
        {
            command.Add("hash", NpgsqlDbType.Text, hash!);
            command.Add("stamp", NpgsqlDbType.Text, Guid.NewGuid().ToString("N").ToUpperInvariant());
            command.Add("concurrency", NpgsqlDbType.Text, Guid.NewGuid().ToString("D"));
            command.Add("user", NpgsqlDbType.Uuid, userId);
            command.Add("now", NpgsqlDbType.TimestampTz, now);
            command.Add("purpose", NpgsqlDbType.Smallint, (short)VerificationPurpose.Recovery);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            do
            {
                while (await reader.ReadAsync(cancellationToken))
                {
                    if (!await reader.IsDBNullAsync(0, cancellationToken))
                    {
                        ended.Add(await reader.GetFieldValueAsync<Guid>(0, cancellationToken));
                    }
                }
            }
            while (await reader.NextResultAsync(cancellationToken));
        }

        await RegistrationSql.RecordEventAsync(connection, transaction, LoginEvents.PasswordResetCompleted, now,
            cancellationToken, userId);
        await transaction.CommitAsync(cancellationToken);

        // The sessions already fail every request; revoking their token server entries completes the sign-out.
        foreach (var authorizationId in ended)
        {
            await RevokeAuthorizationAsync(authorizationId);
        }

        return new ResetCompletionOutcome.Completed(userId,
            account.EmailConfirmed ? account.Email : null,
            account.EmailConfirmed ? account.NormalizedEmail : null,
            account.PhoneConfirmed ? account.PhoneNumber : null);
    }

    private sealed record LockedAccount(Guid UserId, string? Email, string? NormalizedEmail, bool EmailConfirmed,
        string? PhoneNumber, bool PhoneConfirmed);

    private async Task<Guid?> FindAccountAsync(byte[] tokenVerifier, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand("""
            SELECT user_id FROM wecan.password_reset_tokens
            WHERE token_verifier = @verifier AND revoked_at IS NULL AND expires_at > @now
            """);
        command.Add("verifier", NpgsqlDbType.Bytea, tokenVerifier);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        return await command.ExecuteScalarAsync(cancellationToken) is Guid userId ? userId : null;
    }

    // Rechecks the token under the row locks: a concurrent reset may have used it while this one waited.
    private static async Task<LockedAccount?> LockAccountAsync(NpgsqlConnection connection,
        NpgsqlTransaction transaction, byte[] tokenVerifier, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(LiveToken, connection, transaction);
        command.Add("verifier", NpgsqlDbType.Bytea, tokenVerifier);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return null;
        }

        return new LockedAccount(
            await reader.GetFieldValueAsync<Guid>(0, cancellationToken),
            await reader.IsDBNullAsync(1, cancellationToken) ? null : reader.GetString(1),
            await reader.IsDBNullAsync(2, cancellationToken) ? null : reader.GetString(2),
            await reader.GetFieldValueAsync<bool>(3, cancellationToken),
            await reader.IsDBNullAsync(4, cancellationToken) ? null : reader.GetString(4),
            await reader.GetFieldValueAsync<bool>(5, cancellationToken));
    }

    // Runs every Identity password validator, as account creation does, then hashes the password.
    private async Task<(PasswordProblem? Problem, string? Hash)> HashAsync(Guid userId, string password)
    {
        await using var scope = scopes.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<Account>>();
        var account = Account.ForPasswordCheck(userId);
        var codes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var validator in users.PasswordValidators)
        {
            var result = await validator.ValidateAsync(users, account, password);
            codes.UnionWith(result.Errors.Select(error => error.Code));
        }

        if (codes.Count == 0)
        {
            return (null, users.PasswordHasher.HashPassword(account, password));
        }

        return (PasswordProblems.From(codes)
            ?? throw new InvalidOperationException("Identity refused a password for an unpublished reason."), null);
    }

    private async Task RevokeAuthorizationAsync(Guid authorizationId)
    {
        var id = authorizationId.ToString("D");
        if (await authorizations.FindByIdAsync(id, CancellationToken.None) is { } authorization)
        {
            await authorizations.TryRevokeAsync(authorization, CancellationToken.None);
        }

        await tokens.RevokeByAuthorizationIdAsync(id, CancellationToken.None);
    }
}
