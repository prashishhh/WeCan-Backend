using Npgsql;
using WeCan.Application.Features.People.VisiblePeople;
using WeCan.Domain.Features.Connections;

namespace WeCan.Infrastructure.Features.People;

/// <summary>What is between the person <c>@user</c> and another one, for every card that shows it.</summary>
internal static class PersonContactSql
{
    /// <summary>The columns <see cref="Read"/> expects, in order.</summary>
    public const string Columns = "k.id, k.status, k.requester_id = @user";

    /// <summary>
    /// Joins the connection or waiting request with the other person. A request that ran out at <c>@now</c> counts as
    /// none, also while the cleanup is late.
    /// </summary>
    /// <param name="other">The column that holds the other person.</param>
    public static string Join(string other) => $"""
        LEFT JOIN wecan.connections k ON k.low_id = least(@user, {other}) AND k.high_id = greatest(@user, {other})
            AND (k.status = {(short)ConnectionStatus.Accepted}
                 OR (k.status = {(short)ConnectionStatus.Pending} AND k.expires_at > @now))
        """;

    /// <summary>Reads the contact from columns that start at the given position.</summary>
    public static PersonContact Read(NpgsqlDataReader reader, int start) => reader.IsDBNull(start)
        ? new PersonContact("none", null)
        : new PersonContact(
            reader.GetInt16(start + 1) == (short)ConnectionStatus.Accepted ? "connected"
                : reader.GetBoolean(start + 2) ? "request_sent" : PersonContact.RequestReceived,
            reader.GetGuid(start));
}
