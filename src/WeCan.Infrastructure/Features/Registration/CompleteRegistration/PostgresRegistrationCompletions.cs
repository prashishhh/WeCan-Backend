using System.Diagnostics.CodeAnalysis;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Registration;
using WeCan.Application.Features.Registration.CompleteRegistration;
using WeCan.Domain.Features.Registration;
using WeCan.Infrastructure.Features.Moderation.BanRecords;
using WeCan.Infrastructure.Identity;

namespace WeCan.Infrastructure.Features.Registration.CompleteRegistration;

/// <summary>
/// Creates the account, profile and consent history from a finished draft in one transaction on the dedicated
/// account-creation role, then removes the draft.
/// </summary>
/// <remarks>
/// ASP.NET Identity creates the account on the same connection and transaction, so its password rules, hashing and
/// duplicate checks apply. The deferred <c>check_new_registration</c> trigger verifies the final state at commit.
/// An email or phone sign-up gets a password; a Google or Apple sign-up gets none and is linked to its provider
/// identity instead, in the same transaction, so the account can never exist without a way to sign in.
/// Two advisory locks serialize this transaction with future writers:
/// <list type="bullet">
/// <item>An exclusive lock per username. Username holds and renames must take the same lock.</item>
/// <item>A shared consent publication lock. Publishing a consent document must take it exclusively.</item>
/// </list>
/// </remarks>
internal sealed class PostgresRegistrationCompletions(
    [FromKeyedServices(DependencyInjection.AccountsDatabase)] NpgsqlDataSource dataSource,
    IServiceScopeFactory scopes,
    BanCodes bans,
    TimeProvider clock) : IRegistrationCompletions
{
    internal const string ConsentPublicationLock = "wecan:consent-publication";
    internal const string UsernameLockPrefix = "wecan:username:";

    // Raised by check_new_registration (migration 004) when a required decision is missing or replaced.
    private const string MissingConsentMessage = "Missing registration consent";

    private const string OwnedDraft = PostgresRegistrationTokens.LiveCredential + " AND p.id = @draft AND t.id = @token";

    public async Task<CompletionOutcome> CompleteAsync(RegistrationAccess access, string? password,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(access);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        if (await LockDraftAsync(connection, transaction, access, cancellationToken) is not { } draft)
        {
            return new CompletionOutcome.VerificationRequired();
        }

        if (draft.FullName is null || draft.DisplayName is null || draft.DateOfBirth is null || draft.Username is null)
        {
            return new CompletionOutcome.StepRequired();
        }

        // The stored sign-up method decides whether a password belongs to the account, never the request.
        if (draft.Provider is null && string.IsNullOrEmpty(password))
        {
            return new CompletionOutcome.PasswordRejected(PasswordProblem.TooShort);
        }

        if (draft.Provider is not null && password is not null)
        {
            return new CompletionOutcome.PasswordNotAccepted();
        }

        await LockAsync(connection, transaction, "pg_advisory_xact_lock_shared", ConsentPublicationLock,
            cancellationToken);
        if (await CheckConsentsAsync(connection, transaction, access.DraftId, cancellationToken) is { } consentProblem)
        {
            return consentProblem;
        }

        await LockAsync(connection, transaction, "pg_advisory_xact_lock", UsernameLockPrefix + draft.Username,
            cancellationToken);
        if (await ExistsAsync(connection, transaction,
                "SELECT EXISTS (SELECT FROM wecan.username_holds WHERE username = @value AND release_at > statement_timestamp())",
                draft.Username, cancellationToken))
        {
            return new CompletionOutcome.UsernameUnavailable();
        }

        var account = Account.ForRegistration(draft.Username);
        if (await AssignVerifiedContactAsync(connection, transaction, account, draft, cancellationToken) is { } taken)
        {
            return taken;
        }

        if (await CreateAccountAsync(connection, transaction, account, password, cancellationToken) is { } refused)
        {
            return refused;
        }

        if (draft.Provider is { } provider
            && await LinkProviderAsync(connection, transaction, account.Id, provider, cancellationToken) is { } linked)
        {
            return linked;
        }

        // Only now: an account that is being deleted holds its contacts until the same moment that its codes are kept, and
        // the new account just took them. Asked any earlier, a sign-up could slip in between.
        var banned = await BanMatchSql.FindAsync(connection, transaction, bans, draft.Method, draft.Destination,
            draft.Provider?.Key, clock.GetUtcNow(), cancellationToken);
        if (banned is { StopsSignUp: true })
        {
            return new CompletionOutcome.ReviewRequired(banned.Review);
        }

        await using (var command = new NpgsqlCommand("""
            INSERT INTO wecan.user_profiles (user_id, display_name, full_name, date_of_birth)
            VALUES (@user, @display, @full, @birth);
            INSERT INTO wecan.user_consents (id, user_id, consent_document_id, action, recorded_at)
            SELECT gen_random_uuid(), @user, consent_document_id, action, recorded_at
            FROM wecan.pending_registration_consents WHERE pending_registration_id = @draft;
            DELETE FROM wecan.pending_registrations WHERE id = @draft;
            """, connection, transaction))
        {
            command.Add("user", NpgsqlDbType.Uuid, account.Id);
            command.Add("display", NpgsqlDbType.Text, draft.DisplayName);
            command.Add("full", NpgsqlDbType.Text, draft.FullName);
            command.Add("birth", NpgsqlDbType.Date, draft.DateOfBirth.Value);
            command.Add("draft", NpgsqlDbType.Uuid, access.DraftId);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        // A phone number may belong to a new person by now, so the account opens and staff get a note.
        if (banned is not null)
        {
            await BanMatchSql.NoteAsync(connection, transaction, banned.BanId, account.Id, clock.GetUtcNow(),
                cancellationToken);
        }

        await RegistrationSql.RecordEventAsync(connection, transaction, RegistrationEvents.Completed,
            RegistrationSql.Truncate(clock.GetUtcNow()), cancellationToken, account.Id);

        // The deferred trigger rechecks the whole account here. A consent failure can only mean a material version
        // was published without the publication lock; any other violation means a rule above was bypassed.
        try
        {
            await transaction.CommitAsync(cancellationToken);
        }
        catch (PostgresException failure) when (IsMissingConsent(failure))
        {
            return new CompletionOutcome.ConsentOutdated();
        }

        return new CompletionOutcome.Completed(account.Id, account.Email, draft.Username);
    }

    // Puts the draft's verified email address or phone number on the account, unless another account holds it now.
    // The unique indexes on both columns still decide a race that starts after this check.
    // A provider sign-up keeps the provider's address only when the provider marked it verified, and may have none.
    private static async Task<CompletionOutcome?> AssignVerifiedContactAsync(NpgsqlConnection connection,
        NpgsqlTransaction transaction, Account account, Draft draft, CancellationToken cancellationToken)
    {
        if (draft.Provider is not null && draft.Destination is null)
        {
            return null;
        }

        var destination = draft.Destination
            ?? throw new InvalidOperationException("A stored email or phone draft has no destination.");

        if (draft.Method == RegistrationMethod.Phone)
        {
            if (await ExistsAsync(connection, transaction,
                    "SELECT EXISTS (SELECT FROM wecan.users WHERE phone_number = @value)", destination,
                    cancellationToken))
            {
                return new CompletionOutcome.IdentityConflict();
            }

            account.PhoneNumber = destination;
            account.PhoneNumberConfirmed = true;
            return null;
        }

        var email = EmailDestination.TryCreate(destination)
            ?? throw new InvalidOperationException("A stored draft holds an unusable address.");
        if (await ExistsAsync(connection, transaction,
                "SELECT EXISTS (SELECT FROM wecan.users WHERE normalized_email = @value)", email.LookupKey,
                cancellationToken))
        {
            return new CompletionOutcome.IdentityConflict();
        }

        account.Email = email.Address;
        account.EmailConfirmed = true;
        return null;
    }

    // Destination is the verified address or phone number; for a provider sign-up, the provider's verified address
    // or null.
    private sealed record Draft(RegistrationMethod Method, string? Destination, ProviderIdentity? Provider,
        string? FullName, string? DisplayName, DateOnly? DateOfBirth, string? Username);

    private sealed record ProviderIdentity(string Name, string Key);

    // Links the new account to its provider identity. The primary key on the provider pair decides a race with
    // another account that was linked to the same identity after this draft was started.
    private static async Task<CompletionOutcome?> LinkProviderAsync(NpgsqlConnection connection,
        NpgsqlTransaction transaction, Guid userId, ProviderIdentity provider, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            INSERT INTO wecan.user_logins (login_provider, provider_key, provider_display_name, user_id)
            VALUES (@provider, @key, @provider, @user)
            ON CONFLICT DO NOTHING
            """, connection, transaction);
        command.Add("provider", NpgsqlDbType.Text, provider.Name);
        command.Add("key", NpgsqlDbType.Text, provider.Key);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        return await command.ExecuteNonQueryAsync(cancellationToken) == 1
            ? null
            : new CompletionOutcome.IdentityConflict();
    }

    // Locks the draft and credential, then rechecks both deadlines: the request may have waited for the lock.
    private async Task<Draft?> LockDraftAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        RegistrationAccess access, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand($"""
            SELECT least(p.expires_at, t.expires_at), p.method, coalesce(p.destination, p.provider_email),
                   p.login_provider, p.provider_key, p.full_name, p.display_name, p.date_of_birth, p.username
            {OwnedDraft} FOR UPDATE OF p, t
            """, connection, transaction);
        command.Add("draft", NpgsqlDbType.Uuid, access.DraftId);
        command.Add("token", NpgsqlDbType.Uuid, access.TokenId);
        command.Add("now", NpgsqlDbType.TimestampTz, clock.GetUtcNow());
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken)
            || await reader.GetFieldValueAsync<DateTimeOffset>(0, cancellationToken) <= clock.GetUtcNow())
        {
            return null;
        }

        var method = (RegistrationMethod)await reader.GetFieldValueAsync<short>(1, cancellationToken);
        var provider = await reader.IsDBNullAsync(3, cancellationToken)
            ? null
            : new ProviderIdentity(reader.GetString(3), reader.GetString(4));
        if ((provider is null) != (method is RegistrationMethod.Email or RegistrationMethod.Phone))
        {
            throw new InvalidOperationException("A stored draft does not match its sign-up method.");
        }

        return new Draft(
            method,
            await reader.IsDBNullAsync(2, cancellationToken) ? null : reader.GetString(2),
            provider,
            await reader.IsDBNullAsync(5, cancellationToken) ? null : reader.GetString(5),
            await reader.IsDBNullAsync(6, cancellationToken) ? null : reader.GetString(6),
            await reader.IsDBNullAsync(7, cancellationToken) ? null
                : await reader.GetFieldValueAsync<DateOnly>(7, cancellationToken),
            await reader.IsDBNullAsync(8, cancellationToken) ? null : reader.GetString(8));
    }

    // Uses the same rule as the account trigger: a decision is outdated once a newer material version is published.
    private static async Task<CompletionOutcome?> CheckConsentsAsync(NpgsqlConnection connection,
        NpgsqlTransaction transaction, Guid draftId, CancellationToken cancellationToken)
    {
        var decided = new HashSet<string>(StringComparer.Ordinal);
        await using var command = new NpgsqlCommand("""
            SELECT d.document_type, c.action,
                   NOT EXISTS (SELECT FROM wecan.consent_documents n
                               WHERE n.document_type = d.document_type AND n.is_material
                                 AND n.published_at > d.published_at AND n.published_at <= statement_timestamp())
            FROM wecan.pending_registration_consents c
            JOIN wecan.consent_documents d ON d.id = c.consent_document_id
            WHERE c.pending_registration_id = @draft
            """, connection, transaction);
        command.Add("draft", NpgsqlDbType.Uuid, draftId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            if (!await reader.GetFieldValueAsync<bool>(2, cancellationToken))
            {
                return new CompletionOutcome.ConsentOutdated();
            }

            var type = await reader.GetFieldValueAsync<string>(0, cancellationToken);
            if (RegistrationConsents.IsAllowed(type,
                    (ConsentAction)await reader.GetFieldValueAsync<short>(1, cancellationToken)))
            {
                decided.Add(type);
            }
        }

        return RegistrationConsents.DocumentTypes.Where(RegistrationConsents.IsRequired).All(decided.Contains)
            ? null : new CompletionOutcome.StepRequired();
    }

    // Runs Identity in its own scope on this connection and transaction. Returns null once the account row exists.
    private async Task<CompletionOutcome?> CreateAccountAsync(NpgsqlConnection connection,
        NpgsqlTransaction transaction, Account account, string? password, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<AccountStore>();
        store.Database.SetDbConnection(connection);
        await store.Database.UseTransactionAsync(transaction, cancellationToken);
        var users = scope.ServiceProvider.GetRequiredService<UserManager<Account>>();
        IdentityResult result;
        try
        {
            // Without a password Identity stores no hash, so the account can sign in only through its provider.
            result = password is null
                ? await users.CreateAsync(account)
                : await users.CreateAsync(account, password);
        }
        catch (DbUpdateException failure) when (IsUniqueViolation(failure, out var unique))
        {
            // A contact taken by a concurrent registration is an identity conflict; anything else is the username.
            return unique.ConstraintName is { } constraint
                && (constraint.Contains("email", StringComparison.Ordinal)
                    || constraint.Contains("phone", StringComparison.Ordinal))
                ? new CompletionOutcome.IdentityConflict()
                : new CompletionOutcome.UsernameUnavailable();
        }

        if (result.Succeeded)
        {
            return null;
        }

        var codes = result.Errors.Select(error => error.Code).ToHashSet(StringComparer.Ordinal);
        var problem = PasswordProblems.From(codes);
        return codes.Contains("DuplicateUserName") ? new CompletionOutcome.UsernameUnavailable()
            : problem is { } refused ? new CompletionOutcome.PasswordRejected(refused)
            : throw new InvalidOperationException("Identity refused a validated registration.");
    }

    private static bool IsMissingConsent(PostgresException failure) =>
        failure is { SqlState: PostgresErrorCodes.CheckViolation, MessageText: MissingConsentMessage };

    private static bool IsUniqueViolation(DbUpdateException failure, [NotNullWhen(true)] out PostgresException? unique)
    {
        unique = failure.InnerException as PostgresException;
        return unique?.SqlState == PostgresErrorCodes.UniqueViolation;
    }

    private static async Task LockAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, string function,
        string name, CancellationToken cancellationToken)
    {
        // The function name is one of two constants above, never input.
        await using var command = new NpgsqlCommand($"SELECT {function}(hashtextextended(@name, 0))", connection,
            transaction);
        command.Add("name", NpgsqlDbType.Text, name);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task<bool> ExistsAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        string sql, string value, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        command.Add("value", NpgsqlDbType.Text, value);
        return (bool)(await command.ExecuteScalarAsync(cancellationToken))!;
    }
}
