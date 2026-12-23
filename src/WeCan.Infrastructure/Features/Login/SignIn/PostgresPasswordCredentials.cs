using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Login.SignIn;
using WeCan.Domain.Features.Users;
using WeCan.Infrastructure.Identity;

namespace WeCan.Infrastructure.Features.Login.SignIn;

/// <summary>
/// Checks passwords with ASP.NET Core Identity's hasher, reading accounts through the sign-in role, which can see
/// only the columns this check needs and cannot change any account.
/// </summary>
/// <remarks>
/// <para>
/// When no account or no password exists, the submitted password is checked against a fixed hash of a random value,
/// so every answer costs one full hash and the timing does not reveal which addresses or numbers have accounts.
/// </para>
/// <para>
/// A hash in an older format still verifies, but it is not upgraded here, because the role cannot write passwords.
/// Every hash written so far uses the current format.
/// </para>
/// </remarks>
internal sealed class PostgresPasswordCredentials(
    [FromKeyedServices(DependencyInjection.SignInDatabase)] NpgsqlDataSource dataSource,
    IPasswordHasher<Account> hasher) : IPasswordCredentials
{
    // Created once per process from a random value nobody knows, so no password can match it.
    private static readonly Lazy<string> Decoy = new(() => new PasswordHasher<Account>()
        .HashPassword(Account.ForPasswordCheck(Guid.Empty), Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))));

    // Only a confirmed contact signs in. Both columns are unique, so at most one account matches.
    private const string ByEmail = """
        SELECT id, password_hash, status, security_stamp FROM wecan.users
        WHERE normalized_email = @name AND email_confirmed
        """;

    private const string ByPhone = """
        SELECT id, password_hash, status, security_stamp FROM wecan.users
        WHERE phone_number = @name AND phone_number_confirmed
        """;

    public async Task<PasswordCheck> CheckAsync(LoginName name, string password, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentException.ThrowIfNullOrEmpty(name.LookupKey);
        ArgumentException.ThrowIfNullOrEmpty(password);

        Guid? userId = null;
        string? hash = null;
        var status = AccountStatus.Active;
        string? stamp = null;
        await using (var command = dataSource.CreateCommand(name.Kind == LoginNameKind.Phone ? ByPhone : ByEmail))
        {
            command.Parameters.Add(new NpgsqlParameter("name", NpgsqlDbType.Text) { Value = name.LookupKey });
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            if (await reader.ReadAsync(cancellationToken))
            {
                userId = reader.GetGuid(0);
                hash = await reader.IsDBNullAsync(1, cancellationToken) ? null : reader.GetString(1);
                status = (AccountStatus)reader.GetInt16(2);
                stamp = await reader.IsDBNullAsync(3, cancellationToken) ? null : reader.GetString(3);
            }
        }

        var account = Account.ForPasswordCheck(userId ?? Guid.Empty);
        if (userId is not { } id || string.IsNullOrEmpty(hash))
        {
            _ = hasher.VerifyHashedPassword(account, Decoy.Value, password);
            return new PasswordCheck.NoMatch(userId);
        }

        return hasher.VerifyHashedPassword(account, hash, password) == PasswordVerificationResult.Failed
            ? new PasswordCheck.WrongPassword(id)
            : new PasswordCheck.Matched(id, status, stamp);
    }
}
