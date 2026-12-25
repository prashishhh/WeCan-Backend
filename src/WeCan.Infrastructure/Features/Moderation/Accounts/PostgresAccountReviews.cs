using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Moderation.Accounts;
using WeCan.Application.Features.Moderation.Decisions;
using WeCan.Application.Features.Moderation.ReportCases;
using WeCan.Domain.Features.Media;
using WeCan.Domain.Features.Moderation;
using WeCan.Domain.Features.Safety;
using WeCan.Domain.Features.Staff;
using WeCan.Domain.Features.Users;
using WeCan.Infrastructure.Features.Moderation.Photos;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Moderation.Accounts;

/// <summary>Accounts as staff see them, on the moderation role.</summary>
internal sealed class PostgresAccountReviews(
    [FromKeyedServices(DependencyInjection.ModerationDatabase)] NpgsqlDataSource dataSource) : IAccountReviews
{
    public async Task<FoundAccount?> SearchAsync(Guid staffId, AccountSearch search,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(search);
        // Only confirmed contacts count, so nobody is found by an address that is not theirs.
        var match = search.Kind switch
        {
            AccountSearchKind.Username => "u.normalized_username = @value",
            AccountSearchKind.Email => "u.normalized_email = @value AND u.email_confirmed",
            AccountSearchKind.Phone => "u.phone_number = @value AND u.phone_number_confirmed",
            _ => throw new InvalidOperationException("Unexpected account search.")
        };
        await using var command = dataSource.CreateCommand($"""
            SELECT u.id, u.username, p.display_name, u.status, wecan.staff_may_handle(@staff, u.id)
            FROM wecan.users u LEFT JOIN wecan.user_profiles p ON p.user_id = u.id
            WHERE {match} AND u.status <> 5 AND u.username IS NOT NULL
            """);
        command.Add("value", NpgsqlDbType.Text, search.Value);
        command.Add("staff", NpgsqlDbType.Uuid, staffId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new FoundAccount(new ReviewedPerson(reader.GetGuid(0), await reader.TextAsync(1, cancellationToken),
                await reader.TextAsync(2, cancellationToken), (AccountStatus)reader.GetInt16(3)), reader.GetBoolean(4))
            : null;
    }

    public async Task<AccountReviewOutcome> OpenAsync(Guid staffId, Guid userId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        AccountReview account;
        await using (var command = new NpgsqlCommand("""
            SELECT u.username, n.display_name, u.status, d.bio, d.visible_since IS NOT NULL,
                   r.kind, r.rule, r.started_at, r.ends_at, wecan.staff_may_handle(@staff, u.id)
            FROM wecan.users u
            LEFT JOIN wecan.user_profiles n ON n.user_id = u.id
            LEFT JOIN wecan.discovery_profiles d ON d.user_id = u.id
            LEFT JOIN wecan.account_restrictions r ON r.user_id = u.id AND r.ended_at IS NULL
            WHERE u.id = @user AND (u.username IS NOT NULL OR u.status = 5)
            """, connection))
        {
            command.Add("user", NpgsqlDbType.Uuid, userId);
            command.Add("staff", NpgsqlDbType.Uuid, staffId);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken))
            {
                return new AccountReviewOutcome.NotFound();
            }

            if (!reader.GetBoolean(9))
            {
                return new AccountReviewOutcome.ConflictOfInterest();
            }

            var restriction = await reader.IsDBNullAsync(5, cancellationToken)
                ? null
                : new AccountRestriction((RestrictionKind)reader.GetInt16(5), (ReportReason)reader.GetInt16(6),
                    await reader.GetFieldValueAsync<DateTimeOffset>(7, cancellationToken),
                    await reader.TimeAsync(8, cancellationToken));
            account = new AccountReview(
                new ReviewedPerson(userId, await reader.TextAsync(0, cancellationToken),
                    await reader.TextAsync(1, cancellationToken), (AccountStatus)reader.GetInt16(2)),
                await reader.TextAsync(3, cancellationToken), reader.GetBoolean(4), restriction, [], [], []);
        }

        await using (var transaction = await connection.BeginTransactionAsync(cancellationToken))
        {
            await ModerationSql.RecordAsync(connection, transaction, StaffActionKind.AccountOpened,
                new StaffDecision(staffId, Reason: null, now), new ModerationSql.Details(userId), cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        return new AccountReviewOutcome.Found(account with
        {
            Photos = await PhotoSql.OfPersonAsync(connection, userId, cancellationToken),
            Cases = await CasesAsync(connection, userId, cancellationToken),
            Actions = await ActionsAsync(connection, userId, cancellationToken)
        });
    }

    private static async Task<List<PastCase>> CasesAsync(NpgsqlConnection connection, Guid userId,
        CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT id, target_type, opened_at, outcome FROM wecan.report_cases
            WHERE subject_id = @user ORDER BY opened_at DESC, id DESC LIMIT @most
            """, connection);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("most", NpgsqlDbType.Integer, ModerationRules.HistoryShown);
        var cases = new List<PastCase>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            cases.Add(new PastCase(reader.GetGuid(0), (ReportTarget)reader.GetInt16(1),
                await reader.GetFieldValueAsync<DateTimeOffset>(2, cancellationToken),
                await reader.IsDBNullAsync(3, cancellationToken) ? null : (ReportCaseOutcome)reader.GetInt16(3)));
        }

        return cases;
    }

    private static async Task<List<PastAction>> ActionsAsync(NpgsqlConnection connection, Guid userId,
        CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT a.kind, s.name, a.rule, a.reason, a.ends_at, a.created_at, a.refusal
            FROM wecan.staff_actions a JOIN wecan.staff_accounts s ON s.id = a.staff_id
            WHERE a.subject_user_id = @user AND a.kind <> ALL(@openings)
            ORDER BY a.created_at DESC, a.id DESC LIMIT @most
            """, connection);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        // Who looked is in the record for managers. Here it would hide the decisions.
        command.Add("openings", NpgsqlDbType.Array | NpgsqlDbType.Smallint,
            new[] { (short)StaffActionKind.CaseOpened, (short)StaffActionKind.AccountOpened });
        command.Add("most", NpgsqlDbType.Integer, ModerationRules.HistoryShown);
        var actions = new List<PastAction>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            actions.Add(new PastAction((StaffActionKind)reader.GetInt16(0), reader.GetString(1),
                await reader.IsDBNullAsync(2, cancellationToken) ? null : (ReportReason)reader.GetInt16(2),
                await reader.IsDBNullAsync(6, cancellationToken) ? null : (PhotoRefusal)reader.GetInt16(6),
                await reader.TextAsync(3, cancellationToken), await reader.TimeAsync(4, cancellationToken),
                await reader.GetFieldValueAsync<DateTimeOffset>(5, cancellationToken)));
        }

        return actions;
    }
}
