using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Moderation.Decisions;
using WeCan.Application.Features.Moderation.Photos;
using WeCan.Application.Features.Moderation.ReportCases;
using WeCan.Domain.Features.Media;
using WeCan.Domain.Features.Moderation;
using WeCan.Domain.Features.Notifications;
using WeCan.Domain.Features.Safety;
using WeCan.Domain.Features.Staff;
using WeCan.Domain.Features.Users;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Moderation.Photos;

/// <summary>The check of photos on the moderation role.</summary>
/// <remarks>
/// A decision takes the lock on the person's photos that their own changes take, so a photo is decided once and never
/// after its owner took it away. An action that answers a case locks the case first, as every decision about one does.
/// </remarks>
internal sealed class PostgresPhotoChecks(
    [FromKeyedServices(DependencyInjection.ModerationDatabase)] NpgsqlDataSource dataSource) : IPhotoChecks
{
    private sealed record Locked(Guid OwnerId, PhotoState State, Guid? Replaces);

    public async Task<PhotoCheck?> FindAsync(Guid staffId, Guid photoId, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        PhotoCheck check;
        await using (var command = new NpgsqlCommand($"""
            SELECT u.id, u.username, n.display_name, u.status, m.replaces_id, m.uploaded_at, {PhotoSql.Columns}
            FROM wecan.media_files m
            JOIN wecan.users u ON u.id = m.owner_id
            LEFT JOIN wecan.user_profiles n ON n.user_id = u.id
            WHERE m.id = @photo AND m.state IN (1, 2) AND wecan.staff_may_handle(@staff, m.owner_id)
            """, connection))
        {
            command.Add("photo", NpgsqlDbType.Uuid, photoId);
            command.Add("staff", NpgsqlDbType.Uuid, staffId);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken))
            {
                return null;
            }

            check = new PhotoCheck(
                new ReviewedPerson(reader.GetGuid(0), await reader.TextAsync(1, cancellationToken),
                    await reader.TextAsync(2, cancellationToken), (AccountStatus)reader.GetInt16(3)),
                PhotoSql.Read(reader, 6), await reader.IsDBNullAsync(4, cancellationToken) ? null : reader.GetGuid(4),
                await reader.GetFieldValueAsync<DateTimeOffset>(5, cancellationToken), []);
        }

        var all = await PhotoSql.OfPersonAsync(connection, check.Person.Id, cancellationToken);
        return check with { Others = [.. all.Where(photo => photo.Id != photoId)] };
    }

    public async Task<DecisionOutcome> ApproveAsync(Guid photoId, bool showsFace, StaffDecision decision,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(decision);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (await LockAsync(connection, transaction, photoId, decision.StaffId, cancellationToken)
            is not { State: PhotoState.Waiting } photo)
        {
            return new DecisionOutcome.NotFound();
        }

        var hadMain = await HasMainAsync(connection, transaction, photo.OwnerId, cancellationToken);
        // The new photo is approved in the old one's place before that one goes, so a visible profile is never without
        // a photo in between.
        await using (var command = new NpgsqlCommand("""
            UPDATE wecan.media_files m
            SET state = 2, shows_face = @face, decided_at = greatest(@now, m.uploaded_at), decided_by = @staff,
                replaces_id = NULL,
                position = coalesce(m.position, (SELECT o.position FROM wecan.media_files o WHERE o.id = @replaces))
            WHERE m.id = @photo;
            SELECT wecan.remove_photo(@replaces, @now) WHERE @replaces IS NOT NULL;
            """, connection, transaction))
        {
            command.Add("photo", NpgsqlDbType.Uuid, photoId);
            command.Add("face", NpgsqlDbType.Boolean, showsFace);
            command.Add("staff", NpgsqlDbType.Uuid, decision.StaffId);
            command.Add("replaces", NpgsqlDbType.Uuid, (object?)photo.Replaces ?? DBNull.Value);
            command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(decision.At));
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        if (hadMain && !await HasMainAsync(connection, transaction, photo.OwnerId, cancellationToken))
        {
            return new DecisionOutcome.MainPhotoNeedsFace();
        }

        await ModerationSql.TellAsync(connection, transaction, NotificationKind.PhotoApproved, photo.OwnerId, photoId,
            decision.At, cancellationToken);
        await ModerationSql.RecordAsync(connection, transaction, StaffActionKind.PhotoApproved, decision,
            new ModerationSql.Details(photo.OwnerId, PhotoId: photoId), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new DecisionOutcome.Done();
    }

    public async Task<DecisionOutcome> RefuseAsync(Guid photoId, PhotoRefusal refusal, StaffDecision decision,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(decision);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (await LockAsync(connection, transaction, photoId, decision.StaffId, cancellationToken)
            is not { State: PhotoState.Waiting } photo)
        {
            return new DecisionOutcome.NotFound();
        }

        await using (var command = new NpgsqlCommand("""
            UPDATE wecan.media_files
            SET state = 3, refusal = @refusal, position = NULL, replaces_id = NULL,
                decided_at = greatest(@now, uploaded_at), decided_by = @staff
            WHERE id = @photo
            """, connection, transaction))
        {
            command.Add("photo", NpgsqlDbType.Uuid, photoId);
            command.Add("refusal", NpgsqlDbType.Smallint, (short)refusal);
            command.Add("staff", NpgsqlDbType.Uuid, decision.StaffId);
            command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(decision.At));
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await ModerationSql.TellAsync(connection, transaction, NotificationKind.PhotoRefused, photo.OwnerId, photoId,
            decision.At, cancellationToken);
        await ModerationSql.RecordAsync(connection, transaction, StaffActionKind.PhotoRefused, decision,
            new ModerationSql.Details(photo.OwnerId, PhotoId: photoId, Refusal: refusal), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new DecisionOutcome.Done();
    }

    public async Task<DecisionOutcome> RemoveAsync(Guid photoId, Guid? caseId, ReportReason rule,
        StaffDecision decision, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(decision);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        var answered = caseId is { } id
            ? await ModerationSql.LockCaseAsync(connection, transaction, id, cancellationToken) : null;
        if ((caseId is not null && answered is null)
            || await LockAsync(connection, transaction, photoId, decision.StaffId, cancellationToken)
                is not { State: PhotoState.Approved } photo
            || (answered is not null && answered.SubjectId != photo.OwnerId))
        {
            return new DecisionOutcome.NotFound();
        }

        await using (var command = new NpgsqlCommand("SELECT wecan.remove_photo(@photo, @now)", connection,
            transaction))
        {
            command.Add("photo", NpgsqlDbType.Uuid, photoId);
            command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(decision.At));
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await ModerationSql.NotifyAsync(connection, transaction, photo.OwnerId, AccountNoticeKind.ContentRemoved, rule,
            ReportTarget.Photo, decision.At, cancellationToken);
        if (answered is { IsOpen: true })
        {
            await ModerationSql.CloseCaseAsync(connection, transaction, caseId!.Value,
                ReportCaseOutcome.ContentRemoved, decision.At, cancellationToken);
        }

        await ModerationSql.RecordAsync(connection, transaction, StaffActionKind.PhotoRemoved, decision,
            new ModerationSql.Details(photo.OwnerId, caseId, rule, PhotoId: photoId), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new DecisionOutcome.Done();
    }

    // Null when there is no such photo, or when this member of the team may not decide about its person.
    private static async Task<Locked?> LockAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid photoId, Guid staffId, CancellationToken cancellationToken)
    {
        Guid owner;
        await using (var command = new NpgsqlCommand("SELECT owner_id FROM wecan.media_files WHERE id = @photo",
            connection, transaction))
        {
            command.Add("photo", NpgsqlDbType.Uuid, photoId);
            if (await command.ExecuteScalarAsync(cancellationToken) is not Guid found)
            {
                return null;
            }

            owner = found;
        }

        if (!await ModerationSql.MayHandleAsync(connection, transaction, staffId, owner, cancellationToken))
        {
            return null;
        }

        await using (var command = new NpgsqlCommand("SELECT wecan.lock_photos(@user)", connection, transaction))
        {
            command.Add("user", NpgsqlDbType.Uuid, owner);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await using var state = new NpgsqlCommand("SELECT state, replaces_id FROM wecan.media_files WHERE id = @photo",
            connection, transaction);
        state.Add("photo", NpgsqlDbType.Uuid, photoId);
        await using var reader = await state.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new Locked(owner, (PhotoState)reader.GetInt16(0),
                await reader.IsDBNullAsync(1, cancellationToken) ? null : reader.GetGuid(1))
            : null;
    }

    private static async Task<bool> HasMainAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid userId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("SELECT wecan.main_photo(@user) IS NOT NULL", connection,
            transaction);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        return (bool)(await command.ExecuteScalarAsync(cancellationToken))!;
    }
}
