using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Profiles.DiscoveryProfiles;
using WeCan.Domain.Features.Profiles;
using WeCan.Domain.Features.Registration;
using WeCan.Infrastructure.Features.Profiles.ChoiceLists;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Profiles.DiscoveryProfiles;

/// <summary>Discovery profiles on their own role, which reaches one person's answers and no account data.</summary>
/// <remarks>
/// <para>
/// Each change first share-locks the account row through <c>wecan.lock_discovery_account</c>, then locks the profile
/// row. Deactivation and a deletion request lock the account row for themselves and hide the profile in the same
/// transaction, so a profile can never become visible after its account stopped being active. Two changes of one
/// profile take turns on the profile row, so the last save wins as a whole and answers are never mixed.
/// </para>
/// <para>
/// The consent record is written in the transaction that changes the visibility, so neither exists without the other.
/// </para>
/// </remarks>
internal sealed class PostgresDiscoveryProfiles(
    [FromKeyedServices(DependencyInjection.DiscoveryProfileDatabase)] NpgsqlDataSource dataSource) : IDiscoveryProfiles
{
    // The newest discovery document that is already in force. The database clock decides, as at registration.
    private const string CurrentDocument = """
        SELECT id, version, document_url FROM wecan.consent_documents
        WHERE document_type = 'discovery' AND published_at <= statement_timestamp()
        ORDER BY published_at DESC, id DESC LIMIT 1
        """;

    private const string Profile = $"""
        SELECT p.bio, coalesce(p.show_age, false), p.visible_since IS NOT NULL,
               ARRAY(SELECT i.intent FROM wecan.user_intents i WHERE i.user_id = @user ORDER BY i.intent),
               ARRAY(SELECT i.interest_code FROM wecan.user_interests i WHERE i.user_id = @user
                     ORDER BY i.interest_code),
               ARRAY(SELECT l.language_code FROM wecan.user_languages l WHERE l.user_id = @user
                     ORDER BY l.language_code),
               d.id, d.version, d.document_url, {AreaRow.Columns}
        FROM (SELECT WHERE wecan.can_use_discovery(@user)) eligible
        LEFT JOIN wecan.discovery_profiles p ON p.user_id = @user
        LEFT JOIN wecan.area_choices a ON a.code = p.area_code
        LEFT JOIN ({CurrentDocument}) d ON true
        """;

    public async Task<DiscoveryProfileState?> ReadAsync(Guid userId, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        return await ReadAsync(connection, transaction: null, userId, cancellationToken);
    }

    public async Task<ProfileSave> SaveAsync(Guid userId, DiscoveryProfileAnswers answers, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(answers);
        now = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (!await LockAccountAsync(connection, transaction, userId, cancellationToken))
        {
            return new ProfileSave.NotEligible();
        }

        // The row is created empty first, so two first saves at once take turns like any other two saves.
        await using (var create = new NpgsqlCommand("""
            INSERT INTO wecan.discovery_profiles (user_id, created_at, updated_at) VALUES (@user, @now, @now)
            ON CONFLICT (user_id) DO NOTHING
            """, connection, transaction))
        {
            create.Add("user", NpgsqlDbType.Uuid, userId);
            create.Add("now", NpgsqlDbType.TimestampTz, now);
            await create.ExecuteNonQueryAsync(cancellationToken);
        }

        var visible = (await LockProfileAsync(connection, transaction, userId, cancellationToken))!.ConsentId is not null;
        if (await UnknownChoiceAsync(connection, transaction, userId, answers, cancellationToken) is { } field)
        {
            return new ProfileSave.UnknownChoice(field);
        }

        // The photo is not one of these answers, so saving them cannot take it away.
        var missing = DiscoveryProfileRules.Missing(answers.Intents.Count > 0, answers.Interests.Count > 0,
            answers.AreaCode is not null, answers.Bio is not null, hasApprovedPhoto: true);
        if (visible && missing.Count > 0)
        {
            return new ProfileSave.Incomplete(missing);
        }

        await using (var command = new NpgsqlCommand("""
            UPDATE wecan.discovery_profiles
            SET area_code = @area, bio = @bio, show_age = @age, updated_at = greatest(@now, updated_at)
            WHERE user_id = @user;
            DELETE FROM wecan.user_intents WHERE user_id = @user;
            INSERT INTO wecan.user_intents (user_id, intent) SELECT @user, unnest(@intents);
            DELETE FROM wecan.user_interests WHERE user_id = @user;
            INSERT INTO wecan.user_interests (user_id, interest_code) SELECT @user, unnest(@interests);
            DELETE FROM wecan.user_languages WHERE user_id = @user;
            INSERT INTO wecan.user_languages (user_id, language_code) SELECT @user, unnest(@languages);
            """, connection, transaction))
        {
            command.Add("user", NpgsqlDbType.Uuid, userId);
            command.Add("area", NpgsqlDbType.Text, (object?)answers.AreaCode ?? DBNull.Value);
            command.Add("bio", NpgsqlDbType.Text, (object?)answers.Bio?.Value ?? DBNull.Value);
            command.Add("age", NpgsqlDbType.Boolean, answers.ShowAge);
            command.Add("now", NpgsqlDbType.TimestampTz, now);
            command.Add("intents", NpgsqlDbType.Array | NpgsqlDbType.Smallint,
                answers.Intents.Select(intent => (short)intent).ToArray());
            command.Add("interests", NpgsqlDbType.Array | NpgsqlDbType.Text, answers.Interests.ToArray());
            command.Add("languages", NpgsqlDbType.Array | NpgsqlDbType.Text, answers.Languages.ToArray());
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        var saved = await ReadAsync(connection, transaction, userId, cancellationToken)
            ?? throw new InvalidOperationException("The locked account stopped being eligible.");
        await transaction.CommitAsync(cancellationToken);
        return new ProfileSave.Saved(saved);
    }

    public async Task<VisibilityChange> ShowAsync(Guid userId, Guid consentDocumentId, bool hasApprovedPhoto,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        now = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (!await LockAccountAsync(connection, transaction, userId, cancellationToken))
        {
            return new VisibilityChange.NotEligible();
        }

        var locked = await LockProfileAsync(connection, transaction, userId, cancellationToken);
        var state = await ReadAsync(connection, transaction, userId, cancellationToken)
            ?? throw new InvalidOperationException("The locked account stopped being eligible.");
        var missing = DiscoveryProfileRules.Missing(state.Intents.Count > 0, state.Interests.Count > 0,
            state.Area is not null, state.Bio is not null, hasApprovedPhoto);
        if (locked is null || missing.Count > 0)
        {
            return new VisibilityChange.Incomplete(missing);
        }

        if (state.ConsentDocument is not { } document)
        {
            return new VisibilityChange.ConsentUnavailable();
        }

        if (document.Id != consentDocumentId)
        {
            return new VisibilityChange.ConsentOutdated();
        }

        if (locked.ConsentId == document.Id)
        {
            return new VisibilityChange.Done();
        }

        // Accepting a newer document while visible keeps the time the profile first appeared.
        await using (var command = new NpgsqlCommand("""
            UPDATE wecan.discovery_profiles
            SET visible_since = coalesce(visible_since, @now), consent_document_id = @document,
                updated_at = greatest(@now, updated_at)
            WHERE user_id = @user
            """, connection, transaction))
        {
            command.Add("user", NpgsqlDbType.Uuid, userId);
            command.Add("document", NpgsqlDbType.Uuid, document.Id);
            command.Add("now", NpgsqlDbType.TimestampTz, now);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await RecordConsentAsync(connection, transaction, userId, document.Id, ConsentAction.Accept, now,
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new VisibilityChange.Done();
    }

    public async Task<VisibilityChange> HideAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        now = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (!await LockAccountAsync(connection, transaction, userId, cancellationToken))
        {
            return new VisibilityChange.NotEligible();
        }

        if (await LockProfileAsync(connection, transaction, userId, cancellationToken) is not { ConsentId: { } accepted })
        {
            return new VisibilityChange.Done();
        }

        await using (var command = new NpgsqlCommand("""
            UPDATE wecan.discovery_profiles
            SET visible_since = NULL, consent_document_id = NULL, updated_at = greatest(@now, updated_at)
            WHERE user_id = @user
            """, connection, transaction))
        {
            command.Add("user", NpgsqlDbType.Uuid, userId);
            command.Add("now", NpgsqlDbType.TimestampTz, now);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await RecordConsentAsync(connection, transaction, userId, accepted, ConsentAction.Withdraw, now,
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new VisibilityChange.Done();
    }

    private static async Task<bool> LockAccountAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid userId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("SELECT wecan.lock_discovery_account(@user)", connection,
            transaction);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        return (bool)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    /// <summary>A locked profile, with the document it is shown under, or null while it is hidden.</summary>
    private sealed record LockedProfile(Guid? ConsentId);

    private static async Task<LockedProfile?> LockProfileAsync(NpgsqlConnection connection,
        NpgsqlTransaction transaction, Guid userId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            "SELECT consent_document_id FROM wecan.discovery_profiles WHERE user_id = @user FOR UPDATE", connection,
            transaction);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        return await command.ExecuteScalarAsync(cancellationToken) switch
        {
            null => null,
            Guid document => new LockedProfile(document),
            _ => new LockedProfile(ConsentId: null)
        };
    }

    // A value that is no longer offered stays valid for a profile that already has it, so an edit of another answer
    // is not refused because a list changed.
    private static async Task<ChoiceField?> UnknownChoiceAsync(NpgsqlConnection connection,
        NpgsqlTransaction transaction, Guid userId, DiscoveryProfileAnswers answers,
        CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT (SELECT count(*) FROM wecan.interests c WHERE c.code = ANY(@interests)
                      AND (c.is_active OR EXISTS (SELECT FROM wecan.user_interests u
                                                  WHERE u.user_id = @user AND u.interest_code = c.code))),
                   @area IS NULL OR EXISTS (
                       SELECT FROM wecan.area_choices c WHERE c.code = @area
                         AND (c.is_active OR EXISTS (SELECT FROM wecan.discovery_profiles p
                                                     WHERE p.user_id = @user AND p.area_code = c.code))),
                   (SELECT count(*) FROM wecan.languages c WHERE c.code = ANY(@languages)
                      AND (c.is_active OR EXISTS (SELECT FROM wecan.user_languages u
                                                  WHERE u.user_id = @user AND u.language_code = c.code)))
            """, connection, transaction);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("interests", NpgsqlDbType.Array | NpgsqlDbType.Text, answers.Interests.ToArray());
        command.Add("area", NpgsqlDbType.Text, (object?)answers.AreaCode ?? DBNull.Value);
        command.Add("languages", NpgsqlDbType.Array | NpgsqlDbType.Text, answers.Languages.ToArray());
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        await reader.ReadAsync(cancellationToken);
        return reader.GetInt64(0) != answers.Interests.Count ? ChoiceField.Interests
            : !reader.GetBoolean(1) ? ChoiceField.Area
            : reader.GetInt64(2) != answers.Languages.Count ? ChoiceField.Languages
            : null;
    }

    private static async Task RecordConsentAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid userId, Guid documentId, ConsentAction action, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            INSERT INTO wecan.user_consents (id, user_id, consent_document_id, action, recorded_at)
            VALUES (@id, @user, @document, @action, @now)
            """, connection, transaction);
        command.Add("id", NpgsqlDbType.Uuid, Guid.CreateVersion7());
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("document", NpgsqlDbType.Uuid, documentId);
        command.Add("action", NpgsqlDbType.Smallint, (short)action);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task<DiscoveryProfileState?> ReadAsync(NpgsqlConnection connection,
        NpgsqlTransaction? transaction, Guid userId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(Profile, connection, transaction);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return null;
        }

        return new DiscoveryProfileState(
            [.. (await reader.GetFieldValueAsync<short[]>(3, cancellationToken)).Select(value => (Intent)value)],
            await reader.GetFieldValueAsync<string[]>(4, cancellationToken),
            await reader.IsDBNullAsync(9, cancellationToken) ? null : AreaRow.Read(reader, 9),
            await reader.IsDBNullAsync(0, cancellationToken) ? null : reader.GetString(0),
            await reader.GetFieldValueAsync<string[]>(5, cancellationToken),
            reader.GetBoolean(1),
            reader.GetBoolean(2),
            await reader.IsDBNullAsync(6, cancellationToken)
                ? null
                : new DiscoveryConsentDocument(reader.GetGuid(6), reader.GetString(7), DocumentUrl(reader.GetString(8))));
    }

    private static Uri DocumentUrl(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var url) && url.Scheme == Uri.UriSchemeHttps
            && string.IsNullOrEmpty(url.UserInfo)
                ? url
                : throw new InvalidOperationException("Invalid published discovery document URL.");
}
