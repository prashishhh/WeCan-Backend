using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Login.ExternalSignIn;
using WeCan.Domain.Features.Login;
using WeCan.Domain.Features.Registration;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Login.ExternalSignIn;

/// <summary>
/// Decides what a provider identity leads to on the external sign-in role, which can read links and addresses but
/// cannot create accounts or links.
/// </summary>
/// <remarks>
/// <para>
/// Each identity is handled under a transaction-level advisory lock, so two sign-ins of one person run one after
/// the other. The draft is locked before the link is read: a completion that commits while this transaction waits
/// for the draft has already removed it and created the link, and the link query, which reads after the wait, sees
/// that link. The unique index on the provider pair still refuses a second draft if any of this is bypassed.
/// </para>
/// <para>
/// Accounts are never linked by address. An identity without a link whose verified address another account holds is
/// refused, because the address alone does not prove that both belong to one person.
/// </para>
/// </remarks>
internal sealed class PostgresExternalAccounts(
    [FromKeyedServices(DependencyInjection.ExternalSignInDatabase)] NpgsqlDataSource dataSource) : IExternalAccounts
{
    private const string IdentityLock = "wecan:provider-identity:";

    public async Task<ExternalResolution> ResolveAsync(ExternalIdentity identity, ProviderSignUp signUp,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(identity);
        ArgumentNullException.ThrowIfNull(signUp);
        var provider = ExternalSignInRules.StoredName(identity.Provider);
        var now = RegistrationSql.Truncate(signUp.Now);

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using (var lockCommand = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtextextended(@name, 0))",
                         connection, transaction))
        {
            lockCommand.Add("name", NpgsqlDbType.Text, $"{IdentityLock}{provider}:{identity.Subject}");
            await lockCommand.ExecuteNonQueryAsync(cancellationToken);
        }

        var draft = await LockDraftAsync(connection, transaction, provider, identity.Subject, cancellationToken);
        if (await LinkedAccountAsync(connection, transaction, provider, identity.Subject, cancellationToken)
            is { } userId)
        {
            await transaction.CommitAsync(cancellationToken);
            return new ExternalResolution.Linked(userId);
        }

        if (identity.VerifiedEmail is { } address && await AddressInUseAsync(connection, transaction, address,
                cancellationToken))
        {
            await transaction.CommitAsync(cancellationToken);
            return new ExternalResolution.AddressInUse();
        }

        var resumed = draft is { } existing && existing.ExpiresAt > now;
        Guid draftId;
        if (resumed)
        {
            draftId = draft!.Id;
            await UpdateEmailAsync(connection, transaction, draftId, identity.VerifiedEmail, cancellationToken);
        }
        else
        {
            if (draft is not null)
            {
                await RemoveExpiredDraftAsync(connection, transaction, provider, identity.Subject, now,
                    cancellationToken);
            }

            draftId = signUp.DraftId;
            await InsertDraftAsync(connection, transaction, draftId, identity, provider, now, cancellationToken);
        }

        await using (var handoff = new NpgsqlCommand("""
            INSERT INTO wecan.registration_handoffs
                (id, pending_registration_id, code_verifier, code_challenge, created_at, expires_at)
            VALUES (@id, @draft, @verifier, @challenge, @now, @expires)
            """, connection, transaction))
        {
            handoff.Add("id", NpgsqlDbType.Uuid, signUp.HandoffId);
            handoff.Add("draft", NpgsqlDbType.Uuid, draftId);
            handoff.Add("verifier", NpgsqlDbType.Bytea, signUp.HandoffVerifier);
            handoff.Add("challenge", NpgsqlDbType.Text, signUp.CodeChallenge);
            handoff.Add("now", NpgsqlDbType.TimestampTz, now);
            handoff.Add("expires", NpgsqlDbType.TimestampTz, now + ExternalSignInRules.HandoffLifetime);
            await handoff.ExecuteNonQueryAsync(cancellationToken);
        }

        await RegistrationSql.RecordEventAsync(connection, transaction, RegistrationEvents.ProviderStarted, now,
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new ExternalResolution.SignUpStarted(resumed);
    }

    public async Task<Guid?> FindLinkedAsync(ExternalIdentity identity, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(identity);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        return await LinkedAccountAsync(connection, transaction: null,
            ExternalSignInRules.StoredName(identity.Provider), identity.Subject, cancellationToken);
    }

    private sealed record Draft(Guid Id, DateTimeOffset ExpiresAt);

    private static async Task<Draft?> LockDraftAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        string provider, string subject, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT id, expires_at FROM wecan.pending_registrations
            WHERE login_provider = @provider AND provider_key = @subject
            FOR UPDATE
            """, connection, transaction);
        command.Add("provider", NpgsqlDbType.Text, provider);
        command.Add("subject", NpgsqlDbType.Text, subject);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new Draft(reader.GetGuid(0), await reader.GetFieldValueAsync<DateTimeOffset>(1, cancellationToken))
            : null;
    }

    private static async Task<Guid?> LinkedAccountAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction,
        string provider, string subject, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            "SELECT user_id FROM wecan.user_logins WHERE login_provider = @provider AND provider_key = @subject",
            connection, transaction);
        command.Add("provider", NpgsqlDbType.Text, provider);
        command.Add("subject", NpgsqlDbType.Text, subject);
        return await command.ExecuteScalarAsync(cancellationToken) is Guid userId ? userId : null;
    }

    private static async Task<bool> AddressInUseAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        string address, CancellationToken cancellationToken)
    {
        var email = EmailDestination.TryCreate(address)
            ?? throw new InvalidOperationException("A stored ticket holds an unusable address.");
        await using var command = new NpgsqlCommand(
            "SELECT EXISTS (SELECT FROM wecan.users WHERE normalized_email = @lookup)", connection, transaction);
        command.Add("lookup", NpgsqlDbType.Text, email.LookupKey);
        return (bool)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    private static async Task UpdateEmailAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid draftId, string? email, CancellationToken cancellationToken)
    {
        // The provider's latest answer wins: an address it no longer vouches for is not kept.
        await using var command = new NpgsqlCommand(
            "UPDATE wecan.pending_registrations SET provider_email = @email WHERE id = @id", connection, transaction);
        command.Add("id", NpgsqlDbType.Uuid, draftId);
        command.Parameters.Add(new NpgsqlParameter("email", NpgsqlDbType.Text) { Value = (object?)email ?? DBNull.Value });
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task RemoveExpiredDraftAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        string provider, string subject, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            "SELECT wecan.remove_expired_provider_draft(@provider, @subject, @now)", connection, transaction);
        command.Add("provider", NpgsqlDbType.Text, provider);
        command.Add("subject", NpgsqlDbType.Text, subject);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task InsertDraftAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid draftId, ExternalIdentity identity, string provider, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        // The provider has already authenticated the person, so the draft is verified from the start.
        await using var command = new NpgsqlCommand("""
            INSERT INTO wecan.pending_registrations
                (id, method, login_provider, provider_key, provider_email, created_at, expires_at, verified_at)
            VALUES (@id, @method, @provider, @subject, @email, @now, @expires, @now)
            """, connection, transaction);
        command.Add("id", NpgsqlDbType.Uuid, draftId);
        command.Add("method", NpgsqlDbType.Smallint, (short)(identity.Provider == ExternalProvider.Google
            ? RegistrationMethod.Google
            : RegistrationMethod.Apple));
        command.Add("provider", NpgsqlDbType.Text, provider);
        command.Add("subject", NpgsqlDbType.Text, identity.Subject);
        command.Parameters.Add(new NpgsqlParameter("email", NpgsqlDbType.Text)
        {
            Value = (object?)identity.VerifiedEmail ?? DBNull.Value
        });
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        command.Add("expires", NpgsqlDbType.TimestampTz, now + PendingRegistration.Lifetime);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
