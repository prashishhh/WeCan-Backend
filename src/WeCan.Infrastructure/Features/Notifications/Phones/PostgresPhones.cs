using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Notifications.Phones;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Notifications;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Notifications.Phones;

/// <summary>Phones and alert settings on the role of the notifications.</summary>
internal sealed class PostgresPhones(
    [FromKeyedServices(DependencyInjection.NotificationsDatabase)] NpgsqlDataSource dataSource) : IPhones
{
    public async Task<AlertSettings?> GetSettingsAsync(Guid userId, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand("""
            SELECT s.messages, s.requests, s.invitations, s.answers, s.changes, s.reminders
            FROM (SELECT WHERE wecan.can_use_discovery(@user)) eligible
            LEFT JOIN wecan.notification_settings s ON s.user_id = @user
            """);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? await ReadSettingsAsync(reader, 0, cancellationToken) : null;
    }

    public async Task<Refusal?> SaveSettingsAsync(Guid userId, AlertSettings settings, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        await using var command = dataSource.CreateCommand("""
            INSERT INTO wecan.notification_settings
                (user_id, messages, requests, invitations, answers, changes, reminders, updated_at)
            SELECT @user, @messages, @requests, @invitations, @answers, @changes, @reminders, @now
            WHERE wecan.can_use_discovery(@user)
            ON CONFLICT (user_id) DO UPDATE SET
                messages = EXCLUDED.messages, requests = EXCLUDED.requests, invitations = EXCLUDED.invitations,
                answers = EXCLUDED.answers, changes = EXCLUDED.changes, reminders = EXCLUDED.reminders,
                updated_at = EXCLUDED.updated_at
            """);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("messages", NpgsqlDbType.Boolean, settings.Messages);
        command.Add("requests", NpgsqlDbType.Boolean, settings.Requests);
        command.Add("invitations", NpgsqlDbType.Boolean, settings.Invitations);
        command.Add("answers", NpgsqlDbType.Boolean, settings.Answers);
        command.Add("changes", NpgsqlDbType.Boolean, settings.Changes);
        command.Add("reminders", NpgsqlDbType.Boolean, settings.Reminders);
        command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(now));
        return await command.ExecuteNonQueryAsync(cancellationToken) == 1 ? null : new Refusal.NotEligible();
    }

    /// <remarks>Two accounts that bring the same registration at once wait for each other, and the later one keeps it.</remarks>
    public async Task<Refusal?> RegisterAsync(Guid userId, Phone phone, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(phone);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using (var turn = new NpgsqlCommand("""
            SELECT wecan.can_use_discovery(@user), pg_advisory_xact_lock(hashtextextended('phone:' || @registration, 0))
            """, connection, transaction))
        {
            turn.Add("user", NpgsqlDbType.Uuid, userId);
            turn.Add("registration", NpgsqlDbType.Text, phone.RegistrationId);
            if (await turn.ExecuteScalarAsync(cancellationToken) is not true)
            {
                return new Refusal.NotEligible();
            }
        }

        await using (var command = new NpgsqlCommand("""
            DELETE FROM wecan.push_devices
            WHERE registration_id = @registration AND (user_id, installation_id) <> (@user, @installation);
            INSERT INTO wecan.push_devices
                (user_id, installation_id, session_id, registration_id, language, registered_at)
            VALUES (@user, @installation, @session, @registration, @language, @now)
            ON CONFLICT (user_id, installation_id) DO UPDATE SET
                session_id = EXCLUDED.session_id, registration_id = EXCLUDED.registration_id,
                language = EXCLUDED.language, registered_at = EXCLUDED.registered_at;
            DELETE FROM wecan.push_devices
            WHERE user_id = @user AND installation_id <> @installation AND installation_id NOT IN (
                SELECT installation_id FROM wecan.push_devices
                WHERE user_id = @user AND installation_id <> @installation
                ORDER BY registered_at DESC, installation_id
                LIMIT @others);
            """, connection, transaction))
        {
            command.Add("user", NpgsqlDbType.Uuid, userId);
            command.Add("installation", NpgsqlDbType.Uuid, phone.InstallationId);
            command.Add("session", NpgsqlDbType.Uuid, phone.SessionId);
            command.Add("registration", NpgsqlDbType.Text, phone.RegistrationId);
            command.Add("language", NpgsqlDbType.Smallint, (short)phone.Language);
            command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(now));
            command.Add("others", NpgsqlDbType.Integer, AlertRules.MostPhones - 1);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return null;
    }

    public async Task RemoveAsync(Guid userId, Guid installationId, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand(
            "DELETE FROM wecan.push_devices WHERE user_id = @user AND installation_id = @installation");
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("installation", NpgsqlDbType.Uuid, installationId);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<int> RemoveOlderAsync(DateTimeOffset before, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand(
            "DELETE FROM wecan.push_devices WHERE registered_at < @before");
        command.Add("before", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(before));
        return await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>Reads the six switches from their first column on. A person without a row gets everything.</summary>
    internal static async Task<AlertSettings> ReadSettingsAsync(NpgsqlDataReader reader, int first,
        CancellationToken cancellationToken) =>
        await reader.IsDBNullAsync(first, cancellationToken)
            ? AlertSettings.Everything
            : new AlertSettings(reader.GetBoolean(first), reader.GetBoolean(first + 1), reader.GetBoolean(first + 2),
                reader.GetBoolean(first + 3), reader.GetBoolean(first + 4), reader.GetBoolean(first + 5));
}
