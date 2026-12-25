using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Moderation.Decisions;
using WeCan.Application.Features.Moderation.FeatureSwitches;
using WeCan.Domain.Features.Discovery;
using WeCan.Domain.Features.Staff;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Moderation.FeatureSwitches;

/// <summary>The feature switches on the moderation role.</summary>
internal sealed class PostgresFeatureSwitchDesk(
    [FromKeyedServices(DependencyInjection.ModerationDatabase)] NpgsqlDataSource dataSource) : IFeatureSwitchDesk
{
    // The record holds a change with the same time as the switch. A change on the server itself has no record.
    private const string Switches = """
        SELECT f.feature, f.is_on, f.changed_at, s.name, a.reason
        FROM wecan.feature_switches f
        LEFT JOIN LATERAL (
            SELECT r.staff_id, r.reason FROM wecan.staff_actions r
            WHERE r.feature = f.feature AND r.created_at = f.changed_at
            ORDER BY r.id DESC LIMIT 1) a ON true
        LEFT JOIN wecan.staff_accounts s ON s.id = a.staff_id
        """;

    public async Task<IReadOnlyList<FeatureSwitch>> ListAsync(CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand(Switches + " ORDER BY f.feature");
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var switches = new List<FeatureSwitch>();
        while (await reader.ReadAsync(cancellationToken))
        {
            switches.Add(await ReadAsync(reader, cancellationToken));
        }

        return switches;
    }

    public async Task<FeatureSwitch?> SetAsync(DiscoveryFeature feature, bool isOn, StaffDecision decision,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(decision);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        // The row waits for another manager who changes it, and then only the first of two equal changes counts.
        await using (var change = new NpgsqlCommand("""
            UPDATE wecan.feature_switches SET is_on = @on, changed_at = @now
            WHERE feature = @feature AND is_on <> @on
              AND EXISTS (SELECT FROM wecan.staff_accounts WHERE id = @staff AND role = 2 AND status = 2)
            """, connection, transaction))
        {
            change.Add("feature", NpgsqlDbType.Smallint, (short)feature);
            change.Add("on", NpgsqlDbType.Boolean, isOn);
            change.Add("staff", NpgsqlDbType.Uuid, decision.StaffId);
            change.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(decision.At));
            if (await change.ExecuteNonQueryAsync(cancellationToken) == 0)
            {
                return null;
            }
        }

        await ModerationSql.RecordAsync(connection, transaction,
            isOn ? StaffActionKind.FeatureOpened : StaffActionKind.FeatureClosed, decision,
            new ModerationSql.Details(Feature: feature), cancellationToken);
        FeatureSwitch changed;
        await using (var read = new NpgsqlCommand(Switches + " WHERE f.feature = @feature", connection, transaction))
        {
            read.Add("feature", NpgsqlDbType.Smallint, (short)feature);
            await using var reader = await read.ExecuteReaderAsync(cancellationToken);
            await reader.ReadAsync(cancellationToken);
            changed = await ReadAsync(reader, cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return changed;
    }

    private static async Task<FeatureSwitch> ReadAsync(NpgsqlDataReader reader, CancellationToken cancellationToken) =>
        new((DiscoveryFeature)reader.GetInt16(0), reader.GetBoolean(1),
            await reader.GetFieldValueAsync<DateTimeOffset>(2, cancellationToken),
            await reader.TextAsync(3, cancellationToken), await reader.TextAsync(4, cancellationToken));
}
