using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Staff.Accounts;
using WeCan.Domain.Features.Registration;
using WeCan.Domain.Features.Staff;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Staff.Accounts;

/// <summary>Staff accounts on the staff role.</summary>
internal sealed class PostgresStaffAccounts(
    [FromKeyedServices(DependencyInjection.StaffDatabase)] NpgsqlDataSource dataSource) : IStaffAccounts
{
    private const string Member = """
        SELECT s.id, s.name, s.email, s.role, s.status, u.username, s.created_at, s.closed_at,
               CASE WHEN s.has_no_app_account THEN 2 WHEN s.app_user_id IS NOT NULL THEN 1 ELSE 0 END::smallint
        FROM wecan.staff_accounts s LEFT JOIN wecan.users u ON u.id = s.app_user_id
        """;

    // A reset and a close both take away every way in. The row keeps who the person was.
    private const string EndAccess = """
        UPDATE wecan.staff_accounts SET status = @status, password_hash = NULL, authenticator_secret = NULL,
            authenticator_step = NULL, closed_at = CASE WHEN @status = 3 THEN @now END
        WHERE id = @staff;
        UPDATE wecan.staff_sessions SET ended_at = greatest(@now, created_at) WHERE staff_id = @staff AND ended_at IS NULL;
        UPDATE wecan.staff_invitations SET ended_at = greatest(@now, created_at), authenticator_secret = NULL
        WHERE staff_id = @staff AND ended_at IS NULL;
        """;

    private const string ServerCommand = "Server command";

    public async Task<StaffMember?> FindAsync(Guid staffId, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand(Member + " WHERE s.id = @staff");
        command.Add("staff", NpgsqlDbType.Uuid, staffId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? await ReadAsync(reader, cancellationToken) : null;
    }

    public async Task<IReadOnlyList<StaffMember>> ListAsync(CancellationToken cancellationToken)
    {
        // The team is small, so the list has no pages.
        await using var command = dataSource.CreateCommand(Member + " ORDER BY s.status = 3, s.name, s.id");
        var members = new List<StaffMember>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            members.Add(await ReadAsync(reader, cancellationToken));
        }

        return members;
    }

    public async Task<StaffInvitationOutcome> InviteAsync(NewStaffMember member, StaffChange change,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(member);
        ArgumentNullException.ThrowIfNull(change);
        var now = RegistrationSql.Truncate(change.At);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (!await TakeTurnAsync(connection, transaction, change.ManagerId, cancellationToken))
        {
            return new StaffInvitationOutcome.NotAllowed();
        }

        Guid? appUserId = null;
        if (member.Username is { } username)
        {
            appUserId = await FindUserAsync(connection, transaction, username, cancellationToken);
            if (appUserId is null)
            {
                return new StaffInvitationOutcome.UnknownUsername();
            }
        }

        if (await IsTakenAsync(connection, transaction, member.Email, appUserId, cancellationToken))
        {
            return new StaffInvitationOutcome.AlreadyStaff();
        }

        var id = await AddAsync(connection, transaction, member.Email, member.Name, member.Role, appUserId, now,
            cancellationToken);
        await AddInvitationAsync(connection, transaction, id, member.InvitationVerifier, now, cancellationToken);
        await StaffSql.RecordAsync(connection, transaction, StaffActionKind.Invited, change.ManagerId, id,
            change.Reason.Value, now, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new StaffInvitationOutcome.Invited(new StaffMember(id, member.Name.Value, member.Email.Address,
            member.Role, StaffStatus.Invited, member.Username?.Value,
            appUserId is null ? StaffAppAccount.None : StaffAppAccount.Linked, now, ClosedAt: null));
    }

    public async Task<FirstManagerOutcome> CreateManagerAsync(EmailDestination email, StaffName name,
        Username? username, byte[] invitationVerifier, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(email);
        ArgumentNullException.ThrowIfNull(name);
        now = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await LockAsync(connection, transaction, cancellationToken);

        Guid? existing = null;
        StaffRole? role = null;
        await using (var find = new NpgsqlCommand(
            "SELECT id, role FROM wecan.staff_accounts WHERE normalized_email = @email AND status <> 3",
            connection, transaction))
        {
            find.Add("email", NpgsqlDbType.Text, email.LookupKey);
            await using var reader = await find.ExecuteReaderAsync(cancellationToken);
            if (await reader.ReadAsync(cancellationToken))
            {
                existing = reader.GetGuid(0);
                role = (StaffRole)reader.GetInt16(1);
            }
        }

        await using (var other = new NpgsqlCommand("""
            SELECT EXISTS (SELECT FROM wecan.staff_accounts
                           WHERE role = 2 AND status = 2 AND normalized_email <> @email)
            """, connection, transaction))
        {
            other.Add("email", NpgsqlDbType.Text, email.LookupKey);
            if ((bool)(await other.ExecuteScalarAsync(cancellationToken))!)
            {
                return FirstManagerOutcome.ManagerExists;
            }
        }

        if (existing is not null && role != StaffRole.Manager)
        {
            return FirstManagerOutcome.AlreadyStaff;
        }

        Guid id;
        if (existing is { } known)
        {
            id = known;
            await EndAccessAsync(connection, transaction, id, StaffStatus.Invited, now, cancellationToken);
        }
        else
        {
            Guid? appUserId = null;
            if (username is not null)
            {
                appUserId = await FindUserAsync(connection, transaction, username, cancellationToken);
                if (appUserId is null)
                {
                    return FirstManagerOutcome.UnknownUsername;
                }
            }

            if (await IsTakenAsync(connection, transaction, email, appUserId, cancellationToken))
            {
                return FirstManagerOutcome.AlreadyStaff;
            }

            id = await AddAsync(connection, transaction, email, name, StaffRole.Manager, appUserId, now,
                cancellationToken);
        }

        await AddInvitationAsync(connection, transaction, id, invitationVerifier, now, cancellationToken);
        await StaffSql.RecordAsync(connection, transaction,
            existing is null ? StaffActionKind.Invited : StaffActionKind.SignInReset, staffId: null, id, ServerCommand,
            now, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return existing is null ? FirstManagerOutcome.Created : FirstManagerOutcome.Reset;
    }

    public Task<StaffChangeOutcome> ResetAsync(Guid staffId, byte[] invitationVerifier, StaffChange change,
        CancellationToken cancellationToken) =>
        ChangeAsync(staffId, change, StaffStatus.Invited, StaffActionKind.SignInReset, invitationVerifier,
            cancellationToken);

    public Task<StaffChangeOutcome> CloseAsync(Guid staffId, StaffChange change, CancellationToken cancellationToken) =>
        ChangeAsync(staffId, change, StaffStatus.Closed, StaffActionKind.Closed, invitationVerifier: null,
            cancellationToken);

    private async Task<StaffChangeOutcome> ChangeAsync(Guid staffId, StaffChange change, StaffStatus status,
        StaffActionKind kind, byte[]? invitationVerifier, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(change);
        var now = RegistrationSql.Truncate(change.At);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (!await TakeTurnAsync(connection, transaction, change.ManagerId, cancellationToken))
        {
            return new StaffChangeOutcome.NotAllowed();
        }

        await using (var open = new NpgsqlCommand(
            "SELECT id FROM wecan.staff_accounts WHERE id = @staff AND status <> 3 FOR UPDATE", connection, transaction))
        {
            open.Add("staff", NpgsqlDbType.Uuid, staffId);
            if (await open.ExecuteScalarAsync(cancellationToken) is null)
            {
                return new StaffChangeOutcome.NotFound();
            }
        }

        await EndAccessAsync(connection, transaction, staffId, status, now, cancellationToken);
        if (invitationVerifier is not null)
        {
            await AddInvitationAsync(connection, transaction, staffId, invitationVerifier, now, cancellationToken);
        }

        await StaffSql.RecordAsync(connection, transaction, kind, change.ManagerId, staffId, change.Reason.Value, now,
            cancellationToken);
        StaffMember member;
        await using (var read = new NpgsqlCommand(Member + " WHERE s.id = @staff", connection, transaction))
        {
            read.Add("staff", NpgsqlDbType.Uuid, staffId);
            await using var reader = await read.ExecuteReaderAsync(cancellationToken);
            await reader.ReadAsync(cancellationToken);
            member = await ReadAsync(reader, cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return new StaffChangeOutcome.Changed(member);
    }

    private static async Task LockAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            "SELECT pg_advisory_xact_lock(hashtextextended('staff-accounts', 0))", connection, transaction);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    // Waits for other changes to staff accounts, then checks the manager as those changes left them.
    private static async Task<bool> TakeTurnAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid managerId, CancellationToken cancellationToken)
    {
        await LockAsync(connection, transaction, cancellationToken);
        await using var command = new NpgsqlCommand(
            "SELECT EXISTS (SELECT FROM wecan.staff_accounts WHERE id = @manager AND role = 2 AND status = 2)",
            connection, transaction);
        command.Add("manager", NpgsqlDbType.Uuid, managerId);
        return (bool)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    // The open account behind a username, or null.
    private static async Task<Guid?> FindUserAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Username username, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            "SELECT id FROM wecan.users WHERE normalized_username = upper(@username) AND status <> 5",
            connection, transaction);
        command.Add("username", NpgsqlDbType.Text, username.Value);
        return (Guid?)await command.ExecuteScalarAsync(cancellationToken);
    }

    // Whether an open staff account has the address or the WeCan account.
    private static async Task<bool> IsTakenAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        EmailDestination email, Guid? appUserId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT EXISTS (SELECT FROM wecan.staff_accounts
                           WHERE status <> 3 AND (normalized_email = @email OR app_user_id = @user))
            """, connection, transaction);
        command.Add("email", NpgsqlDbType.Text, email.LookupKey);
        command.Add("user", NpgsqlDbType.Uuid, (object?)appUserId ?? DBNull.Value);
        return (bool)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    // Without a WeCan account, whoever adds the member has said that there is none.
    private static async Task<Guid> AddAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        EmailDestination email, StaffName name, StaffRole role, Guid? appUserId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var id = Guid.CreateVersion7();
        await using var command = new NpgsqlCommand("""
            INSERT INTO wecan.staff_accounts (id, email, normalized_email, name, role, app_user_id,
                                              has_no_app_account, created_at)
            VALUES (@id, @email, @lookup, @name, @role, @user, @none, @now)
            """, connection, transaction);
        command.Add("id", NpgsqlDbType.Uuid, id);
        command.Add("email", NpgsqlDbType.Text, email.Address);
        command.Add("lookup", NpgsqlDbType.Text, email.LookupKey);
        command.Add("name", NpgsqlDbType.Text, name.Value);
        command.Add("role", NpgsqlDbType.Smallint, (short)role);
        command.Add("user", NpgsqlDbType.Uuid, (object?)appUserId ?? DBNull.Value);
        command.Add("none", NpgsqlDbType.Boolean, appUserId is null);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        await command.ExecuteNonQueryAsync(cancellationToken);
        return id;
    }

    private static async Task AddInvitationAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid staffId, byte[] verifier, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            INSERT INTO wecan.staff_invitations (id, staff_id, token_verifier, created_at, expires_at)
            VALUES (@id, @staff, @verifier, @now, @expires)
            """, connection, transaction);
        command.Add("id", NpgsqlDbType.Uuid, Guid.CreateVersion7());
        command.Add("staff", NpgsqlDbType.Uuid, staffId);
        command.Add("verifier", NpgsqlDbType.Bytea, verifier);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        command.Add("expires", NpgsqlDbType.TimestampTz, now + StaffRules.InvitationLifetime);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task EndAccessAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid staffId,
        StaffStatus status, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(EndAccess, connection, transaction);
        command.Add("staff", NpgsqlDbType.Uuid, staffId);
        command.Add("status", NpgsqlDbType.Smallint, (short)status);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task<StaffMember> ReadAsync(NpgsqlDataReader reader, CancellationToken cancellationToken) =>
        new(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), (StaffRole)reader.GetInt16(3),
            (StaffStatus)reader.GetInt16(4),
            await reader.IsDBNullAsync(5, cancellationToken) ? null : reader.GetString(5),
            (StaffAppAccount)reader.GetInt16(8),
            await reader.GetFieldValueAsync<DateTimeOffset>(6, cancellationToken),
            await reader.IsDBNullAsync(7, cancellationToken)
                ? null : await reader.GetFieldValueAsync<DateTimeOffset>(7, cancellationToken));
}
