using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Bands.Readings;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Bands;
using WeCan.Infrastructure.Features.Profiles;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Bands;

/// <summary>The readings of bands, on the same role as the bands themselves.</summary>
/// <remarks>
/// A copy takes the turn of the person like every change of the band. It is either saved before the band is disconnected
/// or a permission withdrawn, or refused afterwards.
/// </remarks>
internal sealed class PostgresBandReadings(
    [FromKeyedServices(DependencyInjection.BandDatabase)] NpgsqlDataSource dataSource) : IBandReadingStore
{
    public async Task<Outcome<SavedReadings>> SaveAsync(Guid userId, CopiedReadings readings, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(readings);
        now = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (!await DiscoveryAccountSql.LockAsync(connection, transaction, userId, cancellationToken))
        {
            return new Outcome<SavedReadings>.Refused(new Refusal.NotEligible());
        }

        await PostgresBands.TakeTurnAsync(connection, transaction, userId, cancellationToken);
        if (await PairingAsync(connection, transaction, userId, readings.ConnectionId, cancellationToken)
            is not { } pairing)
        {
            return new Outcome<SavedReadings>.Refused(new Refusal.Conflict("band_not_connected"));
        }

        var steps = BandReadings.Kept(readings.Steps, pairing.ConnectedAt, now);
        var heartRates = BandReadings.Kept(readings.HeartRates, pairing.ConnectedAt, now);
        var saved = steps.Count + heartRates.Count;
        var ignored = readings.Steps.Count + readings.HeartRates.Count - saved;
        if (saved == 0)
        {
            return new Outcome<SavedReadings>.Done(new SavedReadings(0, ignored, pairing.LastSavedAt));
        }

        await SaveStepsAsync(connection, transaction, userId, steps, cancellationToken);
        await SaveHeartRatesAsync(connection, transaction, userId, heartRates, cancellationToken);
        await using (var command = new NpgsqlCommand(
            "UPDATE wecan.band_connections SET last_saved_at = @now WHERE user_id = @user", connection, transaction))
        {
            command.Add("user", NpgsqlDbType.Uuid, userId);
            command.Add("now", NpgsqlDbType.TimestampTz, now);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return new Outcome<SavedReadings>.Done(new SavedReadings(saved, ignored, now));
    }

    public async Task<DayReadings?> ReadAsync(Guid userId, BandDay day, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(day);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using (var eligible = new NpgsqlCommand("SELECT wecan.can_use_discovery(@user)", connection))
        {
            eligible.Add("user", NpgsqlDbType.Uuid, userId);
            if (!(bool)(await eligible.ExecuteScalarAsync(cancellationToken))!)
            {
                return null;
            }
        }

        var steps = new List<SavedSteps>();
        await using (var command = new NpgsqlCommand("""
            SELECT starts_at, steps, distance_meters, calories FROM wecan.band_steps
            WHERE user_id = @user AND starts_at >= @from AND starts_at < @until ORDER BY starts_at
            """, connection))
        {
            AddDay(command, userId, day);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                steps.Add(new SavedSteps(await reader.GetFieldValueAsync<DateTimeOffset>(0, cancellationToken),
                    reader.GetInt32(1),
                    await reader.IsDBNullAsync(2, cancellationToken) ? null : reader.GetInt32(2),
                    await reader.IsDBNullAsync(3, cancellationToken) ? null : reader.GetInt32(3)));
            }
        }

        var heartRates = new List<SavedHeartRate>();
        await using (var command = new NpgsqlCommand("""
            SELECT measured_at, beats_per_minute FROM wecan.band_heart_rates
            WHERE user_id = @user AND measured_at >= @from AND measured_at < @until ORDER BY measured_at
            """, connection))
        {
            AddDay(command, userId, day);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                heartRates.Add(new SavedHeartRate(await reader.GetFieldValueAsync<DateTimeOffset>(0, cancellationToken),
                    reader.GetInt16(1)));
            }
        }

        return new DayReadings(steps, heartRates);
    }

    private sealed record Pairing(DateTimeOffset ConnectedAt, DateTimeOffset? LastSavedAt);

    private static async Task<Pairing?> PairingAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid userId, Guid connectionId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT connected_at, last_saved_at FROM wecan.band_connections
            WHERE user_id = @user AND connection_id = @connection
            """, connection, transaction);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("connection", NpgsqlDbType.Uuid, connectionId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new Pairing(await reader.GetFieldValueAsync<DateTimeOffset>(0, cancellationToken),
                await reader.IsDBNullAsync(1, cancellationToken)
                    ? null : await reader.GetFieldValueAsync<DateTimeOffset>(1, cancellationToken))
            : null;
    }

    // The slot that is running is copied again and has grown by then. A late copy with fewer steps is an older one, for
    // example from a phone that was offline, and changes nothing.
    private static async Task SaveStepsAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid userId,
        IReadOnlyList<StepSlot> steps, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            INSERT INTO wecan.band_steps AS b (user_id, starts_at, steps, distance_meters, calories)
            SELECT @user, s.starts_at, s.steps, s.distance_meters, s.calories
            FROM unnest(@times, @steps, @distances, @calories) AS s (starts_at, steps, distance_meters, calories)
            ON CONFLICT (user_id, starts_at) DO UPDATE
            SET steps = EXCLUDED.steps, distance_meters = EXCLUDED.distance_meters, calories = EXCLUDED.calories
            WHERE EXCLUDED.steps >= b.steps
            """, connection, transaction);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("times", NpgsqlDbType.Array | NpgsqlDbType.TimestampTz, steps.Select(s => s.StartsAt).ToArray());
        command.Add("steps", NpgsqlDbType.Array | NpgsqlDbType.Integer, steps.Select(s => s.Steps).ToArray());
        command.Add("distances", NpgsqlDbType.Array | NpgsqlDbType.Integer,
            steps.Select(s => s.DistanceMeters).ToArray());
        command.Add("calories", NpgsqlDbType.Array | NpgsqlDbType.Integer, steps.Select(s => s.Calories).ToArray());
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task SaveHeartRatesAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid userId, IReadOnlyList<HeartRate> heartRates, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            INSERT INTO wecan.band_heart_rates (user_id, measured_at, beats_per_minute)
            SELECT @user, h.measured_at, h.beats FROM unnest(@times, @beats) AS h (measured_at, beats)
            ON CONFLICT (user_id, measured_at) DO UPDATE SET beats_per_minute = EXCLUDED.beats_per_minute
            """, connection, transaction);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("times", NpgsqlDbType.Array | NpgsqlDbType.TimestampTz,
            heartRates.Select(h => h.MeasuredAt).ToArray());
        command.Add("beats", NpgsqlDbType.Array | NpgsqlDbType.Smallint,
            heartRates.Select(h => (short)h.BeatsPerMinute).ToArray());
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static void AddDay(NpgsqlCommand command, Guid userId, BandDay day)
    {
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("from", NpgsqlDbType.TimestampTz, day.From);
        command.Add("until", NpgsqlDbType.TimestampTz, day.Until);
    }
}
