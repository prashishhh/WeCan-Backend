using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Communities.Communities;
using WeCan.Application.Features.Events.Events;
using WeCan.Application.Features.Media.Covers;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Media;
using WeCan.Infrastructure.Features.Profiles;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Media.Covers;

/// <summary>Covers on the role of photos, which reads no event or community: a function says who may change a cover.</summary>
/// <remarks>
/// Locks are taken in one order: the caller's account, the event or community, then its covers. The check by staff takes
/// the last one too, so a cover is decided once and never after it was taken away.
/// </remarks>
internal sealed class PostgresCovers(
    [FromKeyedServices(DependencyInjection.PhotoDatabase)] NpgsqlDataSource dataSource) : ICovers
{
    public async Task<Refusal?> CanChangeAsync(Guid userId, CoverSubject subject, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(subject);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        return await LockAsync(connection, transaction, userId, subject, RegistrationSql.Truncate(now),
            cancellationToken);
    }

    public async Task<Refusal?> AddAsync(Guid userId, CoverSubject subject, string storageKey, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(subject);
        now = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (await LockAsync(connection, transaction, userId, subject, now, cancellationToken) is { } refusal)
        {
            return refusal;
        }

        await TakeAwayAsync(connection, transaction, subject, withShown: false, now, cancellationToken);
        await using (var command = new NpgsqlCommand("""
            INSERT INTO wecan.media_files (id, owner_id, purpose, subject_id, storage_key, state, uploaded_at)
            VALUES (@id, @user, @purpose, @subject, @key, 1, @now)
            """, connection, transaction))
        {
            command.Add("id", NpgsqlDbType.Uuid, Guid.CreateVersion7());
            command.Add("user", NpgsqlDbType.Uuid, userId);
            command.Add("purpose", NpgsqlDbType.Smallint, (short)subject.Purpose);
            command.Add("subject", NpgsqlDbType.Uuid, subject.Id);
            command.Add("key", NpgsqlDbType.Text, storageKey);
            command.Add("now", NpgsqlDbType.TimestampTz, now);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        if (!await MediaSql.TakeOutAsync(connection, transaction, storageKey, cancellationToken))
        {
            throw new InvalidOperationException("The stored files were already given up.");
        }

        await transaction.CommitAsync(cancellationToken);
        return null;
    }

    public async Task<Refusal?> RemoveAsync(Guid userId, CoverSubject subject, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(subject);
        now = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (await LockAsync(connection, transaction, userId, subject, now, cancellationToken) is { } refusal)
        {
            return refusal;
        }

        await TakeAwayAsync(connection, transaction, subject, withShown: true, now, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return null;
    }

    // Why the caller may not change the cover, or null, and then nobody else changes it until the end.
    private static async Task<Refusal?> LockAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid userId, CoverSubject subject, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (!await DiscoveryAccountSql.LockAsync(connection, transaction, userId, cancellationToken))
        {
            return new Refusal.NotEligible();
        }

        await using (var command = new NpgsqlCommand(
            "SELECT is_seen, may_change, is_open FROM wecan.lock_cover_subject(@user, @purpose, @subject, @now)",
            connection, transaction))
        {
            command.Add("user", NpgsqlDbType.Uuid, userId);
            command.Add("purpose", NpgsqlDbType.Smallint, (short)subject.Purpose);
            command.Add("subject", NpgsqlDbType.Uuid, subject.Id);
            command.Add("now", NpgsqlDbType.TimestampTz, now);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken))
            {
                return new Refusal.NotFound();
            }

            // Only those who see it learn that they lack a role.
            if (!reader.GetBoolean(1))
            {
                return reader.GetBoolean(0) ? new Refusal.RoleRequired() : new Refusal.NotFound();
            }

            if (!reader.GetBoolean(2))
            {
                return new Refusal.Conflict(subject.Purpose is PhotoPurpose.EventCover
                    ? EventConflicts.Closed : CommunityConflicts.Closed);
            }
        }

        await using var turn = new NpgsqlCommand("SELECT wecan.lock_photos(@subject)", connection, transaction);
        turn.Add("subject", NpgsqlDbType.Uuid, subject.Id);
        await turn.ExecuteNonQueryAsync(cancellationToken);
        return null;
    }

    private static async Task TakeAwayAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        CoverSubject subject, bool withShown, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT wecan.remove_photo(id, @now) FROM wecan.media_files
            WHERE subject_id = @subject AND purpose > 1 AND (state IN (1, 3) OR (state = 2 AND @shown))
            """, connection, transaction);
        command.Add("subject", NpgsqlDbType.Uuid, subject.Id);
        command.Add("shown", NpgsqlDbType.Boolean, withShown);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
