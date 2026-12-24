using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Registration;
using WeCan.Application.Features.Registration.AuthenticateRegistration;

namespace WeCan.Infrastructure.Features.Registration;

/// <summary>Resolves only live registration credentials. Neither the token nor its verifier leaves the lookup.</summary>
internal sealed class PostgresRegistrationTokens(
    [FromKeyedServices(DependencyInjection.RegistrationDatabase)] NpgsqlDataSource dataSource) : IRegistrationTokens
{
    internal const string LiveCredential = """
        FROM wecan.pending_registrations p
        JOIN wecan.registration_tokens t ON p.id = t.pending_registration_id
        WHERE t.revoked_at IS NULL AND t.issued_at <= @now AND t.expires_at > @now
          AND p.verified_at <= t.issued_at AND p.expires_at > @now
        """;

    public async Task<RegistrationAccess?> FindAsync(byte[] verifier, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand(
            "SELECT p.id, t.id " + LiveCredential + " AND t.token_verifier = @verifier");
        command.Add("verifier", NpgsqlDbType.Bytea, verifier);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? new RegistrationAccess(reader.GetGuid(0), reader.GetGuid(1))
            : null;
    }
}
