using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Discovery.OwnItems;
using WeCan.Application.Features.Media.Storage;
using WeCan.Application.Features.Profiles.ChoiceLists;
using WeCan.Application.Features.Profiles.GroupPeople;
using WeCan.Application.Outcomes;
using WeCan.Application.Paging;
using WeCan.Infrastructure.Features.Media;
using WeCan.Infrastructure.Features.Media.Covers;
using WeCan.Infrastructure.Features.Profiles;
using WeCan.Infrastructure.Features.Profiles.ChoiceLists;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Discovery.OwnItems;

/// <summary>Reads one page of My Discovery from the query of a feature, on that feature's own database role.</summary>
internal static class OwnItemSql
{
    private const int PersonStart = 18;
    private const int CoverStart = 22;
    private const int SeatsStart = 23;
    private const int GroupStart = 26;
    private const int CategoryStart = 28;

    /// <summary>What a feature selects, and how its numbers are named.</summary>
    /// <param name="Items">
    /// A query over the parameters <c>@user</c>, <c>@past</c> and <c>@now</c> with the columns <c>id, title, area_code,
    /// starts_at, ends_at, time_zone, state, mine, waiting, listing_id, ordered_at</c>, <c>person_id</c> with <paramref name="WithPerson"/>, and
    /// <c>going, capacity, conversation_id</c> with <paramref name="HasSeats"/>, and <c>category_code</c> with
    /// <paramref name="Categories"/>.
    /// </param>
    /// <param name="Status">The code of a state.</param>
    /// <param name="Mine">The code of the person's part.</param>
    /// <param name="SoonestFirst">Whether the current ones start with the soonest. Every other list has the newest first.</param>
    /// <param name="Invited">The number in <c>mine</c> of an invitation to the person, or null when there are none.</param>
    /// <param name="WithPerson">Gives an item the person who runs it, or null for a list that names nobody.</param>
    /// <param name="HasCover">Whether the items can have a cover.</param>
    /// <param name="HasSeats">Whether the items have seats or a chat.</param>
    /// <param name="Group">What is counted in an item that is a group, or null for a list without groups.</param>
    /// <param name="Categories">The table that names the category of an item, or null for a list without categories.</param>
    internal sealed record Source(string Items, Func<short, string> Status, Func<short, string> Mine,
        bool SoonestFirst = false, short? Invited = null, Func<OwnItem, GroupPerson, OwnItem>? WithPerson = null,
        bool HasCover = false, bool HasSeats = false, GroupCounts? Group = null,
        string? Categories = null);

    /// <summary>What is counted in a group. Both are expressions over <c>f.id</c> and <c>@user</c>.</summary>
    /// <param name="Members">How many members it has.</param>
    /// <param name="NewPosts">How many posts the person has not seen, or null while they are no member.</param>
    internal sealed record GroupCounts(string Members, string NewPosts);

