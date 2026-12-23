using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Registration.RedeemRegistrationHandoff;
using WeCan.Domain.Features.Login;
using WeCan.Domain.Features.Registration;

namespace WeCan.Infrastructure.Features.Registration.RedeemRegistrationHandoff;

/// <summary>
/// Redeems provider sign-up handoff codes on the external sign-in role, in one transaction per attempt.
/// </summary>
/// <remarks>
/// The code and its draft are locked together, so concurrent attempts with one code run one after the other and only
/// the first finds it unused. The code is ended before the PKCE check, so a code presented with a wrong verifier is
/// gone even though nothing was issued: an intercepted code cannot be tried against guesses.
/// </remarks>
internal sealed class PostgresRegistrationHandoffs(
    [FromKeyedServices(DependencyInjection.ExternalSignInDatabase)] NpgsqlDataSource dataSource)
    : IRegistrationHandoffs
{
    public async Task<HandoffOutcome> RedeemAsync(HandoffAttempt attempt, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(attempt);
        var now = RegistrationSql.Truncate(attempt.AttemptedAt);

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        Guid handoffId;
        Guid draftId;
        string challenge;
        DateTimeOffset draftExpiresAt;
        await using (var find = new NpgsqlCommand("""
            SELECT h.id, h.code_challenge, p.id, p.expires_at
            FROM wecan.registration_handoffs h
            JOIN wecan.pending_registrations p ON p.id = h.pending_registration_id
            WHERE h.code_verifier = @verifier AND h.used_at IS NULL AND h.expires_at > @now
              AND p.expires_at > @now AND p.verified_at IS NOT NULL AND p.verified_at <= @now
            FOR UPDATE
            """, connection, transaction))
        {
            find.Add("verifier", NpgsqlDbType.Bytea, attempt.HandoffVerifier);
            find.Add("now", NpgsqlDbType.TimestampTz, now);
            await using var reader = await find.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken))
            {
                return new HandoffOutcome.Rejected();
            }

            handoffId = reader.GetGuid(0);
            challenge = reader.GetString(1);
            draftId = reader.GetGuid(2);
            draftExpiresAt = await reader.GetFieldValueAsync<DateTimeOffset>(3, cancellationToken);
        }

        await using (var end = new NpgsqlCommand(
                         "UPDATE wecan.registration_handoffs SET used_at = @now WHERE id = @id", connection,
                         transaction))
        {
            end.Add("id", NpgsqlDbType.Uuid, handoffId);
            end.Add("now", NpgsqlDbType.TimestampTz, now);
            await end.ExecuteNonQueryAsync(cancellationToken);
        }

        if (!ExternalSignInRules.VerifierMatches(attempt.CodeVerifier, challenge))
        {
            // Committed so that the code stays ended.
            await transaction.CommitAsync(cancellationToken);
            return new HandoffOutcome.Rejected();
        }

        var tokenExpiresAt = RegistrationToken.ExpiresAt(now, draftExpiresAt);
        await using (var issue = new NpgsqlCommand("""
            UPDATE wecan.registration_tokens SET revoked_at = greatest(@now, issued_at)
            WHERE pending_registration_id = @draft AND revoked_at IS NULL;
            INSERT INTO wecan.registration_tokens (id, pending_registration_id, token_verifier, issued_at, expires_at)
            VALUES (@token, @draft, @verifier, @now, @expires);
            """, connection, transaction))
        {
            issue.Add("now", NpgsqlDbType.TimestampTz, now);
            issue.Add("draft", NpgsqlDbType.Uuid, draftId);
            issue.Add("token", NpgsqlDbType.Uuid, attempt.TokenId);
            issue.Add("verifier", NpgsqlDbType.Bytea, attempt.TokenVerifier);
            issue.Add("expires", NpgsqlDbType.TimestampTz, tokenExpiresAt);
            await issue.ExecuteNonQueryAsync(cancellationToken);
        }

        await RegistrationSql.RecordEventAsync(connection, transaction, RegistrationEvents.HandoffRedeemed, now,
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new HandoffOutcome.Redeemed(tokenExpiresAt, draftExpiresAt);
    }
}
