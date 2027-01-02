using System.Security.Cryptography;
using Microsoft.Extensions.DependencyInjection;
using NpgsqlTypes;
using Npgsql;
using WeCan.Application.Features.Login.SignInMethods;
using WeCan.Domain.Features.Login;
using WeCan.Domain.Features.Users;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Login.SignInMethods;

/// <summary>Links, lists and unlinks provider identities on the provider links role.</summary>
/// <remarks>
/// <para>
/// Every change to an account's links runs under a transaction-level advisory lock on the account, so two changes of
/// one account run one after the other and the check that a sign-in method remains holds when the change commits.
/// Linking also takes the provider identity's lock, the same one a provider sign-in takes, so a sign-up of that
/// identity cannot start between the check and the link.
/// </para>
/// <para>
/// An offer ends in the same statement that reads it, whatever follows, so it works once at most. Its request digest is
/// compared in fixed time. The role cannot read password hashes: <c>wecan.user_has_password</c> answers whether a
/// password exists.
/// </para>
/// </remarks>
internal sealed class PostgresProviderLinks(
    [FromKeyedServices(DependencyInjection.ProviderLinksDatabase)] NpgsqlDataSource dataSource) : IProviderLinks
{
    internal const string AccountLock = "wecan:account-logins:";
    private const string IdentityLock = "wecan:provider-identity:";

    public async Task<LinkOfferOutcome> AcceptOfferAsync(Guid userId, byte[] offerVerifier, byte[] requestBinding,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(offerVerifier);
        ArgumentNullException.ThrowIfNull(requestBinding);
        var at = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (await TakeOfferAsync(connection, transaction, offerVerifier, requestBinding, at, cancellationToken)
            is not { } offer)
        {
            // The offer is ended even when nothing else qualifies, so commit that.
            await transaction.CommitAsync(cancellationToken);
            return new LinkOfferOutcome.NotLinked();
        }

        await LockAsync(connection, transaction, $"{AccountLock}{userId:D}", cancellationToken);
        await LockAsync(connection, transaction, $"{IdentityLock}{offer.Provider}:{offer.Subject}", cancellationToken);
        var account = await AccountAsync(connection, transaction, userId, cancellationToken);
        if (account is not { Status: AccountStatus.Active } active
            || !string.Equals(active.EmailLookup, offer.EmailLookup, StringComparison.Ordinal))
        {
            // The password belongs to another account, or the account changed its address or status since the offer.
            await transaction.CommitAsync(cancellationToken);
            return new LinkOfferOutcome.NotLinked();
        }

        // Both unique keys decide here: the identity is linked to no other account, and this account has no link for
        // the provider yet. Either conflict links nothing.
        await using (var insert = new NpgsqlCommand("""
                         INSERT INTO wecan.user_logins (login_provider, provider_key, provider_display_name, user_id)
                         VALUES (@provider, @key, @provider, @user)
                         ON CONFLICT DO NOTHING
                         """, connection, transaction))
        {
            insert.Add("provider", NpgsqlDbType.Text, offer.Provider);
            insert.Add("key", NpgsqlDbType.Text, offer.Subject);
            insert.Add("user", NpgsqlDbType.Uuid, userId);
            if (await insert.ExecuteNonQueryAsync(cancellationToken) != 1)
            {
                await transaction.CommitAsync(cancellationToken);
                return new LinkOfferOutcome.NotLinked();
            }
        }

        await RegistrationSql.RecordEventAsync(connection, transaction, LoginEvents.ProviderLinked, at,
            cancellationToken, userId);
        await transaction.CommitAsync(cancellationToken);
        return new LinkOfferOutcome.Linked(Provider(offer.Provider), active.Email);
    }

    public async Task<AccountSignInMethods?> ListAsync(Guid userId, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand("""
            SELECT wecan.user_has_password(u.id),
                   ARRAY(SELECT l.login_provider FROM wecan.user_logins l WHERE l.user_id = u.id)
            FROM wecan.users u
            WHERE u.id = @user AND u.status = @active
            """);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("active", NpgsqlDbType.Smallint, (short)AccountStatus.Active);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return null;
        }

        var providers = (await reader.GetFieldValueAsync<string[]>(1, cancellationToken))
            .Select(Provider)
            .Order()
            .ToArray();
        return new AccountSignInMethods(reader.GetBoolean(0), providers);
    }

    public async Task<UnlinkOutcome> UnlinkAsync(Guid userId, Guid sessionId, ExternalProvider provider,
        DateTimeOffset signedInSince, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var at = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await LockAsync(connection, transaction, $"{AccountLock}{userId:D}", cancellationToken);

        // The session must be live and must have signed in or been confirmed recently; the account must be active too.
        await using (var check = new NpgsqlCommand("""
                         SELECT greatest(s.created_at, s.confirmed_at) >= @since
                         FROM wecan.user_sessions s
                         JOIN wecan.users u ON u.id = s.user_id
                         WHERE s.id = @session AND s.user_id = @user AND s.revoked_at IS NULL
                           AND s.expires_at > @now AND u.status = @active
                         """, connection, transaction))
        {
            check.Add("session", NpgsqlDbType.Uuid, sessionId);
            check.Add("user", NpgsqlDbType.Uuid, userId);
            check.Add("since", NpgsqlDbType.TimestampTz, signedInSince);
            check.Add("now", NpgsqlDbType.TimestampTz, at);
            check.Add("active", NpgsqlDbType.Smallint, (short)AccountStatus.Active);
            switch (await check.ExecuteScalarAsync(cancellationToken))
            {
                case null:
                    return new UnlinkOutcome.Unavailable();
                case false:
                    return new UnlinkOutcome.SignInTooOld();
            }
        }

        var stored = ExternalSignInRules.StoredName(provider);
        bool hasPassword;
        string[] linked;
        string? email;
        await using (var methods = new NpgsqlCommand("""
                         SELECT wecan.user_has_password(u.id), u.email,
                                ARRAY(SELECT l.login_provider FROM wecan.user_logins l WHERE l.user_id = u.id)
                         FROM wecan.users u WHERE u.id = @user
                         """, connection, transaction))
        {
            methods.Add("user", NpgsqlDbType.Uuid, userId);
            await using var reader = await methods.ExecuteReaderAsync(cancellationToken);
            await reader.ReadAsync(cancellationToken);
            hasPassword = reader.GetBoolean(0);
            email = await reader.IsDBNullAsync(1, cancellationToken) ? null : reader.GetString(1);
            linked = await reader.GetFieldValueAsync<string[]>(2, cancellationToken);
        }

        if (!linked.Contains(stored, StringComparer.Ordinal))
        {
            return new UnlinkOutcome.NotLinked();
        }

        if (!SignInMethodRules.CanUnlink(hasPassword, linked.Length))
        {
            return new UnlinkOutcome.LastMethod();
        }

        await using (var delete = new NpgsqlCommand(
                         "DELETE FROM wecan.user_logins WHERE user_id = @user AND login_provider = @provider",
                         connection, transaction))
        {
            delete.Add("user", NpgsqlDbType.Uuid, userId);
            delete.Add("provider", NpgsqlDbType.Text, stored);
            await delete.ExecuteNonQueryAsync(cancellationToken);
        }

        await RegistrationSql.RecordEventAsync(connection, transaction, LoginEvents.ProviderUnlinked, at,
            cancellationToken, userId);
        await transaction.CommitAsync(cancellationToken);
        return new UnlinkOutcome.Unlinked(email);
    }

    private sealed record Offer(string Provider, string Subject, string EmailLookup);

    private sealed record Account(AccountStatus Status, string? Email, string? EmailLookup);

    // Ends a live offer and returns it when it belongs to this request. A foreign offer ends too, so it cannot be
    // tried again with another request.
    private static async Task<Offer?> TakeOfferAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        byte[] verifier, byte[] binding, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            UPDATE wecan.provider_link_offers SET used_at = @now
            WHERE offer_verifier = @verifier AND used_at IS NULL AND expires_at > @now
            RETURNING request_binding, login_provider, provider_key, email_lookup
            """, connection, transaction);
        command.Add("verifier", NpgsqlDbType.Bytea, verifier);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken)
            || !CryptographicOperations.FixedTimeEquals(
                await reader.GetFieldValueAsync<byte[]>(0, cancellationToken), binding))
        {
            return null;
        }

        return new Offer(reader.GetString(1), reader.GetString(2), reader.GetString(3));
    }

    private static async Task<Account?> AccountAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid userId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            "SELECT status, email, normalized_email FROM wecan.users WHERE id = @user", connection, transaction);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return null;
        }

        return new Account((AccountStatus)reader.GetInt16(0),
            await reader.IsDBNullAsync(1, cancellationToken) ? null : reader.GetString(1),
            await reader.IsDBNullAsync(2, cancellationToken) ? null : reader.GetString(2));
    }

    private static async Task LockAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, string name,
        CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtextextended(@name, 0))",
            connection, transaction);
        command.Add("name", NpgsqlDbType.Text, name);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static ExternalProvider Provider(string stored) => stored switch
    {
        "Google" => ExternalProvider.Google,
        "Apple" => ExternalProvider.Apple,
        _ => throw new InvalidOperationException("A stored link names an unknown provider.")
    };
}
