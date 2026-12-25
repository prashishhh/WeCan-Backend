using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Notifications.QuietTimes;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Notifications;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Notifications.QuietTimes;

/// <summary>Quiet hours on the role of the notifications, in the row of the alert settings.</summary>
internal sealed class PostgresQuietTimes(
    [FromKeyedServices(DependencyInjection.NotificationsDatabase)] NpgsqlDataSource dataSource) : IQuietTimes
{
    public async Task<QuietTime?> GetAsync(Guid userId, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand("""
            SELECT s.quiet_is_on, s.quiet_from, s.quiet_until, s.quiet_zone
            FROM (SELECT WHERE wecan.can_use_discovery(@user)) eligible
            LEFT JOIN wecan.notification_settings s ON s.user_id = @user
            """);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return null;
        }

        return await ReadHoursAsync(reader, 1, cancellationToken) is { } hours
            ? new QuietTime(reader.GetBoolean(0), hours) : QuietTime.Off;
    }

    /// <remarks>Somebody who saved no switches yet keeps them all on, as without a row.</remarks>
    public async Task<Refusal?> SaveAsync(Guid userId, QuietTime quiet, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(quiet);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using (var save = new NpgsqlCommand("""
            INSERT INTO wecan.notification_settings
                (user_id, messages, requests, invitations, answers, changes, reminders, updated_at,
                 quiet_is_on, quiet_from, quiet_until, quiet_zone)
            SELECT @user, true, true, true, true, true, true, @now, @on, @from, @until, @zone
            WHERE wecan.can_use_discovery(@user)
            ON CONFLICT (user_id) DO UPDATE SET
                quiet_is_on = EXCLUDED.quiet_is_on, quiet_from = EXCLUDED.quiet_from,
                quiet_until = EXCLUDED.quiet_until, quiet_zone = EXCLUDED.quiet_zone, updated_at = EXCLUDED.updated_at
            """, connection, transaction))
        {
            save.Add("user", NpgsqlDbType.Uuid, userId);
            save.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(now));
            save.Add("on", NpgsqlDbType.Boolean, quiet.IsOn);
            save.Add("from", NpgsqlDbType.Time, quiet.Hours.From);
            save.Add("until", NpgsqlDbType.Time, quiet.Hours.Until);
            save.Add("zone", NpgsqlDbType.Text, quiet.Hours.TimeZone);
            if (await save.ExecuteNonQueryAsync(cancellationToken) == 0)
            {
                return new Refusal.NotEligible();
            }
        }

        // What waits for the end of the old hours is looked at again, and waits on if the new ones are running.
        await using (var again = new NpgsqlCommand(
            "UPDATE wecan.phone_alerts SET next_at = least(next_at, @now) WHERE user_id = @user AND is_held",
            connection, transaction))
        {
            again.Add("user", NpgsqlDbType.Uuid, userId);
            again.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(now));
            await again.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return null;
    }

    /// <summary>Reads the hours from the first of their three columns on, or null when none are stored.</summary>
    internal static async Task<QuietHours?> ReadHoursAsync(NpgsqlDataReader reader, int first,
        CancellationToken cancellationToken) =>
        await reader.IsDBNullAsync(first, cancellationToken)
            ? null
            : new QuietHours(await reader.GetFieldValueAsync<TimeOnly>(first, cancellationToken),
                await reader.GetFieldValueAsync<TimeOnly>(first + 1, cancellationToken), reader.GetString(first + 2));
}
