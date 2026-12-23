using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Registration;
using WeCan.Application.Features.Registration.SaveRegistrationConsents;
using WeCan.Domain.Features.Registration;

namespace WeCan.Infrastructure.Features.Registration.SaveRegistrationConsents;

/// <summary>
/// Replaces a draft's consent decisions in one transaction while the draft and its credential are locked.
/// </summary>
/// <remarks>
/// Decision times come from the database clock, the same clock the account trigger compares them with at
/// completion. A repeated identical decision keeps its first time, so retries never rewrite the record.
/// </remarks>
internal sealed class PostgresRegistrationConsents(
    [FromKeyedServices(DependencyInjection.RegistrationDatabase)] NpgsqlDataSource dataSource,
    TimeProvider clock) : IRegistrationConsents
{
    private const string OwnedDraft = PostgresRegistrationTokens.LiveCredential + " AND p.id = @draft AND t.id = @token";

    public async Task<ConsentsOutcome> SaveAsync(RegistrationAccess access, IReadOnlyList<ConsentDecision> decisions,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(access);
        ArgumentNullException.ThrowIfNull(decisions);
        var now = clock.GetUtcNow();
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        // Lock both rows, then recheck both deadlines: the request may have waited for the lock.
        await using (var command = new NpgsqlCommand($"""
            SELECT least(p.expires_at, t.expires_at),
                   p.full_name IS NOT NULL AND p.display_name IS NOT NULL AND p.date_of_birth IS NOT NULL
                       AND p.username IS NOT NULL
            {OwnedDraft} FOR UPDATE OF p, t
            """, connection, transaction))
        {
            command.Add("draft", NpgsqlDbType.Uuid, access.DraftId);
            command.Add("token", NpgsqlDbType.Uuid, access.TokenId);
            command.Add("now", NpgsqlDbType.TimestampTz, now);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken)
                || await reader.GetFieldValueAsync<DateTimeOffset>(0, cancellationToken) <= clock.GetUtcNow())
            {
                return new ConsentsOutcome.VerificationRequired();
            }

            if (!reader.GetBoolean(1))
            {
                return new ConsentsOutcome.StepRequired();
            }
        }

        // Without published required documents no request can succeed. Report that before judging the input.
        await using (var command = new NpgsqlCommand("""
            SELECT count(DISTINCT document_type) FROM wecan.registration_document_versions
            WHERE document_type = ANY (@required) AND NOT superseded
            """, connection, transaction))
        {
            var required = RegistrationConsents.DocumentTypes.Where(RegistrationConsents.IsRequired).ToArray();
            command.Add("required", NpgsqlDbType.Array | NpgsqlDbType.Text, required);
            if ((long)(await command.ExecuteScalarAsync(cancellationToken))! != required.Length)
            {
                return new ConsentsOutcome.Unavailable();
            }
        }

        var check = await CheckAsync(connection, transaction, decisions, cancellationToken);
        if (check is not null)
        {
            return check;
        }

        var ids = decisions.Select(decision => decision.DocumentId).ToArray();
        await using (var command = new NpgsqlCommand("""
            DELETE FROM wecan.pending_registration_consents
            WHERE pending_registration_id = @draft AND consent_document_id <> ALL (@ids);
            INSERT INTO wecan.pending_registration_consents
                (pending_registration_id, consent_document_id, action, recorded_at)
            SELECT @draft, decision.document, decision.action, statement_timestamp()
            FROM unnest(@ids, @actions) AS decision(document, action)
            ON CONFLICT (pending_registration_id, consent_document_id) DO UPDATE
            SET action = excluded.action, recorded_at = excluded.recorded_at
            WHERE pending_registration_consents.action <> excluded.action;
            """, connection, transaction))
        {
            command.Add("draft", NpgsqlDbType.Uuid, access.DraftId);
            command.Add("ids", NpgsqlDbType.Array | NpgsqlDbType.Uuid, ids);
            command.Add("actions", NpgsqlDbType.Array | NpgsqlDbType.Smallint,
                decisions.Select(decision => (short)decision.Action).ToArray());
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        var saved = new List<SavedConsent>();
        await using (var command = new NpgsqlCommand("""
            SELECT d.id, d.document_type, d.version, c.action, c.recorded_at
            FROM wecan.pending_registration_consents c
            JOIN wecan.registration_document_versions d ON d.id = c.consent_document_id
            WHERE c.pending_registration_id = @draft
            ORDER BY array_position(@types, d.document_type)
            """, connection, transaction))
        {
            command.Add("draft", NpgsqlDbType.Uuid, access.DraftId);
            command.Add("types", NpgsqlDbType.Array | NpgsqlDbType.Text, RegistrationConsents.DocumentTypes.ToArray());
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                saved.Add(new SavedConsent(
                    await reader.GetFieldValueAsync<Guid>(0, cancellationToken),
                    await reader.GetFieldValueAsync<string>(1, cancellationToken),
                    await reader.GetFieldValueAsync<string>(2, cancellationToken),
                    (ConsentAction)await reader.GetFieldValueAsync<short>(3, cancellationToken),
                    await reader.GetFieldValueAsync<DateTimeOffset>(4, cancellationToken)));
            }
        }

        await transaction.CommitAsync(cancellationToken);
        return new ConsentsOutcome.Saved(saved);
    }

    /// <summary>
    /// Returns null when every decision names a published registration document version that no newer material
    /// version replaces, with an allowed action, and both required documents are decided. Otherwise returns the
    /// outcome to report. The rule matches the account trigger, so a saved set stays valid at completion unless a
    /// material version is published in between.
    /// </summary>
    private static async Task<ConsentsOutcome?> CheckAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        IReadOnlyList<ConsentDecision> decisions, CancellationToken cancellationToken)
    {
        // Unknown, unpublished and unrelated documents are absent from the view and therefore invalid.
        var documents = new Dictionary<Guid, (string Type, string Version, bool Current)>();
        await using (var command = new NpgsqlCommand("""
            SELECT id, document_type, version, NOT superseded
            FROM wecan.registration_document_versions
            WHERE id = ANY (@ids)
            """, connection, transaction))
        {
            command.Add("ids", NpgsqlDbType.Array | NpgsqlDbType.Uuid,
                decisions.Select(decision => decision.DocumentId).ToArray());
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                documents[await reader.GetFieldValueAsync<Guid>(0, cancellationToken)] = (
                    await reader.GetFieldValueAsync<string>(1, cancellationToken),
                    await reader.GetFieldValueAsync<string>(2, cancellationToken),
                    await reader.GetFieldValueAsync<bool>(3, cancellationToken));
            }
        }

        var types = new HashSet<string>(StringComparer.Ordinal);
        var outdated = false;
        foreach (var decision in decisions)
        {
            if (!documents.TryGetValue(decision.DocumentId, out var document)
                || !string.Equals(document.Version, decision.Version, StringComparison.Ordinal)
                || !RegistrationConsents.IsAllowed(document.Type, decision.Action) || !types.Add(document.Type))
            {
                return new ConsentsOutcome.Invalid();
            }

            outdated |= !document.Current;
        }

        if (!RegistrationConsents.DocumentTypes.Where(RegistrationConsents.IsRequired).All(types.Contains))
        {
            return new ConsentsOutcome.Invalid();
        }

        return outdated ? new ConsentsOutcome.Outdated() : null;
    }
}
