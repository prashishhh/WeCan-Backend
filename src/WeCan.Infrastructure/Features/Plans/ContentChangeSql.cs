using System.Text.Json;
using Npgsql;
using NpgsqlTypes;
using WeCan.Domain.Features.Safety;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Plans;

/// <summary>What events, communities and listings do with a change that waits for staff in the same way.</summary>
internal static class ContentChangeSql
{
    private static readonly JsonSerializerOptions Format = new(JsonSerializerDefaults.Web);

    /// <summary>Drops the change that waits, and the reason why staff refused the last one. Without either, nothing.</summary>
    public static async Task WithdrawAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        ReportTarget target, Guid id, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("SELECT wecan.withdraw_change(@kind, @id)", connection, transaction);
        command.Add("kind", NpgsqlDbType.Smallint, (short)target);
        command.Add("id", NpgsqlDbType.Uuid, id);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>Reads the column of <c>wecan.waiting_change</c>, or returns null when nothing waits.</summary>
    public static TChange? Read<TChange>(NpgsqlDataReader reader, int column)
        where TChange : class =>
        reader.IsDBNull(column) ? null : JsonSerializer.Deserialize<TChange>(reader.GetString(column), Format);
}
