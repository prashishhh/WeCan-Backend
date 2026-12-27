using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Media.Storage;
using WeCan.Application.Features.People.VisiblePeople;
using WeCan.Application.Paging;
using WeCan.Domain.Features.Connections;
using WeCan.Domain.Features.People;
using WeCan.Domain.Features.Profiles;
using WeCan.Domain.Features.Registration;
using WeCan.Infrastructure.Features.Media;
using WeCan.Infrastructure.Features.Profiles;
using WeCan.Infrastructure.Features.Profiles.ChoiceLists;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.People.VisiblePeople;

/// <summary>People on their own role, which only reads and sees nobody's birth date, full name or contact.</summary>
internal sealed class PostgresVisiblePeople(
    [FromKeyedServices(DependencyInjection.PeopleDatabase)] NpgsqlDataSource dataSource, IPhotoStorage storage)
    : IVisiblePeople
{
    /// <summary>What the caller's own profile says, which the others are compared with.</summary>
    private sealed record Viewer(string AreaCode, short[] Intents, string[] Interests);

    // Everyone who fits, in order. The rank is worked out from plain columns, and wecan.can_discover is asked last,
    // person by person in that order, until the page is full. OFFSET 0 keeps the planner from asking it for everybody
    // first. The answer is the same as asking first, because the rule never changes the order. People who fit equally
    // well take turns at the top from day to day.
    private static string Ranked(string more) => string.Create(CultureInfo.InvariantCulture, $"""
        SELECT r.user_id, r.score, r.turn
        FROM (
            SELECT v.user_id, hashtextextended(v.user_id::text, @today::date - date '2000-01-01') AS turn,
                   {PeopleRules.IntentsWeight} * i.matching::float8 / cardinality(@wanted)
                   + {PeopleRules.InterestsWeight} * coalesce(t.matching, 0)::float8 / greatest(cardinality(@own), 1)
                   + {PeopleRules.AreaWeight}
                     * coalesce({PeopleRules.HalfwayKilometres} / ({PeopleRules.HalfwayKilometres} + d.km), 0)
                   + {PeopleRules.FreshnessWeight} * {PeopleRules.HalfwayDays}
                     / ({PeopleRules.HalfwayDays}
                        + greatest(@today::date - (v.updated_at AT TIME ZONE 'UTC')::date, 0)::float8) AS score
            FROM wecan.visible_people v
            JOIN (SELECT user_id, count(*) AS matching FROM wecan.user_intents
                  WHERE intent = ANY(@wanted) GROUP BY user_id) i ON i.user_id = v.user_id
            LEFT JOIN (SELECT user_id, count(*) AS matching FROM wecan.user_interests
                       WHERE interest_code = ANY(@own) GROUP BY user_id) t ON t.user_id = v.user_id
            LEFT JOIN wecan.area_distances(@area) d ON d.area_code = v.area_code
            WHERE (@in_area::text IS NULL OR v.area_code = @in_area)
              AND (@min_age::integer IS NULL OR v.age >= @min_age)
              AND (@max_age::integer IS NULL OR v.age <= @max_age)
              AND (cardinality(@interests) = 0 OR v.user_id IN (
                      SELECT user_id FROM wecan.user_interests WHERE interest_code = ANY(@interests)))
              AND (cardinality(@languages) = 0 OR v.user_id IN (
                      SELECT user_id FROM wecan.user_languages WHERE language_code = ANY(@languages)))
              {more}
            ORDER BY score DESC, turn, v.user_id
            OFFSET 0
        ) r
        WHERE wecan.can_discover(@user, r.user_id)
        ORDER BY r.score DESC, r.turn, r.user_id
        OFFSET @skip LIMIT @limit
        """);

    // Whoever the caller decided about, with everybody they are in contact with or lately were. Somebody whose request was
    // declined still finds that person here: leaving them out would tell of the decline.
    private const string Undecided = """
        AND v.user_id NOT IN (SELECT h.other_id FROM wecan.people_choices h
                              WHERE h.user_id = @user AND h.expires_at > @now)
        AND v.user_id NOT IN (
            SELECT CASE @user WHEN c.low_id THEN c.high_id ELSE c.low_id END FROM wecan.connections c
            WHERE @user IN (c.low_id, c.high_id)
              AND (c.status = @accepted OR (c.status = @pending AND c.expires_at > @now)
                   OR (c.closed_at > @now - @away
                       AND (c.status = @removed OR (c.status = @declined AND c.requester_id <> @user)))))
        """;

    private const string One = """
        SELECT @other AS user_id, 0 AS score, 0 AS turn WHERE wecan.can_discover(@user, @other)
        """;

    private const int AreaColumn = 13;

    // A request that ran out counts as none, also while the cleanup is late. OFFSET 0 makes PostgreSQL read
    // the view person by person. It would otherwise build it for everybody before the join.
    private static string Cards(string people) => $"""
        SELECT v.user_id, v.display_name, v.username, v.age, v.area_code = @area, d.km,
               ARRAY(SELECT i.intent FROM wecan.user_intents i WHERE i.user_id = v.user_id ORDER BY i.intent),
               ARRAY(SELECT t.interest_code FROM wecan.user_interests t WHERE t.user_id = v.user_id
                     ORDER BY t.interest_code),
               s.storage_key, c.id, c.status, c.requester_id = @user, v.bio, {AreaRow.Columns}
        FROM ({people}) f
        CROSS JOIN LATERAL (SELECT * FROM wecan.visible_people p WHERE p.user_id = f.user_id OFFSET 0) v
        JOIN wecan.area_choices a ON a.code = v.area_code
        LEFT JOIN wecan.area_distances(@area) d ON d.area_code = v.area_code
        LEFT JOIN LATERAL ({ShownPhoto.MainOf("f.user_id")}) s ON true
        LEFT JOIN wecan.connections c ON c.low_id = least(@user, v.user_id) AND c.high_id = greatest(@user, v.user_id)
            AND (c.status = {(short)ConnectionStatus.Accepted}
                 OR (c.status = {(short)ConnectionStatus.Pending} AND c.expires_at > @now))
        ORDER BY f.score DESC, f.turn, f.user_id
        """;

    public Task<PeopleReading> BrowseAsync(Guid userId, PeopleFilter filter, RankedRequest page,
        DateTimeOffset now, CancellationToken cancellationToken) =>
        BrowseAsync(userId, filter, page, undecided: false, now, cancellationToken);

    public Task<PeopleReading> BrowseUndecidedAsync(Guid userId, PeopleFilter filter, RankedRequest page,
        DateTimeOffset now, CancellationToken cancellationToken) =>
        BrowseAsync(userId, filter, page, undecided: true, now, cancellationToken);

    private async Task<PeopleReading> BrowseAsync(Guid userId, PeopleFilter filter, RankedRequest page, bool undecided,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        if (await ViewerAsync(connection, userId, cancellationToken) is not { } viewer)
        {
            return new PeopleReading.NotEligible();
        }

        if (await MissingAsync(connection, userId, cancellationToken) is { Count: > 0 } missing)
        {
            return new PeopleReading.Incomplete(missing);
        }

        short[] wanted = filter.Intents.Count > 0
            ? [.. filter.Intents.Select(intent => (short)intent)]
            : viewer.Intents;
        await using var command = Command(connection, Cards(Ranked(undecided ? Undecided : "")), userId, viewer,
            now);
        command.Add("today", NpgsqlDbType.Date, DateOnly.FromDateTime(now.UtcDateTime));
        command.Add("wanted", NpgsqlDbType.Array | NpgsqlDbType.Smallint, wanted);
        command.Add("own", NpgsqlDbType.Array | NpgsqlDbType.Text, viewer.Interests);
        command.Add("in_area", NpgsqlDbType.Text, (object?)filter.AreaCode ?? DBNull.Value);
        command.Add("min_age", NpgsqlDbType.Integer, (object?)filter.MinAge ?? DBNull.Value);
        command.Add("max_age", NpgsqlDbType.Integer, (object?)filter.MaxAge ?? DBNull.Value);
        command.Add("interests", NpgsqlDbType.Array | NpgsqlDbType.Text, filter.Interests.ToArray());
        command.Add("languages", NpgsqlDbType.Array | NpgsqlDbType.Text, filter.Languages.ToArray());
        command.Add("skip", NpgsqlDbType.Integer, page.Skip);
        command.Add("limit", NpgsqlDbType.Integer, page.Fetch);
        if (undecided)
        {
            command.Add("pending", NpgsqlDbType.Smallint, (short)ConnectionStatus.Pending);
            command.Add("accepted", NpgsqlDbType.Smallint, (short)ConnectionStatus.Accepted);
            command.Add("declined", NpgsqlDbType.Smallint, (short)ConnectionStatus.Declined);
            command.Add("removed", NpgsqlDbType.Smallint, (short)ConnectionStatus.Removed);
            command.Add("away", NpgsqlDbType.Interval, PersonChoiceRules.NotNowFor);
        }

        var found = new List<PersonCard>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            found.Add(Card(reader, viewer));
        }

        return new PeopleReading.Found(page.ToPage(found));
    }

    public Task<PersonReading> OpenAsync(Guid userId, Guid otherId, DateTimeOffset now,
        CancellationToken cancellationToken) =>
        OpenAsync(userId, (_, _) => Task.FromResult<Guid?>(otherId), now, cancellationToken);

    public Task<PersonReading> OpenAsync(Guid userId, Username username, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(username);
        return OpenAsync(userId, FindAsync, now, cancellationToken);

        // The database names nobody whom the caller may not see.
        async Task<Guid?> FindAsync(NpgsqlConnection connection, CancellationToken token)
        {
            await using var command = new NpgsqlCommand("SELECT wecan.person_by_username(@user, @username)", connection);
            command.Add("user", NpgsqlDbType.Uuid, userId);
            command.Add("username", NpgsqlDbType.Text, username.Value);
            return await command.ExecuteScalarAsync(token) as Guid?;
        }
    }

    private async Task<PersonReading> OpenAsync(Guid userId,
        Func<NpgsqlConnection, CancellationToken, Task<Guid?>> findAsync, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        if (await ViewerAsync(connection, userId, cancellationToken) is not { } viewer)
        {
            return new PersonReading.NotEligible();
        }

        if (await MissingAsync(connection, userId, cancellationToken) is { Count: > 0 } missing)
        {
            return new PersonReading.Incomplete(missing);
        }

        if (await findAsync(connection, cancellationToken) is not { } otherId)
        {
            return new PersonReading.NotFound();
        }

        PersonCard card;
        string bio;
        string[] interests;
        await using (var command = Command(connection, Cards(One), userId, viewer, now))
        {
            command.Add("other", NpgsqlDbType.Uuid, otherId);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken))
            {
                return new PersonReading.NotFound();
            }

            card = Card(reader, viewer);
            interests = await reader.GetFieldValueAsync<string[]>(7, cancellationToken);
            bio = reader.GetString(12);
        }

        await using var more = new NpgsqlCommand("""
            SELECT ARRAY(SELECT l.language_code FROM wecan.user_languages l WHERE l.user_id = @other
                         ORDER BY l.language_code),
                   p.ids, p.keys
            FROM (SELECT coalesce(array_agg(id ORDER BY is_main DESC, position), '{}') AS ids,
                         coalesce(array_agg(storage_key ORDER BY is_main DESC, position), '{}') AS keys
                  FROM wecan.shown_photos WHERE owner_id = @other) p
            """, connection);
        more.Add("other", NpgsqlDbType.Uuid, otherId);
        await using var rest = await more.ExecuteReaderAsync(cancellationToken);
        await rest.ReadAsync(cancellationToken);
        var languages = await rest.GetFieldValueAsync<string[]>(0, cancellationToken);
        var ids = await rest.GetFieldValueAsync<Guid[]>(1, cancellationToken);
        var keys = await rest.GetFieldValueAsync<string[]>(2, cancellationToken);
        return new PersonReading.Found(new PersonProfile(card, bio, interests, languages,
            [.. ids.Zip(keys, (id, key) => new PersonPhoto(id, storage.Links(key)))]));
    }

    // Looking around needs the answers, and not the photo: that may still wait for staff (C5, C7).
    private static Task<IReadOnlyList<ProfileField>> MissingAsync(NpgsqlConnection connection, Guid userId,
        CancellationToken cancellationToken) =>
        ProfileSetupSql.MissingAsync(connection, transaction: null, userId, needsPhoto: false, cancellationToken);

    private static async Task<Viewer?> ViewerAsync(NpgsqlConnection connection, Guid userId,
        CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT (SELECT p.area_code FROM wecan.discovery_profiles p WHERE p.user_id = @user),
                   ARRAY(SELECT i.intent FROM wecan.user_intents i WHERE i.user_id = @user),
                   ARRAY(SELECT t.interest_code FROM wecan.user_interests t WHERE t.user_id = @user)
            WHERE wecan.can_use_discovery(@user)
            """, connection);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new Viewer(await reader.IsDBNullAsync(0, cancellationToken) ? "" : reader.GetString(0),
                await reader.GetFieldValueAsync<short[]>(1, cancellationToken),
                await reader.GetFieldValueAsync<string[]>(2, cancellationToken))
            : null;
    }

    private static NpgsqlCommand Command(NpgsqlConnection connection, string text, Guid userId, Viewer viewer,
        DateTimeOffset now)
    {
#pragma warning disable CA2100 // The text is put together from constants of this class. Every value is a parameter.
        var command = new NpgsqlCommand(text, connection);
#pragma warning restore CA2100
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("area", NpgsqlDbType.Text, viewer.AreaCode);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        return command;
    }

    private PersonCard Card(NpgsqlDataReader reader, Viewer viewer)
    {
        var sameArea = reader.GetBoolean(4);
        return new PersonCard(reader.GetGuid(0), reader.GetString(1), reader.GetString(2),
            reader.IsDBNull(3) ? null : reader.GetInt32(3), AreaRow.Read(reader, AreaColumn),
            new AreaDistance(sameArea,
                sameArea ? null : PeopleRules.ShownDistance(reader.GetDouble(5))),
            [.. reader.GetFieldValue<short[]>(6).Select(value => IntentCodes.Code((Intent)value))],
            [.. reader.GetFieldValue<string[]>(7).Intersect(viewer.Interests, StringComparer.Ordinal)],
            ShownPhoto.Read(reader, 8, storage), Contact(reader));
    }

    private static PersonContact Contact(NpgsqlDataReader reader) => reader.IsDBNull(9)
        ? new PersonContact("none", null)
        : new PersonContact(
            reader.GetInt16(10) == (short)ConnectionStatus.Accepted ? "connected"
                : reader.GetBoolean(11) ? "request_sent" : "request_received",
            reader.GetGuid(9));
}