    // The first row says that the account may use Discovery, so an empty list and a refused account differ.
    internal static async Task<Outcome<Page<OwnItem>>> ListAsync(NpgsqlDataSource dataSource,
        IPhotoStorage storage, Source source, Guid userId, bool past, bool needsAnswer, PageRequest page,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        var (after, order) = source.SoonestFirst && !past ? (">", "ASC") : ("<", "DESC");

        // Read after the page is cut, so only for the items that are shown.
        var (person, joins) = source.WithPerson is null
            ? ("NULL::uuid, NULL::text, NULL::text, NULL::text", "")
            : (GroupPersonSql.Columns("f.person_id"), GroupPersonSql.Joins("f.person_id"));
        var cover = source.HasCover ? CoverSql.ShownOf("f.id") : "NULL::text";
        var seats = source.HasSeats ? "f.going, f.capacity, f.conversation_id" : "NULL::int, NULL::int, NULL::uuid";
        var group = source.Group is { } counts ? $"{counts.Members}, {counts.NewPosts}" : "NULL::int, NULL::int";
        var (category, categories) = source.Categories is { } table
            ? ("k.code, k.name_en, k.name_ne", $"LEFT JOIN {table} k ON k.code = f.category_code")
            : ("NULL::text, NULL::text, NULL::text", "");
        await using var command = dataSource.CreateCommand($"""
            SELECT f.id, f.title, f.starts_at, f.ends_at, f.time_zone, f.state, f.mine, f.waiting, f.listing_id,
                   f.ordered_at, {AreaRow.Columns}, {person}, ({cover}), {seats}, {group}, {category}
            FROM (SELECT WHERE wecan.can_use_discovery(@user)) eligible
            LEFT JOIN LATERAL (
                SELECT i.* FROM ({source.Items}) i
                WHERE (@at::timestamptz IS NULL OR (i.ordered_at, i.id) {after} (@at, @after))
                  AND (NOT @needsAnswer OR i.waiting > 0 OR i.mine = @invited)
                ORDER BY i.ordered_at {order}, i.id {order}
                LIMIT @limit
            ) f ON true
            LEFT JOIN wecan.area_choices a ON a.code = f.area_code
            {categories}
            {joins}
            ORDER BY f.ordered_at {order}, f.id {order}
            """);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("past", NpgsqlDbType.Boolean, past);
        command.Add("needsAnswer", NpgsqlDbType.Boolean, needsAnswer);
        command.Add("invited", NpgsqlDbType.Smallint, (object?)source.Invited ?? DBNull.Value);
        command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(now));
        command.Add("at", NpgsqlDbType.TimestampTz, (object?)page.After?.At ?? DBNull.Value);
        command.Add("after", NpgsqlDbType.Uuid, (object?)page.After?.Id ?? DBNull.Value);
        command.Add("limit", NpgsqlDbType.Integer, page.Fetch);
        List<OwnItem>? items = null;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            items ??= [];
            if (!await reader.IsDBNullAsync(0, cancellationToken))
            {
                items.Add(Read(reader, source, storage));
            }
        }

        return items is null
            ? new Outcome<Page<OwnItem>>.Refused(new Refusal.NotEligible())
            : new Outcome<Page<OwnItem>>.Done(
                page.ToPage(items, item => new PageCursor(item.OrderedAt, item.Id)));
    }

    private static OwnItem Read(NpgsqlDataReader reader, Source source, IPhotoStorage storage)
    {
        var item = ReadItem(reader, source) with
        {
            Cover = ShownPhoto.Read(reader, CoverStart, storage),
            Going = reader.IsDBNull(SeatsStart) ? null : reader.GetInt32(SeatsStart),
            Capacity = reader.IsDBNull(SeatsStart + 1) ? null : reader.GetInt32(SeatsStart + 1),
            ConversationId = reader.IsDBNull(SeatsStart + 2) ? null : reader.GetGuid(SeatsStart + 2),
            Members = reader.IsDBNull(GroupStart) ? null : reader.GetInt32(GroupStart),
            NewPosts = reader.IsDBNull(GroupStart + 1) ? null : reader.GetInt32(GroupStart + 1),
            Category = reader.IsDBNull(CategoryStart)
                ? null
                : new Choice(reader.GetString(CategoryStart), reader.GetString(CategoryStart + 1),
                    reader.GetString(CategoryStart + 2))
        };
        return source.WithPerson is { } withPerson && !reader.IsDBNull(PersonStart + 1)
            ? withPerson(item, GroupPersonSql.Read(reader, PersonStart, storage))
            : item;
    }

    private static OwnItem ReadItem(NpgsqlDataReader reader, Source source) => new(reader.GetGuid(0), reader.GetString(1),
        reader.IsDBNull(10) ? null : AreaRow.Read(reader, 10), Time(reader, 2), Time(reader, 3),
        reader.IsDBNull(4) ? null : reader.GetString(4), source.Status(reader.GetInt16(5)),
        source.Mine(reader.GetInt16(6)), reader.IsDBNull(7) ? null : reader.GetInt32(7),
        reader.IsDBNull(8) ? null : reader.GetGuid(8), reader.GetFieldValue<DateTimeOffset>(9));

    private static DateTimeOffset? Time(NpgsqlDataReader reader, int column) =>
        reader.IsDBNull(column) ? null : reader.GetFieldValue<DateTimeOffset>(column);
}
